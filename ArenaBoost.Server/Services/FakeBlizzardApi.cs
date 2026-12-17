namespace ArenaBoost.Server.Services;

// one made-up character: what Blizzard would report about it. The ratings are the "experience" LFG matches on.
public record FakePersona(
    string Key,
    string ClassName,
    string Spec,
    string RealmSlug,
    string RealmName,
    string Faction,
    // how this character's experience reads, for the dev panel
    string Experience,
    int Rating2v2,
    int Rating3v3,
    int Shuffle,
    int Best2v2,
    int Best3v3,
    int GladiatorCount = 0,
    string[]? RankOneTitles = null);

// Development only (Blizzard:Fake): a made-up Battle.net account per site account, so LFG can be tried end to end
// without a Blizzard client. Program.cs refuses it outside Development.
//
// Every account gets the same eight characters, spread from a fresh character to a three-time Gladiator, across
// healers, melee and casters, so one buyer can try how experience changes who they're matched with. Two of them
// are unrated this season, so the queue falls back to Solo Shuffle and to the best rating ever reached.
// Test players (see LfgDevService) live on the "Proving Grounds" realm with the rating in their name.
public class FakeBlizzardApi : IBlizzardApi
{
    public const string BotRealmSlug = "proving-grounds";
    public const string BotRealmName = "Proving Grounds";

    public static readonly IReadOnlyList<FakePersona> Personas =
    [
        new("Frost", "Mage", "Frost", "area-52", "Area 52", "Horde", "Three-time Gladiator, Rank 1", 2480, 2560, 2600, 2750, 2890, 3, ["Forged Gladiator"]),
        new("Disc", "Priest", "Discipline", "illidan", "Illidan", "Horde", "Duelist", 2150, 2230, 2300, 2400, 2450),
        new("Rogue", "Rogue", "Subtlety", "tichondrius", "Tichondrius", "Alliance", "Rival", 1900, 1980, 2050, 2150, 2200),
        new("Resto", "Shaman", "Restoration", "stormrage", "Stormrage", "Alliance", "Challenger", 1650, 1720, 1800, 1900, 1950),
        new("Arms", "Warrior", "Arms", "mal-ganis", "Mal'Ganis", "Horde", "Combatant", 1350, 1420, 1500, 1600, 1650),
        new("Aff", "Warlock", "Affliction", "sargeras", "Sargeras", "Horde", "Unrated this season, Solo Shuffle only", 0, 0, 2100, 2200, 2250),
        new("Mist", "Monk", "Mistweaver", "zuljin", "Zul'jin", "Horde", "Returning: best rating ever only", 0, 0, 0, 2450, 2500, 1),
        new("Ret", "Paladin", "Retribution", "thrall", "Thrall", "Alliance", "Fresh character, no rating", 0, 0, 0, 0, 0),
    ];

    // the test players' specs: none of them is one of the made-up characters above, so a test player's partner
    // list can leave out the other test players without leaving out you
    public static readonly IReadOnlyList<FakePersona> BotPersonas =
    [
        new("Grove", "Druid", "Restoration", BotRealmSlug, BotRealmName, "Alliance", "Test player", 0, 0, 0, 0, 0),
        new("Fury", "Warrior", "Fury", BotRealmSlug, BotRealmName, "Horde", "Test player", 0, 0, 0, 0, 0),
        new("Holy", "Paladin", "Holy", BotRealmSlug, BotRealmName, "Alliance", "Test player", 0, 0, 0, 0, 0),
        new("Havoc", "Demon Hunter", "Havoc", BotRealmSlug, BotRealmName, "Horde", "Test player", 0, 0, 0, 0, 0),
        new("Marks", "Hunter", "Marksmanship", BotRealmSlug, BotRealmName, "Horde", "Test player", 0, 0, 0, 0, 0),
        new("Wind", "Monk", "Windwalker", BotRealmSlug, BotRealmName, "Alliance", "Test player", 0, 0, 0, 0, 0),
    ];

    public bool Enabled => true;

    // skips Battle.net: straight back to the callback with a code that names the fake account
    public string AuthorizeUrl(string region, string state, string redirectUri, long userId) =>
        $"{redirectUri}?code=fake-{userId}&state={Uri.EscapeDataString(state)}";

    public Task<BlizzardAccount> ReadAccount(string region, string code, string redirectUri) =>
        Task.FromResult(Account(long.Parse(code["fake-".Length..])));

    public static BlizzardAccount Account(long userId) => new($"fake-{userId}", $"Player{userId}#1{userId % 1000:000}",
        Personas.Select((p, i) => new BlizzardCharacterRef(userId * 10 + i + 1, $"{p.Key}{userId}", p.RealmSlug, p.RealmName,
            p.ClassName, 80, p.Faction)).ToList());

    // a test player: one character of the persona's class and spec, rated at exactly this rating
    public static BlizzardAccount BotAccount(long userId, FakePersona persona, int rating) =>
        new($"fake-bot-{userId}", $"TestPlayer{userId}#9{userId % 1000:000}",
            [new(userId * 10 + 1, $"{persona.Key}{rating}", BotRealmSlug, BotRealmName, persona.ClassName, 80, persona.Faction)]);

    public static FakePersona? PersonaFor(string characterName)
    {
        var key = new string(characterName.TakeWhile(char.IsLetter).ToArray());
        return Personas.Concat(BotPersonas).FirstOrDefault(p => p.Key == key);
    }

    public Task<BlizzardPvp?> ReadPvp(string region, string realmSlug, string name)
    {
        var p = PersonaFor(name);
        if (p is null) return Task.FromResult<BlizzardPvp?>(null);
        if (realmSlug == BotRealmSlug && int.TryParse(name[p.Key.Length..], out var rating))
            return Task.FromResult<BlizzardPvp?>(new BlizzardPvp(p.ClassName, p.Spec, 80, rating, rating,
                new Dictionary<string, int> { [p.Spec] = rating }, rating + 100, rating + 100, rating >= 2400 ? 1 : 0, []));
        return Task.FromResult<BlizzardPvp?>(new BlizzardPvp(p.ClassName, p.Spec, 80, p.Rating2v2, p.Rating3v3,
            p.Shuffle > 0 ? new Dictionary<string, int> { [p.Spec] = p.Shuffle } : [],
            p.Best2v2, p.Best3v3, p.GladiatorCount, (p.RankOneTitles ?? []).ToList()));
    }
}
