using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes matchmaking_requests. Matchmaking members (the monthly LFG membership) ask
// staff to find them partners from the player directory and set up a session, and get one VOD review from a pro each
// billing month. Staff answer each request by hand on Admin → LFG.
public class MatchmakingService(
    AppDbContext db,
    LfgCharacterService characterStore,
    AccountService accounts,
    NotificationService notify,
    ILogger<MatchmakingService> logger)
{
    public const int VodReviewsPerMonth = 1;
    public const int MaxOpenSessions = 3;

    public async Task<MatchmakingDto> Mine(long userId, bool exempt)
    {
        var sub = await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        var member = exempt || LfgPaywallService.IsActive(sub);
        var rows = await db.MatchmakingRequests.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt).Take(30).ToListAsync();
        // admins aren't limited; members get VodReviewsPerMonth each billing month
        var left = 0;
        if (exempt) left = VodReviewsPerMonth;
        else if (member) left = Math.Max(0, VodReviewsPerMonth - await VodReviewsUsed(userId, sub));
        return new MatchmakingDto
        {
            Requests = await Describe(rows),
            Member = member,
            VodReviewsLeft = left,
            ResetsAt = sub?.CurrentPeriodEnd,
        };
    }

    public async Task<MatchmakingDto> Create(long userId, bool exempt, CreateMatchmakingRequest request)
    {
        var sub = await db.LfgSubscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        if (!exempt && !LfgPaywallService.IsActive(sub))
            throw new LfgException("Matchmaking is for members. Start a membership under My LFG first.");

        long? characterId = null;
        if (request.CharacterId is { } id) characterId = (await characterStore.Own(userId, id)).Id;
        var details = request.Details.Trim();

        string? vod = null;
        if (request.Kind == MatchmakingKind.VodReview)
        {
            if (!Uri.TryCreate(request.VodUrl?.Trim(), UriKind.Absolute, out var url) || (url.Scheme != "https" && url.Scheme != "http"))
                throw new LfgException("Add a link to your VOD, like a YouTube, Twitch or Google Drive link.");
            vod = url.ToString();
            if (!exempt && await VodReviewsUsed(userId, sub) >= VodReviewsPerMonth)
                throw new LfgException("You've used this month's VOD review. You get another when your membership renews.");
        }
        else if (await db.MatchmakingRequests.CountAsync(r => r.UserId == userId && r.Kind == MatchmakingKind.Session
                     && (r.Status == MatchmakingStatus.Open || r.Status == MatchmakingStatus.InProgress)) >= MaxOpenSessions)
        {
            throw new LfgException($"You have {MaxOpenSessions} session requests waiting. We'll get to them; cancel one to add another.");
        }

        var now = DateTimeOffset.UtcNow;
        var row = new MatchmakingRequest
        {
            UserId = userId,
            Kind = request.Kind,
            Bracket = request.Bracket,
            CharacterId = characterId,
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
            ?? throw new LfgException("That request isn't yours.");
        if (row.Status != MatchmakingStatus.Open)
            throw new LfgException("Staff are already working on it. Message us on Discord to change it.");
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
        var dtos = await Describe(rows);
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
            ?? throw new LfgException("That request doesn't exist.");
        var reply = string.IsNullOrWhiteSpace(request.StaffReply) ? null : request.StaffReply.Trim();
        if (request.Status == MatchmakingStatus.Done && reply is null)
            throw new LfgException("Write the member a reply before marking it done: the session's time and players, or the review.");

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
            .SetProperty(r => r.CharacterId, (long?)null));

    // VOD reviews asked for in the current billing month (the month before the renewal date); a cancelled one doesn't count
    private Task<int> VodReviewsUsed(long userId, LfgSubscription? sub)
    {
        var since = (sub?.CurrentPeriodEnd ?? DateTimeOffset.UtcNow).AddMonths(-1);
        return db.MatchmakingRequests.CountAsync(r => r.UserId == userId && r.Kind == MatchmakingKind.VodReview
            && r.Status != MatchmakingStatus.Cancelled && r.CreatedAt >= since);
    }

    private async Task<List<MatchmakingRequestDto>> Describe(List<MatchmakingRequest> rows)
    {
        var characters = (await characterStore.ByIds(rows.Where(r => r.CharacterId != null).Select(r => r.CharacterId!.Value)))
            .ToDictionary(c => c.Id);
        return rows.Select(r => new MatchmakingRequestDto
        {
            Id = r.Id,
            Kind = r.Kind,
            Bracket = r.Bracket,
            Character = r.CharacterId is { } c && characters.TryGetValue(c, out var ch) ? LfgCharacterService.ToDto(ch) : null,
            Details = r.Details,
            VodUrl = r.VodUrl,
            Status = r.Status,
            StaffReply = r.StaffReply,
            CreatedAt = r.CreatedAt,
            UpdatedAt = r.UpdatedAt,
        }).ToList();
    }
}
