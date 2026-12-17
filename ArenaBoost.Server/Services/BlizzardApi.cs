using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;

namespace ArenaBoost.Server.Services;

public class BlizzardOptions
{
    // from https://develop.battle.net/access/clients; LFG verification is off while these are empty
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    // Development only: made-up Battle.net accounts and characters, so LFG can be tried without a Blizzard client
    public bool Fake { get; set; }
}

public static class BattleNetRegions
{
    public static readonly string[] All = ["us", "eu", "kr", "tw"];
    public static bool Valid(string region) => All.Contains(region);
}

public record BlizzardCharacterRef(long Id, string Name, string RealmSlug, string RealmName, string ClassName, int Level, string? Faction);
public record BlizzardAccount(string BattleNetId, string BattleTag, List<BlizzardCharacterRef> Characters);

public record BlizzardPvp(
    string ClassName,
    string? ActiveSpec,
    int Level,
    int Rating2v2,
    int Rating3v3,
    Dictionary<string, int> ShuffleRatings,
    int Best2v2,
    int Best3v3,
    int GladiatorCount,
    List<string> RankOneTitles);

public class BlizzardUnavailableException(string message) : Exception(message);

// what the site needs from Blizzard: who a Battle.net account is and which characters are on it (OAuth, the
// player's own sign-in), and a character's PvP record (public profile data, the site's own client token)
public interface IBlizzardApi
{
    bool Enabled { get; }
    // userId is only used by the development fake, to give each site account its own made-up Battle.net account
    string AuthorizeUrl(string region, string state, string redirectUri, long userId);
    Task<BlizzardAccount> ReadAccount(string region, string code, string redirectUri);
    // null when Blizzard has no public profile for the character (renamed, moved, or hidden)
    Task<BlizzardPvp?> ReadPvp(string region, string realmSlug, string name);
}

public partial class BlizzardApi(HttpClient http, Microsoft.Extensions.Options.IOptions<BlizzardOptions> options,
    IMemoryCache cache, ILogger<BlizzardApi> logger) : IBlizzardApi
{
    private readonly BlizzardOptions opt = options.Value;
    private const string OAuth = "https://oauth.battle.net";

    public bool Enabled => !string.IsNullOrWhiteSpace(opt.ClientId) && !string.IsNullOrWhiteSpace(opt.ClientSecret);

    public string AuthorizeUrl(string region, string state, string redirectUri, long userId) =>
        $"{OAuth}/authorize?response_type=code&client_id={Uri.EscapeDataString(opt.ClientId)}" +
        $"&scope={Uri.EscapeDataString("openid wow.profile")}&state={Uri.EscapeDataString(state)}" +
        $"&redirect_uri={Uri.EscapeDataString(redirectUri)}";

    public async Task<BlizzardAccount> ReadAccount(string region, string code, string redirectUri)
    {
        var token = await Token(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
        });

        using var info = await Get($"{OAuth}/userinfo", token) ?? throw new BlizzardUnavailableException("Battle.net didn't say who you are.");
        var id = info.RootElement.GetProperty("sub").ToString();
        var tag = info.RootElement.TryGetProperty("battletag", out var t) ? t.GetString() ?? "" : "";

        using var profile = await Get($"{Api(region)}/profile/user/wow?namespace=profile-{region}&locale=en_US", token);
        var characters = new List<BlizzardCharacterRef>();
        if (profile is not null && profile.RootElement.TryGetProperty("wow_accounts", out var accounts))
            foreach (var account in accounts.EnumerateArray())
            {
                if (!account.TryGetProperty("characters", out var list)) continue;
                foreach (var c in list.EnumerateArray())
                    characters.Add(new BlizzardCharacterRef(
                        c.GetProperty("id").GetInt64(),
                        c.GetProperty("name").GetString() ?? "",
                        c.GetProperty("realm").GetProperty("slug").GetString() ?? "",
                        Str(c.GetProperty("realm"), "name") ?? "",
                        Str(c.GetProperty("playable_class"), "name") ?? "",
                        c.TryGetProperty("level", out var level) ? level.GetInt32() : 0,
                        c.TryGetProperty("faction", out var faction) ? Str(faction, "name") : null));
            }
        return new BlizzardAccount(id, tag, characters);
    }

    public async Task<BlizzardPvp?> ReadPvp(string region, string realmSlug, string name)
    {
        var token = await AppToken();
        var path = $"{Api(region)}/profile/wow/character/{Uri.EscapeDataString(realmSlug)}/{Uri.EscapeDataString(name.ToLowerInvariant())}";
        var ns = $"namespace=profile-{region}&locale=en_US";

        using var summary = await Get($"{path}?{ns}", token);
        if (summary is null) return null;
        var root = summary.RootElement;
        var className = Str(root.GetProperty("character_class"), "name") ?? "";
        var activeSpec = root.TryGetProperty("active_spec", out var spec) ? Str(spec, "name") : null;
        var level = root.TryGetProperty("level", out var lv) ? lv.GetInt32() : 0;

        async Task<int> BracketRating(string bracket)
        {
            using var doc = await Get($"{path}/pvp-bracket/{bracket}?{ns}", token);
            return doc is not null && doc.RootElement.TryGetProperty("rating", out var r) ? r.GetInt32() : 0;
        }

        // Solo Shuffle brackets are per spec ("shuffle-mage-frost"); the summary lists the ones the character has
        var shuffle = new Dictionary<string, int>();
        using (var pvp = await Get($"{path}/pvp-summary?{ns}", token))
        {
            if (pvp is not null && pvp.RootElement.TryGetProperty("brackets", out var brackets))
                foreach (var b in brackets.EnumerateArray())
                {
                    var href = b.TryGetProperty("href", out var h) ? h.GetString() ?? "" : "";
                    var m = ShuffleBracket().Match(href);
                    if (!m.Success) continue;
                    var specName = SpecFromSlug(className, m.Groups[1].Value);
                    var rating = await BracketRating(m.Groups[0].Value);
                    if (specName is not null && rating > 0) shuffle[specName] = rating;
                }
        }

        // the highest rating ever reached comes from the rating achievements, and Gladiators from theirs
        int best2 = 0, best3 = 0, glads = 0;
        using (var achievements = await Get($"{path}/achievements?{ns}", token))
        {
            if (achievements is not null && achievements.RootElement.TryGetProperty("achievements", out var list))
                foreach (var a in list.EnumerateArray())
                {
                    if (a.TryGetProperty("completed_timestamp", out _) is false) continue;
                    var achievementName = a.TryGetProperty("achievement", out var ach) ? Str(ach, "name") ?? "" : "";
                    var two = TwoVsTwoAchievement().Match(achievementName);
                    if (two.Success) best2 = Math.Max(best2, int.Parse(two.Groups[1].Value));
                    var three = ThreeVsThreeAchievement().Match(achievementName);
                    if (three.Success) best3 = Math.Max(best3, int.Parse(three.Groups[1].Value));
                    if (achievementName.StartsWith("Gladiator: ", StringComparison.Ordinal)) glads++;
                }
        }

        // Rank 1 titles carry the season's name ("Forged Gladiator", "Astral Legend"); the plain ones don't
        var rankOne = new List<string>();
        using (var titles = await Get($"{path}/titles?{ns}", token))
        {
            if (titles is not null && titles.RootElement.TryGetProperty("titles", out var list))
                foreach (var title in list.EnumerateArray())
                {
                    var titleName = Str(title, "name") ?? "";
                    if (RankOneTitle().IsMatch(titleName)) rankOne.Add(titleName);
                }
        }

        return new BlizzardPvp(className, activeSpec, level, await BracketRating("2v2"), await BracketRating("3v3"),
            shuffle, best2, best3, glads, rankOne);
    }

    private static string Api(string region) => $"https://{region}.api.blizzard.com";

    private static string? Str(JsonElement e, string property) =>
        e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    // "beastmastery" back to "Beast Mastery", using the spec list for the class
    private static string? SpecFromSlug(string className, string slug) =>
        Data.LfgCatalog.Class(className)?.Specs
            .FirstOrDefault(s => s.Name.Replace(" ", "").Equals(slug, StringComparison.OrdinalIgnoreCase))?.Name;

    private Task<string> AppToken() =>
        cache.GetOrCreateAsync("blizzard-app-token", async entry =>
        {
            var (token, expires) = await TokenWithExpiry(new Dictionary<string, string> { ["grant_type"] = "client_credentials" });
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Max(60, expires - 120));
            return token;
        })!;

    private async Task<string> Token(Dictionary<string, string> form) => (await TokenWithExpiry(form)).Token;

    private async Task<(string Token, int ExpiresIn)> TokenWithExpiry(Dictionary<string, string> form)
    {
        if (!Enabled) throw new BlizzardUnavailableException("Battle.net verification isn't set up on this site yet.");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{OAuth}/token") { Content = new FormUrlEncodedContent(form) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{opt.ClientId}:{opt.ClientSecret}")));
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Battle.net token request failed: {Status}", (int)response.StatusCode);
            throw new BlizzardUnavailableException("Battle.net didn't accept the sign-in. Please try again.");
        }
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (doc.RootElement.GetProperty("access_token").GetString()!,
            doc.RootElement.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600);
    }

    // a JSON document, or null when Blizzard has nothing there (404)
    private async Task<JsonDocument?> Get(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Blizzard API {Url} answered {Status}", new Uri(url).AbsolutePath, (int)response.StatusCode);
            throw new BlizzardUnavailableException("Blizzard's API isn't answering right now. Please try again in a minute.");
        }
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    [GeneratedRegex(@"shuffle-[a-z]+-([a-z]+)")]
    private static partial Regex ShuffleBracket();
    [GeneratedRegex(@"^Just the Two of Us: (\d{4})$")]
    private static partial Regex TwoVsTwoAchievement();
    [GeneratedRegex(@"^Three's Company: (\d{4})$")]
    private static partial Regex ThreeVsThreeAchievement();
    [GeneratedRegex(@"^[A-Z][a-z]+ (Gladiator|Legend)$")]
    private static partial Regex RankOneTitle();
}

// Development only (Blizzard:Fake): a made-up Battle.net account per site account, so LFG can be tried end to end
// without a Blizzard client. Program.cs refuses it outside Development.
public class FakeBlizzardApi : IBlizzardApi
{
    public bool Enabled => true;

    // skips Battle.net: straight back to the callback with a code that names the fake account
    public string AuthorizeUrl(string region, string state, string redirectUri, long userId) =>
        $"{redirectUri}?code=fake-{userId}&state={Uri.EscapeDataString(state)}";

    public Task<BlizzardAccount> ReadAccount(string region, string code, string redirectUri) =>
        Task.FromResult(Account(long.Parse(code["fake-".Length..])));

    private static BlizzardAccount Account(long userId) => new($"fake-{userId}", $"Player{userId}#1{userId % 1000:000}",
    [
        new(userId * 10 + 1, $"Frost{userId}", "area-52", "Area 52", "Mage", 80, "Horde"),
        new(userId * 10 + 2, $"Disc{userId}", "illidan", "Illidan", "Priest", 80, "Horde"),
        new(userId * 10 + 3, $"Rogue{userId}", "tichondrius", "Tichondrius", "Rogue", 80, "Alliance"),
    ]);

    // ratings that depend on the character, so test players differ
    public Task<BlizzardPvp?> ReadPvp(string region, string realmSlug, string name)
    {
        var seed = name.Sum(c => c) % 600;
        var className = name.StartsWith("Frost") ? "Mage" : name.StartsWith("Disc") ? "Priest" : "Rogue";
        var spec = className switch { "Mage" => "Frost", "Priest" => "Discipline", _ => "Subtlety" };
        return Task.FromResult<BlizzardPvp?>(new BlizzardPvp(className, spec, 80, 1800 + seed, 1900 + seed,
            new Dictionary<string, int> { [spec] = 2000 + seed }, 2200, 2400, seed > 300 ? 1 : 0, []));
    }
}
