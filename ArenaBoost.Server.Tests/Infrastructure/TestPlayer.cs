using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArenaBoost.Server.Tests.Infrastructure;

// one signed-in buyer using the LFG pages, through the same API the site calls
public class TestPlayer
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static int next;

    private readonly HttpClient http;
    public string Name { get; }
    public long UserId { get; private set; }
    public List<TestCharacter> Characters { get; private set; } = [];

    private TestPlayer(HttpClient http, string name)
    {
        this.http = http;
        Name = name;
    }

    // a new buyer account, signed in, with these characters on its Battle.net account in this region
    public static async Task<TestPlayer> Create(LfgAppFactory app, string region, params TestCharacter[] characters)
    {
        var n = Interlocked.Increment(ref next);
        var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        var player = new TestPlayer(http, $"Player {n}");
        var register = await http.PostAsJsonAsync("/api/Account/Register", new
        {
            Email = $"lfg-player-{n}-{Guid.NewGuid():N}@example.test",
            Password = "correct horse battery",
            DisplayName = player.Name,
            DiscordId = $"player{n}",
        }, Json);
        await Ok(register);
        await player.Link(app, region, characters);
        return player;
    }

    public static Task<TestPlayer> Create(LfgAppFactory app, params TestCharacter[] characters) => Create(app, "us", characters);

    // the Battle.net sign-in, as the browser does it: ConnectBattleNet → (Battle.net) → BattleNetCallback → /lfg
    public async Task Link(LfgAppFactory app, string region, params TestCharacter[] characters)
    {
        app.Blizzard.Next(characters);
        var start = await http.GetAsync($"/api/Lfg/ConnectBattleNet?region={region}");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var callback = start.Headers.Location!;
        UserId = long.Parse(System.Web.HttpUtility.ParseQueryString(callback.Query)["code"]!["script-".Length..]);
        var done = await http.GetAsync(callback.PathAndQuery);
        Assert.Equal(HttpStatusCode.Redirect, done.StatusCode);
        Assert.Equal($"/lfg?linked={characters.Length}", done.Headers.Location!.OriginalString);
        Characters = characters.ToList();
    }

    // with the development fake: link Battle.net and get its eight made-up characters
    public static async Task<TestPlayer> CreateWithFakeBattleNet(LfgAppFactory app)
    {
        var n = Interlocked.Increment(ref next);
        var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        var player = new TestPlayer(http, $"Player {n}");
        await Ok(await http.PostAsJsonAsync("/api/Account/Register", new
        {
            Email = $"lfg-player-{n}-{Guid.NewGuid():N}@example.test",
            Password = "correct horse battery",
            DisplayName = player.Name,
        }, Json));
        var start = await http.GetAsync("/api/Lfg/ConnectBattleNet?region=us");
        var done = await http.GetAsync(start.Headers.Location!.PathAndQuery);
        Assert.Equal($"/lfg?linked={FakeBlizzardApi.Personas.Count}", done.Headers.Location!.OriginalString);
        player.UserId = long.Parse(System.Web.HttpUtility.ParseQueryString(start.Headers.Location.Query)["code"]!["fake-".Length..]);
        return player;
    }

    public HttpClient Http => http;

    public async Task<LfgMeDto> Me() => await Read<LfgMeDto>(await http.GetAsync("/api/Lfg/Me"));

    public async Task<LfgCharacterDto> Character(TestCharacter c) =>
        (await Me()).Characters.Single(x => x.Name == c.Name);

    public Task<HttpResponseMessage> TryPost(TestCharacter c, LfgBracket bracket, string spec, params string[][] comps) =>
        PostingRequest(c, bracket, spec, comps);

    // the open composition for this character's role: any healer / any DPS in every slot
    public static string[] AnyComp(TestCharacter c, LfgBracket bracket)
    {
        var (healers, dps) = LfgCatalog.SlotsFor(bracket, LfgCatalog.Spec(c.ClassName, c.Spec)!.Role);
        return [.. Enumerable.Repeat(LfgCatalog.AnyHealer, healers), .. Enumerable.Repeat(LfgCatalog.AnyDps, dps)];
    }

    // posts the character for this bracket in these compositions ("Class:Spec", any-healer, any-dps); none given:
    // the open composition
    public async Task<LfgPostingDto> Post(TestCharacter c, LfgBracket bracket, params string[][] comps)
    {
        if (comps.Length == 0) comps = [AnyComp(c, bracket)];
        return await Read<LfgPostingDto>(await PostingRequest(c, bracket, c.Spec, comps));
    }

    private async Task<HttpResponseMessage> PostingRequest(TestCharacter c, LfgBracket bracket, string spec, string[][] comps)
    {
        var id = (await Character(c)).Id;
        return await http.PostAsJsonAsync("/api/Lfg/CreatePosting",
            new CreateLfgPostingRequest { CharacterId = id, Bracket = bracket, Spec = spec, Comps = comps.Select(x => x.ToList()).ToList() }, Json);
    }

    // posts and queues in one go; returns this player's queue entry for that posting
    public async Task<LfgQueueEntryDto> PostAndQueue(TestCharacter c, LfgBracket bracket, params string[][] comps)
    {
        var posting = await Post(c, bracket, comps);
        return await Queue(posting.Id);
    }

    // the scenarios queue at ±300 unless they say otherwise; null leaves the range to the site's default
    public const int ScenarioRange = 300;

    public Task<LfgQueueEntryDto> Queue(long postingId) => Queue(postingId, ScenarioRange);

    public async Task<LfgQueueEntryDto> Queue(long postingId, int? ratingRange)
    {
        var me = await Read<LfgMeDto>(await http.PostAsJsonAsync("/api/Lfg/Queue", new LfgQueueRequest { Id = postingId, RatingRange = ratingRange }, Json));
        return me.Queue.Single(e => e.PostingId == postingId);
    }

    public async Task<HttpResponseMessage> TrySetRange(long entryId, int ratingRange) =>
        await http.PostAsJsonAsync("/api/Lfg/SetQueueRange", new LfgQueueRangeRequest { Id = entryId, RatingRange = ratingRange }, Json);

    public async Task<LfgQueueEntryDto?> Entry(long postingId) => (await Me()).Queue.SingleOrDefault(e => e.PostingId == postingId);

    public async Task<LfgGroupDto> Group(long groupId) => await Read<LfgGroupDto>(await http.GetAsync($"/api/Lfg/Group?id={groupId}"));

    public async Task<LfgGroupDto> Respond(long groupId, bool accept) =>
        await Read<LfgGroupDto>(await http.PostAsJsonAsync("/api/Lfg/RespondToGroup", new LfgRespondRequest { GroupId = groupId, Accept = accept }, Json));

    public async Task<LfgCharacterDto> Refresh(TestCharacter c)
    {
        var id = (await Character(c)).Id;
        return await Read<LfgCharacterDto>(await http.PostAsJsonAsync("/api/Lfg/RefreshCharacter", new LfgIdRequest { Id = id }, Json));
    }

    public async Task<LfgBoardDto> Board(string query = "") => await Read<LfgBoardDto>(await http.GetAsync($"/api/Lfg/Board?pageSize=100&{query}"));

    public static async Task<T> Read<T>(HttpResponseMessage response)
    {
        await Ok(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static async Task Ok(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            Assert.Fail($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    public override string ToString() => Name;
}
