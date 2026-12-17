using System.Text.RegularExpressions;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

public static class LfgRegions
{
    public static readonly string[] All = ["us", "eu", "kr", "tw"];
    public static bool Valid(string region) => All.Contains(region);
}

// the only class that reads and writes lfg_characters. Players add their own characters and enter their current
// rating (CR) and best-ever rating (XP); nothing is checked with Blizzard.
public partial class LfgCharacterService(AppDbContext db, ILogger<LfgCharacterService> logger)
{
    public const int MaxCharacters = 30;
    public const int MaxRating = 4000;

    public async Task<LfgCharacter> Save(long userId, SaveLfgCharacterRequest request)
    {
        var region = request.Region.Trim().ToLowerInvariant();
        if (!LfgRegions.Valid(region)) throw new LfgException("Pick a region: US, EU, KR or TW.");
        var name = request.Name.Trim();
        if (!NamePattern().IsMatch(name)) throw new LfgException("Character names are 2 to 12 letters.");
        name = char.ToUpperInvariant(name[0]) + name[1..].ToLowerInvariant();
        var realm = Spaces().Replace(request.Realm.Trim(), " ");
        if (!RealmPattern().IsMatch(realm)) throw new LfgException("Enter the realm name, like Area 52 or Mal'Ganis.");
        var cls = LfgCatalog.Classes.FirstOrDefault(c => string.Equals(c.Name, request.ClassName.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new LfgException("Pick a class.");
        var battleTag = string.IsNullOrWhiteSpace(request.BattleTag) ? null : request.BattleTag.Trim();
        if (battleTag is not null && !BattleTagPattern().IsMatch(battleTag)) throw new LfgException("A BattleTag looks like Name#1234.");
        int[] ratings = [request.Rating2v2, request.Rating3v3, request.Best2v2, request.Best3v3];
        if (ratings.Any(r => r is < 0 or > MaxRating)) throw new LfgException($"Ratings are between 0 and {MaxRating}.");

        var slug = Slug(realm);
        var now = DateTimeOffset.UtcNow;
        LfgCharacter row;
        if (request.Id is { } id)
        {
            row = await db.LfgCharacters.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId && c.Active)
                ?? throw new LfgException("That character isn't one of yours.");
            if (row.ClassName != cls.Name && await HasActivePostings(row.Id))
                throw new LfgException("Close this character's postings before changing its class.");
            if (await db.LfgCharacters.AnyAsync(c => c.Id != row.Id && c.UserId == userId && c.Region == region && c.RealmSlug == slug && c.Name == name))
                throw new LfgException($"You already have {name} on {realm}.");
        }
        else
        {
            // added before and removed: bring the same character back
            row = await db.LfgCharacters.FirstOrDefaultAsync(c => c.UserId == userId && c.Region == region && c.RealmSlug == slug && c.Name == name)
                ?? db.LfgCharacters.Add(new LfgCharacter { UserId = userId, CreatedAt = now }).Entity;
            if (row.Active && row.Id != 0) throw new LfgException($"You already added {name} on {realm}.");
            if (await db.LfgCharacters.CountAsync(c => c.UserId == userId && c.Active) >= MaxCharacters)
                throw new LfgException($"You can add up to {MaxCharacters} characters.");
            row.Active = true;
        }

        row.Region = region;
        row.Name = name;
        row.RealmName = realm;
        row.RealmSlug = slug;
        row.ClassName = cls.Name;
        row.BattleTag = battleTag;
        row.Rating2v2 = request.Rating2v2;
        row.Rating3v3 = request.Rating3v3;
        // the best ever can't be lower than what the character has now
        row.Best2v2 = Math.Max(request.Best2v2, request.Rating2v2);
        row.Best3v3 = Math.Max(request.Best3v3, request.Rating3v3);
        row.RatingsUpdatedAt = now;
        await db.SaveChangesAsync();

        // players still searching are matched on the new rating; the background job looks for groups again
        foreach (var bracket in new[] { LfgBracket.TwoVsTwo, LfgBracket.ThreeVsThree })
        {
            var rating = MatchRating(row, bracket);
            await db.LfgQueueEntries
                .Where(e => e.Status == LfgQueueStatus.Queued && e.Bracket == bracket
                    && db.LfgPostings.Any(p => p.Id == e.PostingId && p.CharacterId == row.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Rating, rating));
        }
        logger.LogInformation("User {UserId} saved LFG character {CharacterId} ({Class})", userId, row.Id, row.ClassName);
        return row;
    }

    public async Task Remove(long userId, long characterId)
    {
        var row = await db.LfgCharacters.FirstOrDefaultAsync(c => c.Id == characterId && c.UserId == userId && c.Active)
            ?? throw new LfgException("That character isn't one of yours.");
        if (await HasActivePostings(row.Id)) throw new LfgException("Close this character's postings before removing it.");
        row.Active = false;
        await db.SaveChangesAsync();
    }

    private Task<bool> HasActivePostings(long characterId) =>
        db.LfgPostings.AnyAsync(p => p.CharacterId == characterId && p.Status == LfgPostingStatus.Active);

    // the player's characters, by name
    public Task<List<LfgCharacter>> Characters(long userId) => db.LfgCharacters.AsNoTracking()
        .Where(c => c.UserId == userId && c.Active)
        .OrderBy(c => c.Name).ThenBy(c => c.RealmName)
        .ToListAsync();

    public Task<List<LfgCharacter>> ByIds(IEnumerable<long> ids)
    {
        var set = ids.Distinct().ToList();
        return db.LfgCharacters.AsNoTracking().Where(c => set.Contains(c.Id)).ToListAsync();
    }

    // one of the player's own characters, not removed
    public async Task<LfgCharacter> Own(long userId, long characterId) =>
        await db.LfgCharacters.AsNoTracking().FirstOrDefaultAsync(c => c.Id == characterId && c.UserId == userId && c.Active)
        ?? throw new LfgException("That character isn't one of yours. Add it under Your characters first.");

    // account deletion: the characters stay only as history for past groups
    public async Task Forget(long userId) =>
        await db.LfgCharacters.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Active, false).SetProperty(c => c.BattleTag, (string?)null));

    // the rating the queue matches on: the current rating in the bracket, else the best ever
    public static int MatchRating(LfgCharacter c, LfgBracket bracket)
    {
        var current = bracket == LfgBracket.TwoVsTwo ? c.Rating2v2 : c.Rating3v3;
        return current > 0 ? current : bracket == LfgBracket.TwoVsTwo ? c.Best2v2 : c.Best3v3;
    }

    // the realm as the armory spells it: lower case, spaces to dashes, no apostrophes ("Mal'Ganis" → "malganis")
    public static string Slug(string realm) => Spaces().Replace(realm.Trim().ToLowerInvariant().Replace("'", ""), "-");

    public static LfgCharacterDto ToDto(LfgCharacter c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        RealmName = c.RealmName,
        Region = c.Region,
        ClassName = c.ClassName,
        BattleTag = c.BattleTag,
        Rating2v2 = c.Rating2v2,
        Rating3v3 = c.Rating3v3,
        Best2v2 = c.Best2v2,
        Best3v3 = c.Best3v3,
        RatingsUpdatedAt = c.RatingsUpdatedAt,
        ArmoryUrl = $"https://worldofwarcraft.blizzard.com/{ArmoryLocale(c.Region)}/character/{c.Region}/{c.RealmSlug}/{c.Name.ToLowerInvariant()}",
    };

    private static string ArmoryLocale(string region) => region switch
    {
        "eu" => "en-gb",
        "kr" => "ko-kr",
        "tw" => "zh-tw",
        _ => "en-us",
    };

    [GeneratedRegex(@"^\p{L}{2,12}$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^[\p{L}0-9][\p{L}0-9 '\-]{0,38}[\p{L}0-9]$")]
    private static partial Regex RealmPattern();

    [GeneratedRegex(@"^\p{L}[\p{L}0-9]{1,15}#\d{3,6}$")]
    private static partial Regex BattleTagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
