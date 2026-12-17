using System.Net;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Tests.Infrastructure;
using static ArenaBoost.Server.Tests.Infrastructure.TestCharacter;

namespace ArenaBoost.Server.Tests;

// postings show what Blizzard says about a character, not what the player types
[Collection(LfgCollection.Name)]
public class LfgVerificationTests(LfgAppFactory app) : IAsyncLifetime
{
    public Task InitializeAsync() => app.ResetLfg();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Board_shows_verified_experience_and_filters_by_rating()
    {
        var glad = Of("Rogue", "Subtlety", rating3v3: 2700, best3v3: 2950, gladiator: 4, rankOne: "Forged Gladiator");
        var duelist = Of("Shaman", "Restoration", rating3v3: 2150, best3v3: 2300);
        var combatant = Of("Warrior", "Arms", rating3v3: 1450);
        foreach (var c in new[] { glad, duelist, combatant })
            await (await TestPlayer.Create(app, c)).Post(c, LfgBracket.ThreeVsThree);
        var viewer = await TestPlayer.Create(app, Of("Mage", "Fire"));

        var all = await viewer.Board();
        Assert.Equal(3, all.Total);
        var g = all.Items.Single(i => i.Character.Name == glad.Name);
        Assert.Equal(4, g.Character.GladiatorCount);
        Assert.Equal(["Forged Gladiator"], g.Character.RankOneTitles);
        Assert.Equal(2950, g.Character.Best3v3);
        Assert.Equal(2700, g.MatchRating);

        var mid = await viewer.Board("minRating=2000&maxRating=2500");
        Assert.Equal([duelist.Name], mid.Items.Select(i => i.Character.Name));
        var healers = await viewer.Board("role=Healer");
        Assert.Equal([duelist.Name], healers.Items.Select(i => i.Character.Name));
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
    public async Task New_ratings_from_blizzard_change_who_you_match()
    {
        var climber = Of("Hunter", "Marksmanship", rating2v2: 1600);
        var highHealer = Of("Priest", "Holy", rating2v2: 2300);
        var p = await TestPlayer.Create(app, climber);
        var h = await TestPlayer.Create(app, highHealer);
        await h.PostAndQueue(highHealer, LfgBracket.TwoVsTwo);

        var posting = await p.Post(climber, LfgBracket.TwoVsTwo);
        Assert.Equal(1600, posting.MatchRating);

        // a good week: Blizzard now reports 2150
        climber.Rating2v2 = 2150;
        Assert.Equal(2150, (await p.Refresh(climber)).Rating2v2);
        var entry = await p.Queue(posting.Id);
        Assert.Equal(2150, entry.Rating);
        Assert.Equal(LfgGroupStatus.Proposed, entry.GroupStatus);
    }
}
