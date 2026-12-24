using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes the reviews and review_invites tables
public class ReviewService(AppDbContext db, OrderService orders, CatalogService catalog, AccountService accounts,
    ILogger<ReviewService> logger)
{
    // the buyer deleted their account: their reviews stay, without their name
    public Task AnonymizeAuthor(List<long> orderIds) => db.Reviews
        .Where(r => r.OrderId != null && orderIds.Contains(r.OrderId.Value))
        .ExecuteUpdateAsync(s => s.SetProperty(r => r.AuthorName, "Former customer"));

    // the review on a ticket, if the customer has written one
    public async Task<ReviewDto?> ForTicket(Guid trackingCode)
    {
        var order = await orders.Find(trackingCode) ?? throw new OrderNotFoundException();
        var review = await db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.OrderId == order.Id);
        return review is null ? null : (await Describe([review], [order])).Single();
    }

    // only the customer (whoever holds the tracking code) can review, once, after the ticket is completed
    public async Task<ReviewDto> Create(CreateReviewRequest request)
    {
        var order = await orders.Find(request.TrackingCode) ?? throw new OrderNotFoundException();
        if (order.Status != OrderStatus.Completed)
            throw new OrderValidationException("You can review a ticket once it's completed.");
        if (await db.Reviews.AnyAsync(r => r.OrderId == order.Id))
            throw new OrderValidationException("This ticket already has a review.");

        var review = new Review
        {
            OrderId = order.Id,
            AuthorName = order.CustomerName,
            Rating = request.Rating,
            Body = request.Body.Trim(),
            CoachId = order.BoosterId ?? order.SecondCoachId,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Reviews.Add(review);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // two submits at once; the unique index on order_id let only one through
            throw new OrderValidationException("This ticket already has a review.");
        }
        logger.LogInformation("Review {ReviewId} added to ticket {Reference}", review.Id, order.Reference);
        return (await Describe([review], [order])).Single();
    }

    public async Task<ReviewSummaryDto> Public(int take = 12)
    {
        var visible = db.Reviews.AsNoTracking().Where(r => !r.IsHidden);
        var byRating = await visible.GroupBy(r => r.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync();
        var count = byRating.Sum(g => g.Count);
        if (count == 0) return new ReviewSummaryDto();
        var average = (double)byRating.Sum(g => g.Rating * g.Count) / count;
        var latest = await visible.OrderByDescending(r => r.CreatedAt).Take(take).ToListAsync();
        return new ReviewSummaryDto
        {
            Average = Math.Round(average, 1),
            Count = count,
            StarCounts = Enumerable.Range(1, 5).Select(n => byRating.Where(g => g.Rating == n).Sum(g => g.Count)).ToList(),
            Reviews = await Describe(latest, await OrdersFor(latest)),
        };
    }

    public async Task<List<AdminReviewDto>> AdminList()
    {
        var all = await db.Reviews.AsNoTracking().OrderByDescending(r => r.CreatedAt).Take(500).ToListAsync();
        var byId = (await OrdersFor(all)).ToDictionary(o => o.Id);
        var described = await Describe(all, byId.Values.ToList());
        Order? OrderOf(Review r) => r.OrderId is { } id ? byId.GetValueOrDefault(id) : null;
        return all.Zip(described, (r, d) => new AdminReviewDto
        {
            Id = r.Id,
            Rating = d.Rating,
            Body = d.Body,
            AuthorName = d.AuthorName,
            ServiceName = d.ServiceName,
            CoachName = d.CoachName,
            Invited = d.Invited,
            CreatedAt = d.CreatedAt,
            IsHidden = r.IsHidden,
            Reference = OrderOf(r)?.Reference ?? "",
            TrackingCode = OrderOf(r)?.TrackingCode ?? Guid.Empty,
        }).ToList();
    }

    public async Task<bool> SetHidden(long id, bool hidden, long? adminId)
    {
        var updated = await db.Reviews.Where(r => r.Id == id).ExecuteUpdateAsync(u => u.SetProperty(r => r.IsHidden, hidden));
        if (updated > 0)
            logger.LogInformation("User {AdminId} set review {ReviewId} hidden={Hidden}", adminId, id, hidden);
        return updated > 0;
    }

    private Task<List<Order>> OrdersFor(List<Review> reviews) => orders.FindByIds(reviews.Where(r => r.OrderId != null).Select(r => r.OrderId!.Value));

    private async Task<List<ReviewDto>> Describe(List<Review> reviews, List<Order> orderList)
    {
        var byId = orderList.ToDictionary(o => o.Id);
        var services = (await catalog.GetAll()).ToDictionary(s => s.Id);
        var names = await accounts.Names(reviews.Select(r => r.CoachId));
        var inviteIds = reviews.Where(r => r.InviteId != null).Select(r => r.InviteId!.Value).ToList();
        var invites = inviteIds.Count == 0 ? [] : await db.ReviewInvites.AsNoTracking()
            .Where(i => inviteIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        return reviews.Select(r =>
        {
            var invite = r.InviteId is { } inv ? invites.GetValueOrDefault(inv) : null;
            var order = r.OrderId is { } oid ? byId.GetValueOrDefault(oid) : null;
            // public: a custom ticket's title is between us and the customer, and services we stopped selling aren't advertised
            var service = order is null ? invite?.ServiceName ?? ""
                : order.IsCustom ? "Custom coaching"
                : order.IsRetiredSale ? "Past service"
                : OrderService.NameOf(order, services.GetValueOrDefault(order.ServiceId));
            var coach = r.CoachId is { } c && names.TryGetValue(c, out var n) ? n.Name : invite?.CoachName;
            return new ReviewDto
            {
                Rating = r.Rating,
                Body = r.Body,
                AuthorName = r.AuthorName,
                ServiceName = service,
                CoachName = coach,
                Invited = invite is not null,
                CreatedAt = r.CreatedAt,
            };
        }).ToList();
    }

    // invites: a one-time link for a customer we served off the site

    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(60);

    public async Task<ReviewInviteDto> CreateInvite(long? adminId, CreateReviewInviteRequest request)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = DateTimeOffset.UtcNow;
        var invite = new ReviewInvite
        {
            TokenHash = Hash(token),
            CustomerName = request.CustomerName.Trim(),
            ServiceName = request.ServiceName.Trim(),
            CoachName = string.IsNullOrWhiteSpace(request.CoachName) ? null : request.CoachName.Trim(),
            CreatedById = adminId,
            CreatedAt = now,
            ExpiresAt = now + InviteLifetime,
        };
        db.ReviewInvites.Add(invite);
        await db.SaveChangesAsync();
        logger.LogInformation("User {AdminId} made review invite {InviteId}", adminId, invite.Id);
        var dto = ToDto(invite, reviewed: false);
        dto.Token = token;
        return dto;
    }

    public async Task<List<ReviewInviteDto>> Invites()
    {
        var invites = await db.ReviewInvites.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(200).ToListAsync();
        var ids = invites.Select(i => (long?)i.Id).ToList();
        var used = (await db.Reviews.AsNoTracking().Where(r => ids.Contains(r.InviteId)).Select(r => r.InviteId!.Value).ToListAsync()).ToHashSet();
        return invites.Select(i => ToDto(i, used.Contains(i.Id))).ToList();
    }

    // takes back a link that hasn't been used; a used one stays with its review
    public async Task DeleteInvite(long id)
    {
        if (await db.Reviews.AnyAsync(r => r.InviteId == id))
            throw new OrderValidationException("This invite has a review. Hide the review instead.");
        await db.ReviewInvites.Where(i => i.Id == id).ExecuteDeleteAsync();
    }

    public async Task<ReviewInviteInfoDto> InviteInfo(string token)
    {
        var invite = await FindInvite(token);
        var review = await db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.InviteId == invite.Id);
        var dto = ToDto(invite, review is not null);
        return new ReviewInviteInfoDto
        {
            CustomerName = dto.CustomerName,
            ServiceName = dto.ServiceName,
            CoachName = dto.CoachName,
            Status = dto.Status,
            Review = review is null ? null : (await Describe([review], [])).Single(),
        };
    }

    // the invited customer writes their review: once, before the link expires
    public async Task<ReviewDto> CreateFromInvite(CreateInvitedReviewRequest request)
    {
        var invite = await FindInvite(request.Token);
        if (await db.Reviews.AnyAsync(r => r.InviteId == invite.Id))
            throw new OrderValidationException("You've already reviewed us with this link. Thank you!");
        if (invite.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new OrderValidationException("This link has expired. Ask us for a new one.");

        var review = new Review
        {
            InviteId = invite.Id,
            AuthorName = string.IsNullOrWhiteSpace(request.AuthorName) ? invite.CustomerName : request.AuthorName.Trim(),
            Rating = request.Rating,
            Body = request.Body.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Reviews.Add(review);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // two submits at once; the unique index on invite_id let only one through
            throw new OrderValidationException("You've already reviewed us with this link. Thank you!");
        }
        logger.LogInformation("Review {ReviewId} added through invite {InviteId}", review.Id, invite.Id);
        return (await Describe([review], [])).Single();
    }

    private async Task<ReviewInvite> FindInvite(string token)
    {
        var hash = Hash(token ?? "");
        return await db.ReviewInvites.AsNoTracking().FirstOrDefaultAsync(i => i.TokenHash == hash)
            ?? throw new OrderNotFoundException();
    }

    private static ReviewInviteDto ToDto(ReviewInvite i, bool reviewed) => new()
    {
        Id = i.Id,
        CustomerName = i.CustomerName,
        ServiceName = i.ServiceName,
        CoachName = i.CoachName,
        Status = reviewed ? ReviewInviteStatus.Reviewed
            : i.ExpiresAt <= DateTimeOffset.UtcNow ? ReviewInviteStatus.Expired : ReviewInviteStatus.Waiting,
        CreatedAt = i.CreatedAt,
        ExpiresAt = i.ExpiresAt,
    };

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
