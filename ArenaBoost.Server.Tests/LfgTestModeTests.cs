using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Services;
using ArenaBoost.Server.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ArenaBoost.Server.Tests;

// the development test mode (Blizzard__Fake=true) as a buyer uses it from the LFG page: link the fake Battle.net,
// add test players, then post and queue each made-up character and see which test player it's grouped with
[Collection(FakeModeCollection.Name)]
public class LfgTestModeTests(FakeModeAppFactory app) : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await app.ResetLfg();
        await Seed(await TestPlayer.CreateWithFakeBattleNet(app));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<LfgDevStatusDto> Seed(TestPlayer p) =>
        await TestPlayer.Read<LfgDevStatusDto>(await p.Http.PostAsync("/api/LfgDev/SeedPlayers", null));

    private static async Task<LfgDevStatusDto> Status(TestPlayer p) =>
        await TestPlayer.Read<LfgDevStatusDto>(await p.Http.GetAsync("/api/LfgDev/Status"));

    private static List<string> AnyComp(LfgBracket bracket, LfgRole role)
    {
        var (healers, dps) = LfgCatalog.SlotsFor(bracket, role);
        return [.. Enumerable.Repeat(LfgCatalog.AnyHealer, healers), .. Enumerable.Repeat(LfgCatalog.AnyDps, dps)];
    }

    public static TheoryData<string, LfgBracket> Characters()
    {
        var data = new TheoryData<string, LfgBracket>();
        foreach (var p in FakeBlizzardApi.Personas)
        {
            data.Add(p.Key, LfgBracket.TwoVsTwo);
            data.Add(p.Key, LfgBracket.ThreeVsThree);
        }
        return data;
    }

    [Fact]
    public async Task Test_players_wait_for_real_players_and_never_group_with_each_other()
    {
        var buyer = await TestPlayer.CreateWithFakeBattleNet(app);
        var status = await Seed(buyer);
        Assert.True(status.Enabled);
        Assert.Equal(LfgDevService.Bands.Length * 8, status.Players.Count);
        Assert.Equal(LfgDevService.Bands, status.Bands);
        await app.RunMaintenance();
        Assert.All((await Status(buyer)).Players, p => Assert.Equal("Searching", p.State));
    }

    [Fact]
    public async Task A_3v3_dps_can_ask_for_the_druid_and_warrior()
    {
        var buyer = await TestPlayer.CreateWithFakeBattleNet(app);
        await Seed(buyer);
        var rogue = (await buyer.Me()).Characters.Single(c => c.ClassName == "Rogue");
        var posting = await TestPlayer.Read<LfgPostingDto>(await buyer.Http.PostAsJsonAsync("/api/Lfg/CreatePosting", new CreateLfgPostingRequest
        {
            CharacterId = rogue.Id, Bracket = LfgBracket.ThreeVsThree, Spec = "Subtlety",
            Comps = [["Druid:Restoration", "Warrior:Fury"]],
        }, TestPlayer.Json));
        var entry = await buyer.Queue(posting.Id, ratingRange: null);

        Assert.Equal(LfgGroupStatus.Proposed, entry.GroupStatus);
        var partners = (await buyer.Group(entry.GroupId!.Value)).Members.Where(m => !m.IsMe).ToList();
        Assert.Equal(["Fury Warrior", "Restoration Druid"], partners.Select(m => $"{m.Spec} {m.ClassName}").Order());
        // the lowest band within the default ±100 of the rogue's match rating: band + 5 and band + 15
        var band = LfgDevService.Bands.First(b => Math.Max(b + 15, posting.MatchRating) - Math.Min(b + 5, posting.MatchRating) <= 100);
        Assert.Equal([band + 5, band + 15], partners.Select(m => m.Rating).Order());
    }

    [Theory]
    [MemberData(nameof(Characters))]
    public async Task Each_character_is_grouped_by_its_experience(string personaKey, LfgBracket bracket)
    {
        var buyer = await TestPlayer.CreateWithFakeBattleNet(app);
        var persona = FakeBlizzardApi.Personas.Single(p => p.Key == personaKey);
        var me = await buyer.Me();
        var character = me.Characters.Single(c => c.Name.StartsWith(personaKey) && c.Name[personaKey.Length..].All(char.IsDigit));
        var rating = BattleNetService.MatchRating(new LfgCharacter
        {
            Rating2v2 = persona.Rating2v2, Rating3v3 = persona.Rating3v3, Best2v2 = persona.Best2v2, Best3v3 = persona.Best3v3,
            ShuffleRatings = persona.Shuffle > 0 ? $"{persona.Spec}={persona.Shuffle}" : "",
        }, bracket, persona.Spec);

        var role = LfgCatalog.Spec(persona.ClassName, persona.Spec)!.Role;
        var posting = await TestPlayer.Read<LfgPostingDto>(await buyer.Http.PostAsJsonAsync("/api/Lfg/CreatePosting", new CreateLfgPostingRequest
        {
            CharacterId = character.Id, Bracket = bracket, Spec = persona.Spec,
            // a 3v3 DPS could also get the Druid + Warrior; this test follows the Paladin + Windwalker
            Comps = bracket == LfgBracket.ThreeVsThree && role != LfgRole.Healer ? [["Paladin:Holy", "Monk:Windwalker"]] : [AnyComp(bracket, role)],
        }, TestPlayer.Json));
        Assert.Equal(rating, posting.MatchRating);
        var entry = await buyer.Queue(posting.Id, ratingRange: null);

        // the test players this role is grouped with in a band (see LfgDevService): in 2v2 a healer gets the Fury
        // Warrior (band + 10), a DPS the Druid (band); in 3v3 a healer gets Havoc + Marksmanship (band + 10, + 20),
        // a DPS the Holy Paladin + Windwalker (band, + 30). The lowest band where everyone is within the default ±100 wins,
        // since bands are queued lowest first and the longest waiting are matched first.
        int[] Partners(int band) => (bracket, role == LfgRole.Healer) switch
        {
            (LfgBracket.TwoVsTwo, true) => [band + 10],
            (LfgBracket.TwoVsTwo, false) => [band],
            (_, true) => [band + 10, band + 20],
            _ => [band, band + 30],
        };
        var expected = LfgDevService.Bands.Select(Partners)
            .FirstOrDefault(ps => ps.Append(rating).Max() - ps.Append(rating).Min() <= 100);

        if (expected is null)
        {
            Assert.Equal(LfgQueueStatus.Queued, entry.Status);
            return;
        }
        Assert.Equal(LfgGroupStatus.Proposed, entry.GroupStatus);
        var group = await buyer.Group(entry.GroupId!.Value);
        var partners = group.Members.Where(m => !m.IsMe).ToList();
        Assert.All(partners, m => Assert.Equal(FakeBlizzardApi.BotRealmName, m.RealmName));
        Assert.Equal(expected, partners.Select(m => m.Rating).Order());

        // the test players accept on their own; the buyer's yes forms the group
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LfgDevService>().AcceptForBots();
        var formed = await buyer.Respond(group.Id, accept: true);
        Assert.Equal(LfgGroupStatus.Formed, formed.Status);
    }

    [Fact]
    public async Task Resetting_puts_test_players_back_in_the_queue()
    {
        var buyer = await TestPlayer.CreateWithFakeBattleNet(app);
        var frost = (await buyer.Me()).Characters.First(c => c.Name.StartsWith("Frost"));
        var posting = await TestPlayer.Read<LfgPostingDto>(await buyer.Http.PostAsJsonAsync("/api/Lfg/CreatePosting",
            new CreateLfgPostingRequest { CharacterId = frost.Id, Bracket = LfgBracket.TwoVsTwo, Spec = "Frost", Comps = [["Druid:Restoration"]] }, TestPlayer.Json));
        Assert.NotNull((await buyer.Queue(posting.Id)).GroupId);
        Assert.Contains((await Status(buyer)).Players, p => p.State != "Searching");

        var oldGroup = (await buyer.Me()).Queue.Single().GroupId;
        var reset = await Seed(buyer);
        // the old group is closed; the buyer is still queued and is offered a fresh test player straight away
        var entry = (await buyer.Me()).Queue.Single();
        Assert.Equal(LfgGroupStatus.Proposed, entry.GroupStatus);
        Assert.NotEqual(oldGroup, entry.GroupId);
        Assert.Equal(reset.Players.Count - 1, reset.Players.Count(p => p.State == "Searching"));
    }

    [Fact]
    public async Task Removing_test_players_clears_them_from_the_board()
    {
        var buyer = await TestPlayer.CreateWithFakeBattleNet(app);
        Assert.Contains((await buyer.Board()).Items, i => i.Character.RealmName == FakeBlizzardApi.BotRealmName);
        var cleared = await TestPlayer.Read<LfgDevStatusDto>(await buyer.Http.PostAsync("/api/LfgDev/ClearPlayers", null));
        Assert.Empty(cleared.Players);
        Assert.DoesNotContain((await buyer.Board()).Items, i => i.Character.RealmName == FakeBlizzardApi.BotRealmName);
    }
}

// outside test mode the tools stay off
[Collection(LfgCollection.Name)]
public class LfgTestModeOffTests(LfgAppFactory app)
{
    [Fact]
    public async Task Test_tools_are_off_without_the_fake()
    {
        var player = await TestPlayer.Create(app, TestCharacter.Of("Mage", "Arcane", rating2v2: 2000));
        var status = await TestPlayer.Read<LfgDevStatusDto>(await player.Http.GetAsync("/api/LfgDev/Status"));
        Assert.False(status.Enabled);
        Assert.Equal(HttpStatusCode.BadRequest, (await player.Http.PostAsync("/api/LfgDev/SeedPlayers", null)).StatusCode);
    }
}
