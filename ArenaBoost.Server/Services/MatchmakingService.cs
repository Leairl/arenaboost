using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes matchmaking_requests. Subscribers ask staff to find them partners from the
// player directory and set up a session, and get one live VOD review call with a pro each billing month. Staff answer each
// request by hand on Admin → Matchmaking.
public class MatchmakingService(
    AppDbContext db,
    MembershipService membership,
    AccountService accounts,
    NotificationService notify,
    ILogger<MatchmakingService> logger)
{
    public const int VodReviewsPerMonth = 1;
    public const int MaxOpenSessions = 3;

    public async Task<MatchmakingDto> Mine(long userId, bool exempt)
    {
        var sub = await membership.Of(userId);
        var member = exempt || MembershipService.IsActive(sub);
        var rows = await db.MatchmakingRequests.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt).Take(30).ToListAsync();
        // admins aren't limited; members get VodReviewsPerMonth each billing month
        var left = 0;
        if (exempt) left = VodReviewsPerMonth;
        else if (member) left = Math.Max(0, VodReviewsPerMonth - await VodReviewsUsed(userId, sub));
        return new MatchmakingDto
        {
            MonthlyPrice = (await membership.Offer()).MonthlyPrice,
            Member = member,
            Exempt = exempt,
            Status = sub?.Status,
            CurrentPeriodEnd = sub?.CurrentPeriodEnd,
            CancelAtPeriodEnd = sub?.CancelAtPeriodEnd ?? false,
            Requests = rows.Select(Describe).ToList(),
            VodReviewsLeft = left,
        };
    }

    public async Task<MatchmakingDto> Create(long userId, bool exempt, CreateMatchmakingRequest request)
    {
        var sub = await membership.Of(userId);
        if (!exempt && !MembershipService.IsActive(sub))
            throw new MatchmakingException("Matchmaking is for subscribers. Subscribe first, then send your request.");

        var character = request.Character.Trim();
        var details = request.Details.Trim();

        string? vod = null;
        if (request.Kind == MatchmakingKind.VodReview)
        {
            if (!Uri.TryCreate(request.VodUrl?.Trim(), UriKind.Absolute, out var url) || (url.Scheme != "https" && url.Scheme != "http"))
                throw new MatchmakingException("Add a link to your VOD, like a YouTube, Twitch or Google Drive link.");
            vod = url.ToString();
            if (!exempt && await VodReviewsUsed(userId, sub) >= VodReviewsPerMonth)
                throw new MatchmakingException("You've used this month's VOD review. You get another when your subscription renews.");
        }
        else if (await db.MatchmakingRequests.CountAsync(r => r.UserId == userId && r.Kind == MatchmakingKind.Session
                     && (r.Status == MatchmakingStatus.Open || r.Status == MatchmakingStatus.InProgress)) >= MaxOpenSessions)
        {
            throw new MatchmakingException($"You have {MaxOpenSessions} session requests waiting. We'll get to them; cancel one to add another.");
        }

        var now = DateTimeOffset.UtcNow;
        var row = new MatchmakingRequest
        {
            UserId = userId,
            Kind = request.Kind,
            Bracket = request.Bracket,
            Character = character,
            Details = details,
            VodUrl = vod,
            Status = MatchmakingStatus.Open,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.MatchmakingRequests.Add(row);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} asked for matchmaking {Kind} #{RequestId}", userId, row.Kind, row.Id);
        await notify.MatchmakingRequested(row);
        return await Mine(userId, exempt);
    }

    public async Task<MatchmakingDto> Cancel(long userId, bool exempt, long requestId)
    {
        var row = await db.MatchmakingRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.UserId == userId)
            ?? throw new MatchmakingException("That request isn't yours.");
        if (row.Status != MatchmakingStatus.Open)
            throw new MatchmakingException("Staff are already working on it. Message us on Discord to change it.");
        row.Status = MatchmakingStatus.Cancelled;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return await Mine(userId, exempt);
    }

    // staff's list: waiting requests first (oldest first), then the latest finished ones
    public async Task<List<AdminMatchmakingRequestDto>> AdminList(bool includeFinished)
    {
        var waiting = await db.MatchmakingRequests.AsNoTracking()
            .Where(r => r.Status == MatchmakingStatus.Open || r.Status == MatchmakingStatus.InProgress)
            .OrderBy(r => r.CreatedAt).ToListAsync();
        var rows = waiting;
        if (includeFinished)
            rows = waiting.Concat(await db.MatchmakingRequests.AsNoTracking()
                .Where(r => r.Status == MatchmakingStatus.Done || r.Status == MatchmakingStatus.Cancelled)
                .OrderByDescending(r => r.UpdatedAt).Take(50).ToListAsync()).ToList();
        var dtos = rows.Select(Describe).ToList();
        var people = await accounts.Names(rows.Select(r => (long?)r.UserId).Concat(rows.Select(r => r.HandledById)));
        return rows.Select((r, i) => new AdminMatchmakingRequestDto
        {
            Request = dtos[i],
            UserId = r.UserId,
            MemberName = people.TryGetValue(r.UserId, out var m) ? m.Name : $"User {r.UserId}",
            MemberDiscord = people.TryGetValue(r.UserId, out var d) ? d.DiscordId : null,
            HandledBy = r.HandledById is { } h && people.TryGetValue(h, out var s) ? s.Name : null,
        }).ToList();
    }

    public async Task AdminUpdate(long adminId, AdminUpdateMatchmakingRequest request)
    {
        var row = await db.MatchmakingRequests.FirstOrDefaultAsync(r => r.Id == request.Id)
            ?? throw new MatchmakingException("That request doesn't exist.");
        var reply = string.IsNullOrWhiteSpace(request.StaffReply) ? null : request.StaffReply.Trim();
        if (request.Status == MatchmakingStatus.Done && reply is null)
            throw new MatchmakingException("Write the member a reply before marking it done: the session's time and players, or what the review call covered.");

        var changed = row.Status != request.Status || row.StaffReply != reply;
        if (!changed) return;
        row.Status = request.Status;
        row.StaffReply = reply;
        row.HandledById = adminId;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        row.CompletedAt = request.Status == MatchmakingStatus.Done ? row.UpdatedAt : null;
        await db.SaveChangesAsync();
        logger.LogInformation("User {AdminId} set matchmaking request #{RequestId} to {Status}", adminId, row.Id, row.Status);
        await notify.MatchmakingUpdated(row);
    }

    // account deletion: withdraw what's waiting and drop what the member wrote
    public Task Forget(long userId) => db.MatchmakingRequests.Where(r => r.UserId == userId)
        .ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, r => r.Status == MatchmakingStatus.Done ? MatchmakingStatus.Done : MatchmakingStatus.Cancelled)
            .SetProperty(r => r.Details, "")
            .SetProperty(r => r.VodUrl, (string?)null)
            .SetProperty(r => r.Character, ""));

    // VOD reviews asked for in the current billing month (the month before the renewal date); a cancelled one doesn't count
    private Task<int> VodReviewsUsed(long userId, MatchmakingSubscription? sub)
    {
        var since = (sub?.CurrentPeriodEnd ?? DateTimeOffset.UtcNow).AddMonths(-1);
        return db.MatchmakingRequests.CountAsync(r => r.UserId == userId && r.Kind == MatchmakingKind.VodReview
            && r.Status != MatchmakingStatus.Cancelled && r.CreatedAt >= since);
    }

    private static MatchmakingRequestDto Describe(MatchmakingRequest r) => new()
    {
        Id = r.Id,
        Kind = r.Kind,
        Bracket = r.Bracket,
        Character = r.Character,
        Details = r.Details,
        VodUrl = r.VodUrl,
        Status = r.Status,
        StaffReply = r.StaffReply,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt,
    };
}
