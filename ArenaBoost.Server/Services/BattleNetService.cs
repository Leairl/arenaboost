using System.Security.Cryptography;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes battle_net_links and lfg_characters. A player proves which characters are
// theirs by signing in to Battle.net (OAuth); their PvP record is then read from Blizzard, never typed in.
public class BattleNetService(AppDbContext db, IBlizzardApi blizzard, IMemoryCache cache, ILogger<BattleNetService> logger)
{
    // how old a character's PvP record may get before it's read again on use
    public static readonly TimeSpan FreshFor = TimeSpan.FromHours(6);

    public bool Enabled => blizzard.Enabled;

    // the Battle.net sign-in page to send the player to; the state ties the answer back to this player
    public string StartLink(long userId, string region, string redirectUri)
    {
        if (!blizzard.Enabled) throw new LfgException("Battle.net verification isn't set up on this site yet.");
        if (!BattleNetRegions.Valid(region)) throw new LfgException("Pick a region: US, EU, KR or TW.");
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        cache.Set($"bnet-state:{state}", (userId, region), TimeSpan.FromMinutes(10));
        return blizzard.AuthorizeUrl(region, state, redirectUri, userId);
    }

    // Battle.net sent the player back: read their account and characters and save them
    public async Task<int> CompleteLink(long userId, string state, string code, string redirectUri)
    {
        if (!cache.TryGetValue<(long UserId, string Region)>($"bnet-state:{state}", out var pending) || pending.UserId != userId)
            throw new LfgException("That Battle.net sign-in expired or wasn't started here. Please try again.");
        cache.Remove($"bnet-state:{state}");
        var region = pending.Region;

        var account = await blizzard.ReadAccount(region, code, redirectUri);
        return await SaveAccount(userId, region, account);
    }

    // saves the Battle.net account and its characters as this player's; the OAuth callback and, in development,
    // the LFG test players (LfgDevService) come through here
    public async Task<int> SaveAccount(long userId, string region, BlizzardAccount account)
    {
        if (await db.BattleNetLinks.AnyAsync(l => l.BattleNetId == account.BattleNetId && l.UserId != userId))
            throw new LfgException("That Battle.net account is already linked to another account on this site.");

        var now = DateTimeOffset.UtcNow;
        var link = await db.BattleNetLinks.FirstOrDefaultAsync(l => l.UserId == userId);
        if (link is null) db.BattleNetLinks.Add(link = new BattleNetLink { UserId = userId, LinkedAt = now });
        link.BattleNetId = account.BattleNetId;
        link.BattleTag = account.BattleTag;
        link.Region = region;
        link.LinkedAt = now;

        var ids = account.Characters.Select(c => c.Id).ToList();
        var known = await db.LfgCharacters
            .Where(c => c.Region == region && (ids.Contains(c.BlizzardId) || c.UserId == userId))
            .ToListAsync();
        foreach (var c in account.Characters)
        {
            var row = known.FirstOrDefault(k => k.BlizzardId == c.Id);
            if (row is null) db.LfgCharacters.Add(row = new LfgCharacter { Region = region, BlizzardId = c.Id, LinkedAt = now });
            // a character that moved to this Battle.net account now belongs to this player
            row.UserId = userId;
            row.Name = c.Name;
            row.RealmSlug = c.RealmSlug;
            row.RealmName = c.RealmName;
            row.ClassName = c.ClassName;
            row.Level = c.Level;
            row.Faction = c.Faction;
            row.OnAccount = true;
        }
        // characters this player had in the region that aren't on the account any more
        foreach (var gone in known.Where(k => k.UserId == userId && !ids.Contains(k.BlizzardId)))
            gone.OnAccount = false;

        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} linked Battle.net account {BattleTag} ({Region}) with {Count} characters",
            userId, account.BattleTag, region, account.Characters.Count);
        return account.Characters.Count;
    }

    public Task<BattleNetLink?> Link(long userId) => db.BattleNetLinks.AsNoTracking().FirstOrDefaultAsync(l => l.UserId == userId);

    public Task<Dictionary<long, string>> BattleTags(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        return db.BattleNetLinks.AsNoTracking().Where(l => ids.Contains(l.UserId)).ToDictionaryAsync(l => l.UserId, l => l.BattleTag);
    }

    // the player's characters, highest level first; those still on the account come first
    public Task<List<LfgCharacter>> Characters(long userId) => db.LfgCharacters.AsNoTracking()
        .Where(c => c.UserId == userId)
        .OrderByDescending(c => c.OnAccount).ThenByDescending(c => c.Level).ThenBy(c => c.Name)
        .ToListAsync();

    public Task<List<LfgCharacter>> ByIds(IEnumerable<long> ids)
    {
        var set = ids.Distinct().ToList();
        return db.LfgCharacters.AsNoTracking().Where(c => set.Contains(c.Id)).ToListAsync();
    }

    // one of the player's own characters, still on their Battle.net account
    public async Task<LfgCharacter> Own(long userId, long characterId) =>
        await db.LfgCharacters.AsNoTracking().FirstOrDefaultAsync(c => c.Id == characterId && c.UserId == userId && c.OnAccount)
        ?? throw new LfgException("That character isn't on your linked Battle.net account. Link it again to refresh your characters.");

    // reads the character's PvP record from Blizzard now, unless it was read recently
    public async Task<LfgCharacter> RefreshPvp(long characterId, bool force = false)
    {
        var row = await db.LfgCharacters.FirstAsync(c => c.Id == characterId);
        if (!force && row.PvpCheckedAt > DateTimeOffset.UtcNow - FreshFor) return row;

        var pvp = await blizzard.ReadPvp(row.Region, row.RealmSlug, row.Name)
            ?? throw new LfgException($"Blizzard has no public profile for {row.Name} right now. Log in to the character once, then try again.");
        row.ClassName = pvp.ClassName;
        row.ActiveSpec = pvp.ActiveSpec;
        row.Level = pvp.Level;
        row.Rating2v2 = pvp.Rating2v2;
        row.Rating3v3 = pvp.Rating3v3;
        row.ShuffleRatings = string.Join(";", pvp.ShuffleRatings.Select(kv => $"{kv.Key}={kv.Value}"));
        row.Best2v2 = pvp.Best2v2;
        row.Best3v3 = pvp.Best3v3;
        row.GladiatorCount = pvp.GladiatorCount;
        row.RankOneTitles = string.Join(";", pvp.RankOneTitles);
        row.PvpCheckedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return row;
    }

    // characters whose record is older than FreshFor, oldest first, for the background refresh
    public Task<List<long>> Stale(IEnumerable<long> characterIds, int take)
    {
        var ids = characterIds.Distinct().ToList();
        var before = DateTimeOffset.UtcNow - FreshFor;
        return db.LfgCharacters.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.OnAccount && (c.PvpCheckedAt == null || c.PvpCheckedAt < before))
            .OrderBy(c => c.PvpCheckedAt).Take(take).Select(c => c.Id).ToListAsync();
    }

    // account deletion: forget the Battle.net account; the characters stay only as history for past groups
    public async Task Forget(long userId)
    {
        await db.BattleNetLinks.Where(l => l.UserId == userId).ExecuteDeleteAsync();
        await db.LfgCharacters.Where(c => c.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(c => c.OnAccount, false));
    }

    public static Dictionary<string, int> ParseShuffle(string text) => text
        .Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(p => p.Split('='))
        .Where(p => p.Length == 2 && int.TryParse(p[1], out _))
        .ToDictionary(p => p[0], p => int.Parse(p[1]));

    // the rating the queue matches on: this season's rating in the bracket, else the spec's Solo Shuffle rating,
    // else the highest rating the character ever reached in the bracket
    public static int MatchRating(LfgCharacter c, LfgBracket bracket, string spec)
    {
        var current = bracket == LfgBracket.TwoVsTwo ? c.Rating2v2 : c.Rating3v3;
        if (current > 0) return current;
        if (ParseShuffle(c.ShuffleRatings).TryGetValue(spec, out var shuffle) && shuffle > 0) return shuffle;
        return bracket == LfgBracket.TwoVsTwo ? c.Best2v2 : c.Best3v3;
    }

    public static LfgCharacterDto ToDto(LfgCharacter c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        RealmName = c.RealmName,
        Region = c.Region,
        ClassName = c.ClassName,
        ActiveSpec = c.ActiveSpec,
        Level = c.Level,
        Faction = c.Faction,
        Rating2v2 = c.Rating2v2,
        Rating3v3 = c.Rating3v3,
        ShuffleRatings = ParseShuffle(c.ShuffleRatings),
        Best2v2 = c.Best2v2,
        Best3v3 = c.Best3v3,
        GladiatorCount = c.GladiatorCount,
        RankOneTitles = c.RankOneTitles.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList(),
        PvpCheckedAt = c.PvpCheckedAt,
        OnAccount = c.OnAccount,
        ArmoryUrl = $"https://worldofwarcraft.blizzard.com/{ArmoryLocale(c.Region)}/character/{c.Region}/{c.RealmSlug}/{c.Name.ToLowerInvariant()}",
    };

    private static string ArmoryLocale(string region) => region switch
    {
        "eu" => "en-gb",
        "kr" => "ko-kr",
        "tw" => "zh-tw",
        _ => "en-us",
    };
}
