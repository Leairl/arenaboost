namespace ArenaBoost.Server.Tests.Infrastructure;

// a character as a player enters it; tests choose its class, spec and ratings (current and best ever) exactly,
// and can change them later to act out a season moving on
public class TestCharacter
{
    private static int next;

    public string Name { get; set; } = "";
    public string Realm { get; set; } = "Test Realm";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public string? BattleTag { get; set; }
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }

    // letters only, unique and readable in failures: "Disciplinebd" (character names can't hold digits)
    public static TestCharacter Of(string className, string spec, int rating2v2 = 0, int rating3v3 = 0, int best2v2 = 0, int best3v3 = 0) => new()
    {
        Name = UniqueName(spec),
        ClassName = className,
        Spec = spec,
        Rating2v2 = rating2v2,
        Rating3v3 = rating3v3,
        Best2v2 = best2v2,
        Best3v3 = best3v3,
    };

    // the spec letters (up to 7) and a counter written in letters, title case as the site stores names
    private static string UniqueName(string spec)
    {
        var n = Interlocked.Increment(ref next);
        var suffix = "";
        do { suffix = (char)('a' + n % 26) + suffix; n /= 26; } while (n > 0);
        var letters = new string(spec.Where(char.IsLetter).Take(7).ToArray()).ToLowerInvariant();
        var name = letters + suffix;
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    // the spec as compositions name it
    public string Key => $"{ClassName}:{Spec}";

    public override string ToString() => $"{Spec} {ClassName} {Name} (2v2 {Rating2v2}, 3v3 {Rating3v3})";
}
