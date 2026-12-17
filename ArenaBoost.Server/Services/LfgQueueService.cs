using System.Text.RegularExpressions;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes lfg_queue_entries, lfg_groups, lfg_group_members and lfg_group_messages.
// A posting joins the queue; when 2 (2v2) or 3 (3v3) queued players make a group with exactly one healer, the
// others are one of the compositions each of them listed, and their ratings are within every member's rating range
// (±100 unless the player widens it), they're proposed as a group. Everyone accepts within
// Lfg:AcceptMinutes or the group falls apart and the ones who accepted go back into the queue, keeping their place.
public partial class LfgQueueService(
    AppDbContext db,
    LfgPostingService postings,
    LfgCharacterService characterStore,
    AccountService accounts,
    NotificationService notify,
    LfgPaywallService paywall,
    IConfiguration config,
    ILogger<LfgQueueService> logger)
{
    // one matching run at a time, so two runs can't put the same player in two groups (the site runs one server)
    private static readonly SemaphoreSlim MatchLock = new(1, 1);
    private const int CandidateLimit = 200;

    // the rating ranges a player can pick: how far apart the group's ratings may be
    public const int DefaultRange = 100;
    public static readonly int[] Ranges = [100, 150, 200, 300, 400, 500];
    public int DefaultRatingRange => Ranges.Contains(config.GetValue("Lfg:DefaultRatingRange", DefaultRange))
        ? config.GetValue("Lfg:DefaultRatingRange", DefaultRange) : DefaultRange;

    private int CheckRange(int? range) => range switch
    {
        null => DefaultRatingRange,
        { } r when Ranges.Contains(r) => r,
        _ => throw new LfgException($"Pick a rating range of {string.Join(", ", Ranges)}."),
    };
    public TimeSpan AcceptWindow => TimeSpan.FromMinutes(config.GetValue("Lfg:AcceptMinutes", 30));

    // exempt: admins, who can queue without a membership
    public async Task<LfgQueueEntryDto> Enqueue(long userId, long postingId, bool exempt, int? ratingRange = null)
    {
        var range = CheckRange(ratingRange);
        var posting = await postings.OwnActive(userId, postingId);
        await paywall.EnsureCanQueue(userId, exempt);
        var busy = await db.LfgQueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.Bracket == posting.Bracket && e.Status != LfgQueueStatus.Left)
            .Select(e => new { e.Status, GroupStatus = db.LfgGroups.Where(g => g.Id == e.GroupId).Select(g => (LfgGroupStatus?)g.Status).FirstOrDefault() })
            .ToListAsync();
        if (busy.Any(b => b.Status == LfgQueueStatus.Queued || b.GroupStatus is LfgGroupStatus.Proposed or LfgGroupStatus.Formed))
            throw new LfgException($"You're already queued or grouped for {LfgPostingService.Label(posting.Bracket)}. Leave that first.");

        // matched on the ratings the player entered for the character
        var character = await characterStore.Own(userId, posting.CharacterId);

        var entry = new LfgQueueEntry
        {
            PostingId = posting.Id,
            UserId = userId,
            Bracket = posting.Bracket,
            Region = character.Region,
            Role = posting.Role,
            SpecKey = LfgCatalog.SpecKey(character.ClassName, posting.Spec),
            Rating = LfgCharacterService.MatchRating(character, posting.Bracket),
            Comps = posting.Comps,
            RatingRange = range,
            Status = LfgQueueStatus.Queued,
            QueuedAt = DateTimeOffset.UtcNow,
        };
        db.LfgQueueEntries.Add(entry);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} queued posting {PostingId} for {Bracket} at {Rating}", userId, posting.Id, posting.Bracket, entry.Rating);

        await TryMatch(entry.Id);
        return (await Mine(userId)).First(e => e.Id == entry.Id);
    }

    // widens or narrows the rating range of an entry still searching, and looks for a group again right away
    public async Task SetRange(long userId, long entryId, int ratingRange)
    {
        var range = CheckRange(ratingRange);
        var entry = await db.LfgQueueEntries.FirstOrDefaultAsync(e => e.Id == entryId && e.UserId == userId)
            ?? throw new LfgException("That queue entry isn't yours.");
        if (entry.Status != LfgQueueStatus.Queued) throw new LfgException("You can only change the range while searching.");
        entry.RatingRange = range;
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} set queue entry {EntryId} to a rating range of {Range}", userId, entryId, range);
        await TryMatch(entry.Id);
    }

    // leaves the queue, or declines a group that hasn't formed yet
    public async Task Leave(long userId, long entryId)
    {
        var entry = await db.LfgQueueEntries.FirstOrDefaultAsync(e => e.Id == entryId && e.UserId == userId)
            ?? throw new LfgException("That isn't your queue entry.");
        if (entry.Status == LfgQueueStatus.Queued)
        {
            entry.Status = LfgQueueStatus.Left;
            await db.SaveChangesAsync();
            return;
        }
        if (entry is { Status: LfgQueueStatus.Matched, GroupId: { } groupId })
        {
            var group = await db.LfgGroups.FirstAsync(g => g.Id == groupId);
            if (group.Status == LfgGroupStatus.Proposed)
            {
                await Disband(group, [userId], "declined");
                return;
            }
            if (group.Status == LfgGroupStatus.Formed)
                throw new LfgException("Your group has formed. Ask an admin to close it if it isn't working out.");
        }
    }

    // a closed posting stops queueing
    public async Task LeaveForPosting(long userId, long postingId)
    {
        var ids = await db.LfgQueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.PostingId == postingId && e.Status != LfgQueueStatus.Left)
            .Select(e => e.Id).ToListAsync();
        foreach (var id in ids) await Leave(userId, id);
    }

    // account deletion: out of the queue and out of any group still forming
    public async Task LeaveAll(long userId)
    {
        var ids = await db.LfgQueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.Status != LfgQueueStatus.Left).Select(e => e.Id).ToListAsync();
        foreach (var id in ids)
        {
            try { await Leave(userId, id); }
            catch (LfgException) { /* a formed group stays as it is */ }
        }
    }

    public async Task<List<LfgQueueEntryDto>> Mine(long userId)
    {
        var list = await db.LfgQueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.Status != LfgQueueStatus.Left)
            .OrderByDescending(e => e.QueuedAt)
            .Select(e => new LfgQueueEntryDto
            {
                Id = e.Id,
                PostingId = e.PostingId,
                Bracket = e.Bracket,
                Rating = e.Rating,
                RatingRange = e.RatingRange,
                Status = e.Status,
                GroupId = e.GroupId,
                GroupStatus = db.LfgGroups.Where(g => g.Id == e.GroupId).Select(g => (LfgGroupStatus?)g.Status).FirstOrDefault(),
                QueuedAt = e.QueuedAt,
            })
            .ToListAsync();
        // a group an admin closed is finished business
        return list.Where(e => e.Status == LfgQueueStatus.Queued || e.GroupStatus is LfgGroupStatus.Proposed or LfgGroupStatus.Formed).ToList();
    }

    public async Task<(int TwoVsTwo, int ThreeVsThree)> Waiting()
    {
        var counts = await db.LfgQueueEntries.AsNoTracking()
            .Where(e => e.Status == LfgQueueStatus.Queued)
            .GroupBy(e => e.Bracket).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        return (counts.GetValueOrDefault(LfgBracket.TwoVsTwo), counts.GetValueOrDefault(LfgBracket.ThreeVsThree));
    }

    // tries every queued entry, oldest first; the background job calls this, since players who weren't eligible
    // (or groups that fell apart) can make new matches possible
    public async Task MatchAll()
    {
        var ids = await db.LfgQueueEntries.AsNoTracking().Where(e => e.Status == LfgQueueStatus.Queued)
            .OrderBy(e => e.QueuedAt).Select(e => e.Id).Take(1000).ToListAsync();
        foreach (var id in ids) await TryMatch(id);
    }

    // looks for a group that includes this entry; forms the first one found, favouring the longest waiting players
    public async Task<long?> TryMatch(long entryId)
    {
        List<LfgQueueEntry> members;
        LfgComp comp;
        await MatchLock.WaitAsync();
        try
        {
            db.ChangeTracker.Clear();
            var entry = await db.LfgQueueEntries.FirstOrDefaultAsync(e => e.Id == entryId);
            if (entry?.Status != LfgQueueStatus.Queued) return null;

            // the group's spread can't be wider than this player's range; the others' ranges are checked in Find
            var gap = entry.RatingRange;
            var candidates = await db.LfgQueueEntries
                .Where(e => e.Status == LfgQueueStatus.Queued && e.Id != entry.Id && e.UserId != entry.UserId
                    && e.Bracket == entry.Bracket && e.Region == entry.Region
                    && e.Rating >= entry.Rating - gap && e.Rating <= entry.Rating + gap)
                .OrderBy(e => e.QueuedAt).Take(CandidateLimit).ToListAsync();
            // only members (or everyone, with the paywall off) are matched; a lapsed membership waits in the queue
            var eligible = await paywall.Eligible(candidates.Select(c => c.UserId).Append(entry.UserId).Distinct().ToList());
            if (!eligible.Contains(entry.UserId)) return null;
            candidates = candidates.Where(c => eligible.Contains(c.UserId)).ToList();

            var found = Find(entry, candidates, LfgCatalog.Size(entry.Bracket));
            if (found is null) return null;
            (members, comp) = found.Value;

            var group = new LfgGroup
            {
                Bracket = entry.Bracket,
                Region = entry.Region,
                Comp = comp.Key,
                Status = LfgGroupStatus.Proposed,
                CreatedAt = DateTimeOffset.UtcNow,
            };
            db.LfgGroups.Add(group);
            await db.SaveChangesAsync();

            var postingRows = (await postings.ByIds(members.Select(m => m.PostingId))).ToDictionary(p => p.Id);
            var characters = (await characterStore.ByIds(postingRows.Values.Select(p => p.CharacterId))).ToDictionary(c => c.Id);
            foreach (var m in members)
            {
                var posting = postingRows[m.PostingId];
                var character = characters[posting.CharacterId];
                m.Status = LfgQueueStatus.Matched;
                m.GroupId = group.Id;
                db.LfgGroupMembers.Add(new LfgGroupMember
                {
                    GroupId = group.Id,
                    EntryId = m.Id,
                    UserId = m.UserId,
                    CharacterName = character.Name,
                    RealmName = character.RealmName,
                    ClassName = character.ClassName,
                    Spec = posting.Spec,
                    Role = m.Role,
                    Rating = m.Rating,
                });
            }
            await db.SaveChangesAsync();
            logger.LogInformation("LFG group {GroupId} proposed ({Comp}): entries {Entries}", group.Id, comp.Key, string.Join(", ", members.Select(m => m.Id)));

            await notify.LfgMatched(group.Id, LfgPostingService.Label(group.Bracket), members.Select(m => m.UserId), AcceptWindow);
            return group.Id;
        }
        finally
        {
            MatchLock.Release();
        }
    }

    // the first set of players (this entry plus size-1 others, in queue order) with exactly one healer, where for
    // every player the others are one of the compositions they listed, with ratings no further apart than any
    // member's rating range
    public static (List<LfgQueueEntry> Members, LfgComp Comp)? Find(LfgQueueEntry entry, List<LfgQueueEntry> candidates, int size)
    {
        IEnumerable<List<LfgQueueEntry>> Teams()
        {
            if (size == 2)
            {
                foreach (var a in candidates) yield return [entry, a];
                yield break;
            }
            for (var i = 0; i < candidates.Count; i++)
                for (var j = i + 1; j < candidates.Count; j++)
                    if (candidates[i].UserId != candidates[j].UserId)
                        yield return [entry, candidates[i], candidates[j]];
        }

        foreach (var team in Teams())
        {
            if (team.Max(m => m.Rating) - team.Min(m => m.Rating) > team.Min(m => m.RatingRange)) continue;
            var comp = LfgCatalog.CompFor(entry.Bracket, team.Select(m => m.Role).ToList());
            if (comp is null) continue;
            if (team.All(a => LfgCatalog.Wants(LfgCatalog.ParseComps(a.Comps), team.Where(b => b != a).Select(b => b.SpecKey).ToList())))
                return (team, comp);
        }
        return null;
    }

    public async Task<LfgGroupDto> Respond(long userId, long groupId, bool accept)
    {
        var group = await db.LfgGroups.FirstOrDefaultAsync(g => g.Id == groupId) ?? throw new LfgException("That group doesn't exist.");
        var member = await db.LfgGroupMembers.FirstOrDefaultAsync(m => m.GroupId == groupId && m.UserId == userId)
            ?? throw new LfgException("You aren't in that group.");
        if (group.Status != LfgGroupStatus.Proposed) throw new LfgException("This group isn't waiting for answers any more.");

        if (!accept)
        {
            await Disband(group, [userId], "declined");
            return await Group(groupId, userId, isAdmin: false);
        }

        member.Accepted = true;
        member.RespondedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        var members = await db.LfgGroupMembers.Where(m => m.GroupId == groupId).ToListAsync();
        if (members.All(m => m.Accepted == true))
        {
            group.Status = LfgGroupStatus.Formed;
            group.FormedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            logger.LogInformation("LFG group {GroupId} formed", group.Id);
            await notify.LfgFormed(group.Id, LfgPostingService.Label(group.Bracket), members.Select(m => m.UserId));
        }
        return await Group(groupId, userId, isAdmin: false);
    }

    // groups nobody finished answering in time fall apart; those who accepted keep their place in the queue
    public async Task ExpireProposals()
    {
        var before = DateTimeOffset.UtcNow - AcceptWindow;
        var staleIds = await db.LfgGroups.AsNoTracking().Where(g => g.Status == LfgGroupStatus.Proposed && g.CreatedAt < before)
            .Select(g => g.Id).ToListAsync();
        // one at a time and freshly loaded: disbanding re-runs matching, which starts from a clean change tracker
        foreach (var id in staleIds)
        {
            var group = await db.LfgGroups.FirstAsync(g => g.Id == id);
            if (group.Status != LfgGroupStatus.Proposed) continue;
            var silent = await db.LfgGroupMembers.Where(m => m.GroupId == group.Id && m.Accepted != true).Select(m => m.UserId).ToListAsync();
            await Disband(group, silent, "didn't answer in time");
        }
    }

    public async Task AdminClose(long groupId)
    {
        var group = await db.LfgGroups.FirstOrDefaultAsync(g => g.Id == groupId) ?? throw new LfgException("That group doesn't exist.");
        if (group.Status == LfgGroupStatus.Disbanded) return;
        // a group still forming sends everyone back into the queue; a formed one simply ends
        await Disband(group, group.Status == LfgGroupStatus.Proposed ? [] : null, "closed by an admin");
    }

    // ends a group. removed: who leaves the queue (declined, silent); everyone else goes back into the queue.
    // null keeps every entry as it is (a formed group an admin closed).
    private async Task Disband(LfgGroup group, IReadOnlyCollection<long>? removed, string why)
    {
        group.Status = LfgGroupStatus.Disbanded;
        group.ClosedAt = DateTimeOffset.UtcNow;
        var requeued = new List<long>();
        if (removed is not null)
        {
            var entries = await db.LfgQueueEntries.Where(e => e.GroupId == group.Id).ToListAsync();
            foreach (var e in entries)
            {
                e.GroupId = null;
                if (removed.Contains(e.UserId)) e.Status = LfgQueueStatus.Left;
                else
                {
                    e.Status = LfgQueueStatus.Queued;
                    requeued.Add(e.Id);
                }
            }
        }
        await db.SaveChangesAsync();
        logger.LogInformation("LFG group {GroupId} disbanded: {Why}", group.Id, why);
        foreach (var id in requeued) await TryMatch(id);
    }

    public async Task<LfgGroupDto> Group(long groupId, long viewerId, bool isAdmin)
    {
        var group = await db.LfgGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId) ?? throw new LfgException("That group doesn't exist.");
        var members = await db.LfgGroupMembers.AsNoTracking().Where(m => m.GroupId == groupId).OrderBy(m => m.Id).ToListAsync();
        var isMember = members.Any(m => m.UserId == viewerId);
        if (!isMember && !isAdmin) throw new TicketForbiddenException();
        return (await Describe([group], members, viewerId, isAdmin))[0];
    }

    public async Task<List<LfgGroupDto>> AdminGroups()
    {
        var since = DateTimeOffset.UtcNow.AddDays(-14);
        var groups = await db.LfgGroups.AsNoTracking()
            .Where(g => g.Status != LfgGroupStatus.Disbanded || g.ClosedAt > since)
            .OrderBy(g => g.Status == LfgGroupStatus.Formed && g.DiscordReadyAt == null ? 0 : g.Status == LfgGroupStatus.Proposed ? 1 : g.Status == LfgGroupStatus.Formed ? 2 : 3)
            .ThenByDescending(g => g.CreatedAt).Take(200).ToListAsync();
        var ids = groups.Select(g => g.Id).ToList();
        var members = await db.LfgGroupMembers.AsNoTracking().Where(m => ids.Contains(m.GroupId)).OrderBy(m => m.Id).ToListAsync();
        return await Describe(groups, members, viewerId: 0, isAdmin: true);
    }

    private async Task<List<LfgGroupDto>> Describe(List<LfgGroup> groups, List<LfgGroupMember> members, long viewerId, bool isAdmin)
    {
        var userIds = members.Select(m => m.UserId).Distinct().ToList();
        var names = await accounts.Names(userIds.Select(id => (long?)id));
        // the BattleTag each member entered on the character they queued with
        var entryIds = members.Select(m => m.EntryId).ToList();
        var tags = await db.LfgQueueEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id))
            .Join(db.LfgPostings, e => e.PostingId, p => p.Id, (e, p) => new { e.Id, p.CharacterId })
            .Join(db.LfgCharacters, x => x.CharacterId, c => c.Id, (x, c) => new { x.Id, c.BattleTag })
            .ToDictionaryAsync(x => x.Id, x => x.BattleTag);
        return groups.Select(g =>
        {
            var mine = members.Where(m => m.GroupId == g.Id).ToList();
            // contact details only once everyone has said yes (or for admins)
            var showContacts = isAdmin || g.Status == LfgGroupStatus.Formed;
            return new LfgGroupDto
            {
                Id = g.Id,
                Bracket = g.Bracket,
                Region = g.Region,
                Status = g.Status,
                CompLabel = LfgCatalog.Label(g.Comp),
                Members = mine.Select(m => new LfgGroupMemberDto
                {
                    CharacterName = m.CharacterName,
                    RealmName = m.RealmName,
                    ClassName = m.ClassName,
                    Spec = m.Spec,
                    Role = m.Role,
                    Rating = m.Rating,
                    Accepted = m.Accepted,
                    IsMe = m.UserId == viewerId,
                    DisplayName = showContacts ? names.GetValueOrDefault(m.UserId).Name : null,
                    DiscordId = showContacts ? names.GetValueOrDefault(m.UserId).DiscordId : null,
                    BattleTag = showContacts ? tags.GetValueOrDefault(m.EntryId) : null,
                }).ToList(),
                DiscordInviteUrl = showContacts ? g.DiscordInviteUrl : null,
                DiscordReadyAt = g.DiscordReadyAt,
                DiscordReadyBy = g.DiscordReadyBy,
                CreatedAt = g.CreatedAt,
                FormedAt = g.FormedAt,
                RespondBy = g.Status == LfgGroupStatus.Proposed ? g.CreatedAt + AcceptWindow : null,
                ViewerIsMember = mine.Any(m => m.UserId == viewerId),
            };
        }).ToList();
    }

    // a member or an admin shares the Discord invite and/or marks the Discord group as set up
    public async Task<LfgGroupDto> SetDiscord(long viewerId, bool isAdmin, string viewerName, LfgDiscordRequest request)
    {
        var group = await FormedGroupFor(viewerId, isAdmin, request.GroupId);
        var invite = string.IsNullOrWhiteSpace(request.InviteUrl) ? null : request.InviteUrl.Trim();
        if (invite is not null && !DiscordInvite().IsMatch(invite))
            throw new LfgException("Paste a Discord invite link, like https://discord.gg/abc123.");
        group.DiscordInviteUrl = invite;
        if (request.Ready && group.DiscordReadyAt is null)
        {
            group.DiscordReadyAt = DateTimeOffset.UtcNow;
            group.DiscordReadyBy = isAdmin ? "an admin" : viewerName;
        }
        else if (!request.Ready)
        {
            group.DiscordReadyAt = null;
            group.DiscordReadyBy = null;
        }
        await db.SaveChangesAsync();
        return await Group(group.Id, viewerId, isAdmin);
    }

    public async Task<List<TicketMessageDto>> Messages(long viewerId, bool isAdmin, long groupId)
    {
        await FormedGroupFor(viewerId, isAdmin, groupId);
        return await db.LfgGroupMessages.AsNoTracking().Where(m => m.GroupId == groupId).OrderBy(m => m.CreatedAt)
            .Select(m => new TicketMessageDto
            {
                AuthorName = m.AuthorName,
                AuthorRole = m.AuthorRole,
                Body = m.Body,
                Mine = m.AuthorId == viewerId,
                CreatedAt = m.CreatedAt,
            }).ToListAsync();
    }

    public async Task<TicketMessageDto> PostMessage(long viewerId, bool isAdmin, string viewerName, LfgGroupMessageRequest request)
    {
        var group = await FormedGroupFor(viewerId, isAdmin, request.GroupId);
        var isMember = await db.LfgGroupMembers.AnyAsync(m => m.GroupId == group.Id && m.UserId == viewerId);
        var message = new LfgGroupMessage
        {
            GroupId = group.Id,
            AuthorId = viewerId,
            AuthorName = viewerName,
            AuthorRole = isMember ? "Member" : "Admin",
            Body = request.Body.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.LfgGroupMessages.Add(message);
        await db.SaveChangesAsync();
        return new TicketMessageDto { AuthorName = message.AuthorName, AuthorRole = message.AuthorRole, Body = message.Body, Mine = true, CreatedAt = message.CreatedAt };
    }

    // the group's chat and Discord are for its members (and admins) once everyone has accepted
    private async Task<LfgGroup> FormedGroupFor(long viewerId, bool isAdmin, long groupId)
    {
        var group = await db.LfgGroups.FirstOrDefaultAsync(g => g.Id == groupId) ?? throw new LfgException("That group doesn't exist.");
        if (!isAdmin && !await db.LfgGroupMembers.AnyAsync(m => m.GroupId == groupId && m.UserId == viewerId))
            throw new TicketForbiddenException();
        if (group.Status != LfgGroupStatus.Formed)
            throw new LfgException(group.Status == LfgGroupStatus.Proposed ? "The chat opens once everyone has accepted." : "This group is closed.");
        return group;
    }

    [GeneratedRegex(@"^https://(discord\.gg|discord\.com/invite)/[A-Za-z0-9-]{2,40}/?$")]
    private static partial Regex DiscordInvite();
}
