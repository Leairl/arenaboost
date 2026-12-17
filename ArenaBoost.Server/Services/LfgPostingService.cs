using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes lfg_postings. A posting's character, class and ratings come from the
// player's verified Battle.net characters; only the spec, bracket, compositions and note are the player's choice,
// and the spec has to be one their class has.
public class LfgPostingService(AppDbContext db, BattleNetService battleNet, ProfilePictureService pictures, ILogger<LfgPostingService> logger)
{
    public const int MaxActivePerUser = 10;

    public async Task<LfgPostingDto> Create(long userId, CreateLfgPostingRequest request)
    {
        var character = await battleNet.Own(userId, request.CharacterId);
        // the class is checked against Blizzard right now, so the posting can't claim a stale or wrong class
        character = await battleNet.RefreshPvp(character.Id);

        var spec = LfgCatalog.Spec(character.ClassName, request.Spec.Trim())
            ?? throw new LfgException($"{character.Name} is a {character.ClassName}; pick one of that class's specs.");
        var (comps, problem) = LfgCatalog.CheckComps(request.Bracket, spec.Role, request.Comps);
        if (comps is null) throw new LfgException(problem!);

        if (await db.LfgPostings.CountAsync(p => p.UserId == userId && p.Status == LfgPostingStatus.Active) >= MaxActivePerUser)
            throw new LfgException($"You can have up to {MaxActivePerUser} postings. Close one first.");
        if (await db.LfgPostings.AnyAsync(p => p.UserId == userId && p.Status == LfgPostingStatus.Active
                && p.CharacterId == character.Id && p.Bracket == request.Bracket && p.Spec == spec.Name))
            throw new LfgException($"You already have a {Label(request.Bracket)} posting for {spec.Name} {character.Name}.");

        var now = DateTimeOffset.UtcNow;
        var posting = new LfgPosting
        {
            UserId = userId,
            CharacterId = character.Id,
            Bracket = request.Bracket,
            Spec = spec.Name,
            Role = spec.Role,
            Comps = LfgCatalog.CompsText(comps),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            Status = LfgPostingStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.LfgPostings.Add(posting);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} posted {Spec} {Class} {Character} for {Bracket}",
            userId, spec.Name, character.ClassName, character.Name, request.Bracket);
        return ToDto(posting, character, userId, (await pictures.UpdatedAt([userId])).GetValueOrDefault(userId));
    }

    // who posted it, for an admin taking down their picture
    public async Task<long> PosterOf(long postingId) =>
        await db.LfgPostings.AsNoTracking().Where(p => p.Id == postingId).Select(p => (long?)p.UserId).FirstOrDefaultAsync()
        ?? throw new LfgException("That posting doesn't exist.");

    public async Task Close(long userId, long postingId)
    {
        var posting = await db.LfgPostings.FirstOrDefaultAsync(p => p.Id == postingId && p.UserId == userId)
            ?? throw new LfgException("That posting isn't yours.");
        posting.Status = LfgPostingStatus.Closed;
        posting.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    // account deletion
    public Task CloseAll(long userId) => db.LfgPostings
        .Where(p => p.UserId == userId && p.Status == LfgPostingStatus.Active)
        .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, LfgPostingStatus.Closed).SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow));

    public async Task<LfgPosting> OwnActive(long userId, long postingId) =>
        await db.LfgPostings.AsNoTracking().FirstOrDefaultAsync(p => p.Id == postingId && p.UserId == userId && p.Status == LfgPostingStatus.Active)
        ?? throw new LfgException("That posting isn't yours or is closed.");

    public Task<List<LfgPosting>> ByIds(IEnumerable<long> ids)
    {
        var set = ids.Distinct().ToList();
        return db.LfgPostings.AsNoTracking().Where(p => set.Contains(p.Id)).ToListAsync();
    }

    // the characters of every active posting, for the background ratings refresh
    public Task<List<long>> ActiveCharacterIds() => db.LfgPostings.AsNoTracking()
        .Where(p => p.Status == LfgPostingStatus.Active).Select(p => p.CharacterId).Distinct().ToListAsync();

    public async Task<List<LfgPostingDto>> Mine(long userId)
    {
        var list = await db.LfgPostings.AsNoTracking()
            .Where(p => p.UserId == userId && p.Status == LfgPostingStatus.Active)
            .OrderByDescending(p => p.CreatedAt).ToListAsync();
        return await Describe(list, userId);
    }

    // the public board: active postings of characters still on their owner's account, newest first
    public async Task<(List<LfgPostingDto> Items, int Total)> Board(LfgBracket? bracket, LfgRole? role, string? region,
        string? className, int? minRating, int? maxRating, int page, int pageSize, long? viewerId, LfgBoardSort sort = LfgBoardSort.Newest)
    {
        var q = db.LfgPostings.AsNoTracking().Where(p => p.Status == LfgPostingStatus.Active);
        if (bracket is { } b) q = q.Where(p => p.Bracket == b);
        if (role is { } r) q = q.Where(p => p.Role == r);
        var postings = await q.OrderByDescending(p => p.CreatedAt).Take(1000).ToListAsync();

        // region, class and the match rating live on the character, so those filters run in memory over the
        // (capped) list of active postings
        var characters = (await battleNet.ByIds(postings.Select(p => p.CharacterId))).ToDictionary(c => c.Id);
        var filtered = postings
            .Where(p => characters.TryGetValue(p.CharacterId, out var c) && c.OnAccount)
            .Select(p => (p, c: characters[p.CharacterId], rating: BattleNetService.MatchRating(characters[p.CharacterId], p.Bracket, p.Spec)))
            .Where(x => string.IsNullOrWhiteSpace(region) || x.c.Region == region)
            .Where(x => string.IsNullOrWhiteSpace(className) || x.c.ClassName == className)
            .Where(x => (minRating is null || x.rating >= minRating) && (maxRating is null || x.rating <= maxRating))
            .ToList();
        // newest first already; highest rating first keeps newest first among equal ratings
        if (sort == LfgBoardSort.Rating) filtered = filtered.OrderByDescending(x => x.rating).ToList();
        pageSize = Math.Clamp(pageSize, 1, 100);
        var shown = filtered.Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToList();
        var pictureTimes = await pictures.UpdatedAt(shown.Select(x => x.p.UserId));
        var items = shown.Select(x => ToDto(x.p, x.c, viewerId, pictureTimes.GetValueOrDefault(x.p.UserId))).ToList();
        return (items, filtered.Count);
    }

    private async Task<List<LfgPostingDto>> Describe(List<LfgPosting> list, long? viewerId)
    {
        var characters = (await battleNet.ByIds(list.Select(p => p.CharacterId))).ToDictionary(c => c.Id);
        var pictureTimes = await pictures.UpdatedAt(list.Select(p => p.UserId));
        return list.Where(p => characters.ContainsKey(p.CharacterId))
            .Select(p => ToDto(p, characters[p.CharacterId], viewerId, pictureTimes.GetValueOrDefault(p.UserId))).ToList();
    }

    public static LfgPostingDto ToDto(LfgPosting p, LfgCharacter c, long? viewerId, DateTimeOffset? pictureAt) => new()
    {
        Id = p.Id,
        Bracket = p.Bracket,
        Spec = p.Spec,
        Role = p.Role,
        Comps = LfgCatalog.ParseComps(p.Comps),
        Note = p.Note,
        Status = p.Status,
        Character = BattleNetService.ToDto(c),
        PictureUrl = ProfilePictureService.Url(p.UserId, pictureAt),
        MatchRating = BattleNetService.MatchRating(c, p.Bracket, p.Spec),
        Mine = viewerId == p.UserId,
        CreatedAt = p.CreatedAt,
    };

    public static string Label(LfgBracket b) => b == LfgBracket.TwoVsTwo ? "2v2" : "3v3";
}
