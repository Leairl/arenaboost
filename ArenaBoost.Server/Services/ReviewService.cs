using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes the reviews table
public class ReviewService(AppDbContext db, OrderService orders, CatalogService catalog, AccountService accounts,
    ILogger<ReviewService> logger)
{
    // the buyer deleted their account: their reviews stay, without their name
    public Task AnonymizeAuthor(List<long> orderIds) => db.Reviews
        .Where(r => orderIds.Contains(r.OrderId))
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
            CoachId = order.BoosterId,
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

    public async Task<ReviewSummaryDto> Public(int take = 9)
    {
        var visible = db.Reviews.AsNoTracking().Where(r => !r.IsHidden);
        var count = await visible.CountAsync();
        if (count == 0) return new ReviewSummaryDto();
        var average = await visible.AverageAsync(r => r.Rating);
        var latest = await visible.OrderByDescending(r => r.CreatedAt).Take(take).ToListAsync();
        return new ReviewSummaryDto
        {
            Average = Math.Round(average, 1),
            Count = count,
            Reviews = await Describe(latest, await OrdersFor(latest)),
        };
    }

    public async Task<List<AdminReviewDto>> AdminList()
    {
        var all = await db.Reviews.AsNoTracking().OrderByDescending(r => r.CreatedAt).Take(500).ToListAsync();
        var byId = (await OrdersFor(all)).ToDictionary(o => o.Id);
        var described = await Describe(all, byId.Values.ToList());
        return all.Zip(described, (r, d) => new AdminReviewDto
        {
            Id = r.Id,
            Rating = d.Rating,
            Body = d.Body,
            AuthorName = d.AuthorName,
            ServiceName = d.ServiceName,
            CoachName = d.CoachName,
            CreatedAt = d.CreatedAt,
            IsHidden = r.IsHidden,
            Reference = byId.GetValueOrDefault(r.OrderId)?.Reference ?? "",
            TrackingCode = byId.GetValueOrDefault(r.OrderId)?.TrackingCode ?? Guid.Empty,
        }).ToList();
    }

    public async Task<bool> SetHidden(long id, bool hidden, long? adminId)
    {
        var updated = await db.Reviews.Where(r => r.Id == id).ExecuteUpdateAsync(u => u.SetProperty(r => r.IsHidden, hidden));
        if (updated > 0)
            logger.LogInformation("User {AdminId} set review {ReviewId} hidden={Hidden}", adminId, id, hidden);
        return updated > 0;
    }

    private Task<List<Order>> OrdersFor(List<Review> reviews) => orders.FindByIds(reviews.Select(r => r.OrderId));

    private async Task<List<ReviewDto>> Describe(List<Review> reviews, List<Order> orderList)
    {
        var byId = orderList.ToDictionary(o => o.Id);
        var services = (await catalog.GetAll()).ToDictionary(s => s.Id);
        var names = await accounts.Names(reviews.Select(r => r.CoachId));
        return reviews.Select(r => new ReviewDto
        {
            Rating = r.Rating,
            Body = r.Body,
            AuthorName = r.AuthorName,
            ServiceName = byId.TryGetValue(r.OrderId, out var o) && services.TryGetValue(o.ServiceId, out var s) ? s.Name : "",
            CoachName = r.CoachId is { } c && names.TryGetValue(c, out var n) ? n.Name : null,
            CreatedAt = r.CreatedAt,
        }).ToList();
    }
}
