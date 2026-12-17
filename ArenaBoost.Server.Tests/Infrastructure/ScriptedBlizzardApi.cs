using System.Collections.Concurrent;
using ArenaBoost.Server.Services;

namespace ArenaBoost.Server.Tests.Infrastructure;

// a character as Blizzard would report it; tests choose its class, spec and experience (ratings, titles) exactly,
// and can change them later to act out a season moving on
public class TestCharacter
{
    private static int next;

    public long BlizzardId { get; } = 9_000_000 + Interlocked.Increment(ref next);
    public string Name { get; set; } = "";
    public string RealmSlug { get; set; } = "test-realm";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    public int Shuffle { get; set; }
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    public int GladiatorCount { get; set; }
    public List<string> RankOneTitles { get; set; } = [];

    // letters only after the spec, so names stay unique and readable in failures: "Discipline17"
    public static TestCharacter Of(string className, string spec, int rating2v2 = 0, int rating3v3 = 0, int shuffle = 0,
        int best2v2 = 0, int best3v3 = 0, int gladiator = 0, params string[] rankOne) => new()
    {
        Name = $"{spec.Replace(" ", "")}{Interlocked.Increment(ref next)}",
        ClassName = className,
        Spec = spec,
        Rating2v2 = rating2v2,
        Rating3v3 = rating3v3,
        Shuffle = shuffle,
        Best2v2 = best2v2,
        Best3v3 = best3v3,
        GladiatorCount = gladiator,
        RankOneTitles = rankOne.ToList(),
    };

    // the spec as partner lists name it
    public string Key => $"{ClassName}:{Spec}";

    public override string ToString() => $"{Spec} {ClassName} {Name} (2v2 {Rating2v2}, 3v3 {Rating3v3}, shuffle {Shuffle})";
}

// stands in for Battle.net in tests: the next account that starts a link gets the roster set with Next
public class ScriptedBlizzardApi : IBlizzardApi
{
    // the current level cap (Midnight)
    public const int MaxLevel = 90;

    private readonly ConcurrentDictionary<long, List<TestCharacter>> accounts = new();
    private readonly ConcurrentDictionary<string, TestCharacter> byName = new();
    private List<TestCharacter>? pending;

    public bool Enabled => true;

    public void Next(IEnumerable<TestCharacter> roster) => pending = roster.ToList();

    public string AuthorizeUrl(string region, string state, string redirectUri, long userId)
    {
        var roster = pending ?? throw new InvalidOperationException("Call Next(...) with the characters before linking.");
        pending = null;
        accounts[userId] = roster;
        foreach (var c in roster) byName[c.Name] = c;
        return $"{redirectUri}?code=script-{userId}&state={Uri.EscapeDataString(state)}";
    }

    public Task<BlizzardAccount> ReadAccount(string region, string code, string redirectUri)
    {
        var userId = long.Parse(code["script-".Length..]);
        var roster = accounts[userId];
        return Task.FromResult(new BlizzardAccount($"script-{userId}", $"Tester{userId}#1234",
            roster.Select(c => new BlizzardCharacterRef(c.BlizzardId, c.Name, c.RealmSlug, "Test Realm", c.ClassName, MaxLevel, "Horde")).ToList()));
    }

    public Task<BlizzardPvp?> ReadPvp(string region, string realmSlug, string name)
    {
        if (!byName.TryGetValue(name, out var c)) return Task.FromResult<BlizzardPvp?>(null);
        return Task.FromResult<BlizzardPvp?>(new BlizzardPvp(c.ClassName, c.Spec, MaxLevel, c.Rating2v2, c.Rating3v3,
            c.Shuffle > 0 ? new Dictionary<string, int> { [c.Spec] = c.Shuffle } : [],
            c.Best2v2, c.Best3v3, c.GladiatorCount, c.RankOneTitles.ToList()));
    }
}
