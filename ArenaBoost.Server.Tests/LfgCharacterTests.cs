using System.Net;
using System.Net.Http.Json;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;
using static ArenaBoost.Server.Tests.Infrastructure.TestCharacter;

namespace ArenaBoost.Server.Tests;

// players add their own characters and enter their ratings: current (CR) and best ever (XP)
[Collection(LfgCollection.Name)]
public class LfgCharacterTests(LfgAppFactory app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetLfg();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Board_shows_entered_ratings_and_filters_by_rating()
    {
        var glad = Of("Rogue", "Subtlety", rating3v3: 2700, best3v3: 2950);
        var duelist = Of("Shaman", "Restoration", rating3v3: 2150, best3v3: 2300);
        var combatant = Of("Warrior", "Arms", rating3v3: 1450);
        foreach (var c in new[] { glad, duelist, combatant })
            await (await TestPlayer.Create(app, c)).Post(c, LfgBracket.ThreeVsThree);
        var viewer = await TestPlayer.Create(app, Of("Mage", "Fire"));

        var all = await viewer.Board();
        Assert.Equal(3, all.Total);
        var g = all.Items.Single(i => i.Character.Name == glad.Name);
        Assert.Equal(2950, g.Character.Best3v3);
        Assert.Equal(2700, g.MatchRating);
        Assert.Equal("https://worldofwarcraft.blizzard.com/en-us/character/us/test-realm/" + glad.Name.ToLowerInvariant(), g.Character.ArmoryUrl);

        var mid = await viewer.Board("minRating=2000&maxRating=2500");
        Assert.Equal([duelist.Name], mid.Items.Select(i => i.Character.Name));
        var healers = await viewer.Board("role=Healer");
        Assert.Equal([duelist.Name], healers.Items.Select(i => i.Character.Name));
    }

    [Fact]
    public async Task Names_realms_and_best_ratings_are_tidied()
    {
        var p = await TestPlayer.Create(app);
        // typed carelessly: odd capitals, spaces around the realm, the class in lower case
        await TestPlayer.Read<LfgMeDto>(await p.TrySave(new TestCharacter { Name = "kÆLTHAS", Realm = "  Mal'Ganis  ", ClassName = "paladin", Rating2v2 = 2100, Best2v2 = 1900 }));
        var saved = (await p.Me()).Characters.Single();
        Assert.Equal("Kælthas", saved.Name);
        Assert.Equal("Mal'Ganis", saved.RealmName);
        Assert.Equal("Paladin", saved.ClassName);
        // the best ever can't be below the current rating
        Assert.Equal(2100, saved.Best2v2);
        Assert.EndsWith("/us/malganis/kælthas", saved.ArmoryUrl);
    }

    [Theory]
    [InlineData("A", "Area 52", "Mage", 0, null, "Character names are 2 to 12 letters.")]
    [InlineData("Frosty1", "Area 52", "Mage", 0, null, "Character names are 2 to 12 letters.")]
    [InlineData("Frosty", "<script>", "Mage", 0, null, "Enter the realm name, like Area 52 or Mal'Ganis.")]
    [InlineData("Frosty", "Area 52", "Necromancer", 0, null, "Pick a class.")]
    [InlineData("Frosty", "Area 52", "Mage", 4500, null, "Ratings are between 0 and 4000.")]
    [InlineData("Frosty", "Area 52", "Mage", -1, null, "Ratings are between 0 and 4000.")]
    [InlineData("Frosty", "Area 52", "Mage", 0, "frosty", "A BattleTag looks like Name#1234.")]
    public async Task Bad_characters_are_refused(string name, string realm, string cls, int rating, string? battleTag, string error)
    {
        var p = await TestPlayer.Create(app);
        var response = await p.TrySave(new TestCharacter { Name = name, Realm = realm, ClassName = cls, Rating3v3 = rating, BattleTag = battleTag });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(error, await response.Content.ReadAsStringAsync());
        Assert.Empty((await p.Me()).Characters);
    }

    [Fact]
    public async Task A_spec_the_class_doesnt_have_is_refused()
    {
        var warrior = Of("Warrior", "Arms", rating2v2: 2000);
        var p = await TestPlayer.Create(app, warrior);
        var response = await p.TryPost(warrior, LfgBracket.TwoVsTwo, "Holy", ["Rogue:Subtlety"]);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task New_ratings_change_who_you_match()
    {
        var climber = Of("Hunter", "Marksmanship", rating2v2: 1600);
        var highHealer = Of("Priest", "Holy", rating2v2: 2300);
        var p = await TestPlayer.Create(app, climber);
        var h = await TestPlayer.Create(app, highHealer);
        await h.PostAndQueue(highHealer, LfgBracket.TwoVsTwo);

        var posting = await p.Post(climber, LfgBracket.TwoVsTwo);
        Assert.Equal(1600, posting.MatchRating);

        // a good week: the player enters 2150
        climber.Rating2v2 = 2150;
        Assert.Equal(2150, (await p.Save(climber)).Rating2v2);
        var entry = await p.Queue(posting.Id);
        Assert.Equal(2150, entry.Rating);
        Assert.Equal(LfgGroupStatus.Proposed, entry.GroupStatus);
    }

    [Fact]
    public async Task Changing_ratings_while_searching_updates_the_queue()
    {
        var c = Of("Mage", "Frost", rating2v2: 1500);
        var p = await TestPlayer.Create(app, c);
        var entry = await p.PostAndQueue(c, LfgBracket.TwoVsTwo, [Infrastructure.TestPlayer.AnyComp(c, LfgBracket.TwoVsTwo)]);
        Assert.Equal(1500, entry.Rating);
        c.Rating2v2 = 1700;
        await p.Save(c);
        Assert.Equal(1700, (await p.Entry(entry.PostingId))!.Rating);
    }

    [Fact]
    public async Task Characters_with_postings_keep_their_class_and_cant_be_removed()
    {
        var c = Of("Druid", "Restoration", rating2v2: 1900);
        var p = await TestPlayer.Create(app, c);
        var posting = await p.Post(c, LfgBracket.TwoVsTwo);
        var id = (await p.Character(c)).Id;

        c.ClassName = "Shaman";
        var changed = await p.TrySave(c);
        Assert.Equal(HttpStatusCode.BadRequest, changed.StatusCode);
        Assert.Contains("before changing its class", await changed.Content.ReadAsStringAsync());
        var removed = await p.Http.PostAsJsonAsync("/api/Lfg/RemoveCharacter", new LfgIdRequest { Id = id }, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, removed.StatusCode);

        // closed: it can go, and adding it again brings the same character back
        await TestPlayer.Read<LfgMeDto>(await p.Http.PostAsJsonAsync("/api/Lfg/ClosePosting", new LfgIdRequest { Id = posting.Id }, TestPlayer.Json));
        Assert.Empty((await TestPlayer.Read<LfgMeDto>(await p.Http.PostAsJsonAsync("/api/Lfg/RemoveCharacter", new LfgIdRequest { Id = id }, TestPlayer.Json))).Characters);
        c.ClassName = "Druid";
        Assert.Equal(id, (await p.Save(c)).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await p.Http.PostAsJsonAsync("/api/Lfg/SaveCharacter", new SaveLfgCharacterRequest
        {
            Name = c.Name, Realm = c.Realm, Region = "us", ClassName = "Druid",
        }, TestPlayer.Json)).StatusCode); // already added
    }

    [Fact]
    public async Task Only_your_own_characters_can_be_changed_or_posted()
    {
        var c = Of("Rogue", "Subtlety", rating2v2: 2000);
        var owner = await TestPlayer.Create(app, c);
        var id = (await owner.Character(c)).Id;
        var other = await TestPlayer.Create(app);

        var edit = await other.Http.PostAsJsonAsync("/api/Lfg/SaveCharacter", new SaveLfgCharacterRequest
        {
            Id = id, Name = c.Name, Realm = c.Realm, Region = "us", ClassName = "Rogue", Rating2v2 = 3000,
        }, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        var post = await other.Http.PostAsJsonAsync("/api/Lfg/CreatePosting", new CreateLfgPostingRequest
        {
            CharacterId = id, Bracket = LfgBracket.TwoVsTwo, Spec = "Subtlety", Comps = [[LfgCatalog.AnyHealer]],
        }, TestPlayer.Json);
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
        Assert.Equal(2000, (await owner.Character(c)).Rating2v2);
    }

    [Fact]
    public async Task Group_members_see_each_others_battletag()
    {
        var healer = Of("Priest", "Discipline", rating2v2: 2000);
        healer.BattleTag = "Healbot#1234";
        var dps = Of("Mage", "Frost", rating2v2: 2000);
        var a = await TestPlayer.Create(app, healer);
        var b = await TestPlayer.Create(app, dps);
        await a.PostAndQueue(healer, LfgBracket.TwoVsTwo);
        var entry = await b.PostAndQueue(dps, LfgBracket.TwoVsTwo);
        await a.Respond(entry.GroupId!.Value, accept: true);
        var formed = await b.Respond(entry.GroupId!.Value, accept: true);
        Assert.Equal("Healbot#1234", formed.Members.Single(m => m.CharacterName == healer.Name).BattleTag);
        Assert.Null(formed.Members.Single(m => m.CharacterName == dps.Name).BattleTag);
    }
}
