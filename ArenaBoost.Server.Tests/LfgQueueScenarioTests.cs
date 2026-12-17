using System.Net;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using ArenaBoost.Server.Tests.Infrastructure;
using static ArenaBoost.Server.Tests.Infrastructure.TestCharacter;

namespace ArenaBoost.Server.Tests;

// the LFG tool end to end, as buyers use it: link Battle.net, post a character, queue, accept. Each test uses
// characters of different experience to check who is grouped with whom.
[Collection(LfgCollection.Name)]
public class LfgQueueScenarioTests(LfgAppFactory app) : IAsyncLifetime
{
    private const LfgBracket Two = LfgBracket.TwoVsTwo;
    private const LfgBracket Three = LfgBracket.ThreeVsThree;

    public Task InitializeAsync() => app.ResetLfg();
    public Task DisposeAsync() => Task.CompletedTask;

    // a healer and a DPS of these 2v2 ratings
    public static TheoryData<string, int, int> CloseEnough2v2 => new()
    {
        { "newcomers", 1350, 1500 },
        { "challenger with a rival", 1700, 1950 },
        { "duelist pair", 2150, 2230 },
        { "gladiator and a strong duelist", 2480, 2300 },
        { "right at the gap", 2000, 2300 },
    };

    [Fact]
    public async Task The_default_range_is_100_and_both_players_can_widen_it()
    {
        var healerChar = Of("Priest", "Discipline", rating2v2: 2000);
        var dpsChar = Of("Rogue", "Subtlety", rating2v2: 2150);
        var healer = await TestPlayer.Create(app, healerChar);
        var dps = await TestPlayer.Create(app, dpsChar);

        var h = await healer.Queue((await healer.Post(healerChar, Two)).Id, ratingRange: null);
        var d = await dps.Queue((await dps.Post(dpsChar, Two)).Id, ratingRange: null);
        Assert.Equal(100, h.RatingRange);
        Assert.Equal(LfgQueueStatus.Queued, d.Status); // 150 apart

        // the rogue widening alone isn't enough: the healer still wants ±100
        await TestPlayer.Read<LfgMeDto>(await dps.TrySetRange(d.Id, 200));
        Assert.Equal(LfgQueueStatus.Queued, (await dps.Entry(d.PostingId))!.Status);

        var bad = await healer.TrySetRange(h.Id, 250);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("Pick a rating range", await bad.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await dps.TrySetRange(h.Id, 200)).StatusCode); // not theirs

        // once both allow 150, they're grouped straight away
        await TestPlayer.Read<LfgMeDto>(await healer.TrySetRange(h.Id, 150));
        var grouped = await healer.Entry(h.PostingId);
        Assert.Equal(LfgGroupStatus.Proposed, grouped!.GroupStatus);
        Assert.Equal(grouped.GroupId, (await dps.Entry(d.PostingId))!.GroupId);

        // a range only changes while searching
        Assert.Equal(HttpStatusCode.BadRequest, (await healer.TrySetRange(h.Id, 300)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(CloseEnough2v2))]
    public async Task Healer_and_dps_within_the_gap_are_grouped_and_form(string why, int healerRating, int dpsRating)
    {
        var healerChar = Of("Priest", "Discipline", rating2v2: healerRating);
        var dpsChar = Of("Rogue", "Subtlety", rating2v2: dpsRating);
        var healer = await TestPlayer.Create(app, healerChar);
        var dps = await TestPlayer.Create(app, dpsChar);

        var waiting = await healer.PostAndQueue(healerChar, Two);
        Assert.Equal(LfgQueueStatus.Queued, waiting.Status);
        Assert.Equal(healerRating, waiting.Rating);

        var matched = await dps.PostAndQueue(dpsChar, Two);
        Assert.True(matched.GroupStatus == LfgGroupStatus.Proposed, $"{why}: expected a group");
        var groupId = matched.GroupId!.Value;

        // contacts stay hidden until everyone says yes
        var proposed = await healer.Group(groupId);
        Assert.Equal("Healer + DPS", proposed.CompLabel);
        Assert.All(proposed.Members, m => Assert.Null(m.DiscordId));
        Assert.Equal(new[] { healerRating, dpsRating }.Order(), proposed.Members.Select(m => m.Rating).Order());

        await healer.Respond(groupId, accept: true);
        var formed = await dps.Respond(groupId, accept: true);
        Assert.Equal(LfgGroupStatus.Formed, formed.Status);
        Assert.All(formed.Members, m => Assert.NotNull(m.DiscordId));
        Assert.Contains(formed.Members, m => m.CharacterName == healerChar.Name && m.Spec == "Discipline");
    }

    public static TheoryData<string, int, int> TooFarApart2v2 => new()
    {
        { "one over the gap", 2000, 2301 },
        { "newcomer with a gladiator", 1400, 2500 },
        { "challenger with a duelist", 1650, 2150 },
    };

    [Theory]
    [MemberData(nameof(TooFarApart2v2))]
    public async Task Players_too_far_apart_keep_searching(string why, int healerRating, int dpsRating)
    {
        var healerChar = Of("Shaman", "Restoration", rating2v2: healerRating);
        var dpsChar = Of("Mage", "Frost", rating2v2: dpsRating);
        var healer = await TestPlayer.Create(app, healerChar);
        var dps = await TestPlayer.Create(app, dpsChar);

        await healer.PostAndQueue(healerChar, Two);
        var entry = await dps.PostAndQueue(dpsChar, Two);
        Assert.True(entry.Status == LfgQueueStatus.Queued, $"{why}: should still be searching");

        // someone at the DPS's level shows up later and gets the DPS, not the healer
        var partnerChar = Of("Monk", "Mistweaver", rating2v2: dpsRating - 50);
        var partner = await TestPlayer.Create(app, partnerChar);
        var found = await partner.PostAndQueue(partnerChar, Two);
        var group = await partner.Group(found.GroupId!.Value);
        Assert.Contains(group.Members, m => m.CharacterName == dpsChar.Name);
        Assert.DoesNotContain(group.Members, m => m.CharacterName == healerChar.Name);
        Assert.Equal(LfgQueueStatus.Queued, (await healer.Me()).Queue.Single().Status);
    }

    [Fact]
    public async Task Unrated_this_season_is_matched_on_solo_shuffle_rating()
    {
        // no 3v3 rating this season, but 2400 in Shuffle as Holy
        var shuffleHealer = Of("Paladin", "Holy", shuffle: 2400, best3v3: 1900);
        var melee = Of("Warrior", "Arms", rating3v3: 2350);
        var caster = Of("Warlock", "Affliction", rating3v3: 2300);
        var a = await TestPlayer.Create(app, shuffleHealer);
        var b = await TestPlayer.Create(app, melee);
        var c = await TestPlayer.Create(app, caster);

        Assert.Equal(2400, (await a.PostAndQueue(shuffleHealer, Three)).Rating);
        await b.PostAndQueue(melee, Three);
        var entry = await c.PostAndQueue(caster, Three);

        var group = await c.Group(entry.GroupId!.Value);
        Assert.Equal("Healer + melee + caster", group.CompLabel);
        Assert.Equal(2400, group.Members.Single(m => m.CharacterName == shuffleHealer.Name).Rating);
    }

    [Fact]
    public async Task Returning_player_is_matched_on_best_rating_ever()
    {
        var returning = Of("Druid", "Restoration", best2v2: 2650, gladiator: 1);
        var current = Of("Hunter", "Marksmanship", rating2v2: 2500);
        var newcomer = Of("Death Knight", "Unholy", rating2v2: 1500);
        var a = await TestPlayer.Create(app, returning);
        var b = await TestPlayer.Create(app, newcomer);
        var c = await TestPlayer.Create(app, current);

        Assert.Equal(2650, (await a.PostAndQueue(returning, Two)).Rating);
        Assert.Equal(LfgQueueStatus.Queued, (await b.PostAndQueue(newcomer, Two)).Status);
        var entry = await c.PostAndQueue(current, Two);
        var group = await c.Group(entry.GroupId!.Value);
        Assert.Equal(new[] { returning.Name, current.Name }.Order(), group.Members.Select(m => m.CharacterName).Order());
    }

    [Theory]
    [InlineData(2000, 2150, 2300, true)]
    [InlineData(2000, 2150, 2301, false)]
    [InlineData(1400, 1420, 1500, true)]
    [InlineData(1400, 2100, 2800, false)]
    public async Task Three_players_are_grouped_only_when_the_whole_group_is_close(int healer, int melee, int caster, bool groups)
    {
        var h = Of("Evoker", "Preservation", rating3v3: healer);
        var m = Of("Demon Hunter", "Havoc", rating3v3: melee);
        var r = Of("Priest", "Shadow", rating3v3: caster);
        var a = await TestPlayer.Create(app, h);
        var b = await TestPlayer.Create(app, m);
        var c = await TestPlayer.Create(app, r);

        await a.PostAndQueue(h, Three);
        await b.PostAndQueue(m, Three);
        var entry = await c.PostAndQueue(r, Three);
        Assert.Equal(groups, entry.GroupStatus == LfgGroupStatus.Proposed);
    }

    [Fact]
    public async Task Two_healers_dont_make_a_2v2_group()
    {
        var h1 = Of("Priest", "Holy", rating2v2: 2000);
        var h2 = Of("Monk", "Mistweaver", rating2v2: 2000);
        var a = await TestPlayer.Create(app, h1);
        var b = await TestPlayer.Create(app, h2);
        await a.PostAndQueue(h1, Two);
        Assert.Equal(LfgQueueStatus.Queued, (await b.PostAndQueue(h2, Two)).Status);
    }

    [Fact]
    public async Task Two_dps_never_group_without_a_healer()
    {
        var rogue = Of("Rogue", "Assassination", rating2v2: 2000);
        var mage = Of("Mage", "Fire", rating2v2: 2050);
        var a = await TestPlayer.Create(app, rogue);
        var b = await TestPlayer.Create(app, mage);
        await a.PostAndQueue(rogue, Two);
        Assert.Equal(LfgQueueStatus.Queued, (await b.PostAndQueue(mage, Two)).Status);
    }

    [Fact]
    public async Task A_healer_only_meets_the_dps_in_their_compositions()
    {
        var healerChar = Of("Priest", "Discipline", rating2v2: 2000);
        var mageChar = Of("Mage", "Frost", rating2v2: 2000);
        var rogueChar = Of("Rogue", "Subtlety", rating2v2: 2100);
        var healer = await TestPlayer.Create(app, healerChar);
        var mage = await TestPlayer.Create(app, mageChar);
        var rogue = await TestPlayer.Create(app, rogueChar);

        // a Disc Priest who only plays with Rogues
        var posting = await healer.Post(healerChar, Two, ["Rogue:Subtlety"], ["Rogue:Assassination"], ["Rogue:Outlaw"]);
        Assert.Equal(3, posting.Comps.Count);
        await healer.Queue(posting.Id);

        Assert.Equal(LfgQueueStatus.Queued, (await mage.PostAndQueue(mageChar, Two)).Status);
        var entry = await rogue.PostAndQueue(rogueChar, Two);
        var group = await rogue.Group(entry.GroupId!.Value);
        Assert.Equal(new[] { healerChar.Name, rogueChar.Name }.Order(), group.Members.Select(m => m.CharacterName).Order());
    }

    [Fact]
    public async Task A_dps_isnt_grouped_with_a_healer_they_didnt_list()
    {
        var holyChar = Of("Paladin", "Holy", rating2v2: 1800);
        var warriorChar = Of("Warrior", "Arms", rating2v2: 1800);
        var holy = await TestPlayer.Create(app, holyChar);
        var warrior = await TestPlayer.Create(app, warriorChar);

        await holy.PostAndQueue(holyChar, Two);
        Assert.Equal(LfgQueueStatus.Queued, (await warrior.PostAndQueue(warriorChar, Two, ["Priest:Discipline"], ["Druid:Restoration"])).Status);
    }

    // the example from the brief: a Subtlety Rogue who wants a Mistweaver and a Fire Mage
    [Fact]
    public async Task A_3v3_composition_matches_exactly_those_players()
    {
        var rogueChar = Of("Rogue", "Subtlety", rating3v3: 2200);
        var monkChar = Of("Monk", "Mistweaver", rating3v3: 2200);
        var frostChar = Of("Mage", "Frost", rating3v3: 2200);
        var fireChar = Of("Mage", "Fire", rating3v3: 2250);
        var rogue = await TestPlayer.Create(app, rogueChar);
        var monk = await TestPlayer.Create(app, monkChar);
        var frost = await TestPlayer.Create(app, frostChar);
        var fire = await TestPlayer.Create(app, fireChar);

        await rogue.PostAndQueue(rogueChar, Three, ["Monk:Mistweaver", "Mage:Fire"]);
        // the Mistweaver takes any two DPS; a Frost Mage isn't what the Rogue listed
        await monk.PostAndQueue(monkChar, Three);
        Assert.Equal(LfgQueueStatus.Queued, (await frost.PostAndQueue(frostChar, Three)).Status);

        var entry = await fire.PostAndQueue(fireChar, Three);
        var group = await fire.Group(entry.GroupId!.Value);
        Assert.Equal(new[] { rogueChar.Name, monkChar.Name, fireChar.Name }.Order(), group.Members.Select(m => m.CharacterName).Order());
        Assert.Equal("Healer + melee + caster", group.CompLabel);
    }

    [Fact]
    public async Task More_compositions_widen_the_search()
    {
        var mageChar = Of("Mage", "Frost", rating3v3: 2000);
        var druidChar = Of("Druid", "Restoration", rating3v3: 2000);
        var warriorChar = Of("Warrior", "Arms", rating3v3: 2050);
        var mage = await TestPlayer.Create(app, mageChar);
        var druid = await TestPlayer.Create(app, druidChar);
        var warrior = await TestPlayer.Create(app, warriorChar);

        await druid.PostAndQueue(druidChar, Three);
        await warrior.PostAndQueue(warriorChar, Three);
        // the first composition isn't around (no Holy Priest, no Rogue); the second one is
        var entry = await mage.PostAndQueue(mageChar, Three,
            ["Priest:Holy", "Rogue:Subtlety"], ["Druid:Restoration", "Warrior:Arms"]);
        var group = await mage.Group(entry.GroupId!.Value);
        Assert.Equal(new[] { mageChar.Name, druidChar.Name, warriorChar.Name }.Order(), group.Members.Select(m => m.CharacterName).Order());
    }

    [Fact]
    public async Task In_3v3_the_two_dps_have_to_want_each_other()
    {
        var healerChar = Of("Shaman", "Restoration", rating3v3: 2200);
        var mageChar = Of("Mage", "Frost", rating3v3: 2200);
        var warriorChar = Of("Warrior", "Arms", rating3v3: 2200);
        var rogueChar = Of("Rogue", "Subtlety", rating3v3: 2250);
        var healer = await TestPlayer.Create(app, healerChar);
        var mage = await TestPlayer.Create(app, mageChar);
        var warrior = await TestPlayer.Create(app, warriorChar);
        var rogue = await TestPlayer.Create(app, rogueChar);

        await healer.PostAndQueue(healerChar, Three);
        // the Mage plays with a Rogue and any healer; the Warrior with anyone
        await mage.PostAndQueue(mageChar, Three, [LfgCatalog.AnyHealer, "Rogue:Subtlety"]);
        Assert.Equal(LfgQueueStatus.Queued, (await warrior.PostAndQueue(warriorChar, Three)).Status);

        var entry = await rogue.PostAndQueue(rogueChar, Three);
        var group = await rogue.Group(entry.GroupId!.Value);
        Assert.Equal(new[] { healerChar.Name, mageChar.Name, rogueChar.Name }.Order(), group.Members.Select(m => m.CharacterName).Order());
    }

    [Theory]
    [InlineData("Priest", "Holy", "Druid:Restoration", "Each composition is one DPS beside you")]
    [InlineData("Rogue", "Subtlety", "Mage:Frost", "Each composition is one healer beside you")]
    [InlineData("Rogue", "Subtlety", "Mage:Frostfire", "Mage:Frostfire isn't a class and spec we know.")]
    public async Task Compositions_that_break_the_one_healer_rule_are_refused(string cls, string spec, string slot, string error)
    {
        var c = Of(cls, spec, rating2v2: 2000);
        var p = await TestPlayer.Create(app, c);
        var response = await p.TryPost(c, Two, spec, [slot]);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(error, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Different_regions_never_meet()
    {
        var usHealer = Of("Shaman", "Restoration", rating2v2: 2100);
        var euDps = Of("Warrior", "Arms", rating2v2: 2100);
        var a = await TestPlayer.Create(app, "us", usHealer);
        var b = await TestPlayer.Create(app, "eu", euDps);
        await a.PostAndQueue(usHealer, Two);
        Assert.Equal(LfgQueueStatus.Queued, (await b.PostAndQueue(euDps, Two)).Status);
    }

    [Fact]
    public async Task A_decline_sends_the_others_back_with_their_place()
    {
        var dpsChar = Of("Rogue", "Outlaw", rating2v2: 1800);
        var flakyChar = Of("Priest", "Discipline", rating2v2: 1850);
        var steadyChar = Of("Paladin", "Holy", rating2v2: 1700);
        var dps = await TestPlayer.Create(app, dpsChar);
        var flaky = await TestPlayer.Create(app, flakyChar);
        var steady = await TestPlayer.Create(app, steadyChar);

        var dpsEntry = await dps.PostAndQueue(dpsChar, Two);
        var proposal = await flaky.PostAndQueue(flakyChar, Two);
        await dps.Respond(proposal.GroupId!.Value, accept: true);
        var declined = await flaky.Respond(proposal.GroupId!.Value, accept: false);
        Assert.Equal(LfgGroupStatus.Disbanded, declined.Status);

        Assert.Empty((await flaky.Me()).Queue);
        var back = (await dps.Me()).Queue.Single();
        Assert.Equal(LfgQueueStatus.Queued, back.Status);
        Assert.Equal(dpsEntry.QueuedAt, back.QueuedAt);

        var entry = await steady.PostAndQueue(steadyChar, Two);
        var group = await steady.Group(entry.GroupId!.Value);
        Assert.Contains(group.Members, m => m.CharacterName == dpsChar.Name);
    }

    [Fact]
    public async Task One_player_can_try_each_of_their_characters()
    {
        // one buyer with a spread of characters, as in the dev test mode
        var glad = Of("Mage", "Frost", rating2v2: 2480, best2v2: 2750, gladiator: 3, rankOne: "Forged Gladiator");
        var duelist = Of("Priest", "Discipline", rating2v2: 2150);
        var combatant = Of("Warrior", "Arms", rating2v2: 1350);
        var fresh = Of("Paladin", "Retribution");
        var me = await TestPlayer.Create(app, glad, duelist, combatant, fresh);

        // one partner waiting near each level
        var partners = new Dictionary<string, TestCharacter>
        {
            [glad.Name] = Of("Monk", "Mistweaver", rating2v2: 2450),
            [duelist.Name] = Of("Hunter", "Beast Mastery", rating2v2: 2100),
            [combatant.Name] = Of("Shaman", "Restoration", rating2v2: 1400),
        };
        foreach (var p in partners.Values)
        {
            var player = await TestPlayer.Create(app, p);
            await player.PostAndQueue(p, Two);
        }

        foreach (var mine in new[] { glad, duelist, combatant })
        {
            var entry = await me.PostAndQueue(mine, Two);
            Assert.NotNull(entry.GroupId);
            var group = await me.Group(entry.GroupId!.Value);
            Assert.Contains(group.Members, m => m.CharacterName == partners[mine.Name].Name);
            // decline and move on to the next character
            await me.Respond(entry.GroupId.Value, accept: false);
        }

        // nobody near a fresh character's 0
        Assert.Equal(LfgQueueStatus.Queued, (await me.PostAndQueue(fresh, Two)).Status);
    }

    [Fact]
    public async Task A_ladder_of_players_only_forms_valid_groups()
    {
        // 18 players from 1400 to 2950 across every role, in both brackets
        var specs = new (string Class, string Spec)[]
        {
            ("Priest", "Discipline"), ("Rogue", "Subtlety"), ("Mage", "Frost"), ("Shaman", "Restoration"), ("Warrior", "Arms"),
            ("Warlock", "Destruction"), ("Druid", "Restoration"), ("Death Knight", "Frost"), ("Hunter", "Marksmanship"),
        };
        var players = new List<(TestPlayer Player, TestCharacter Char, LfgBracket Bracket)>();
        for (var i = 0; i < 18; i++)
        {
            var (cls, spec) = specs[i % specs.Length];
            var rating = 1400 + i * 37 * (i % 3 + 1) % 1550;
            var c = Of(cls, spec, rating2v2: rating, rating3v3: rating);
            var bracket = i % 2 == 0 ? Two : Three;
            var p = await TestPlayer.Create(app, c);
            players.Add((p, c, bracket));
            await p.PostAndQueue(c, bracket);
        }
        await app.RunMaintenance();

        var seen = new HashSet<string>();
        var groups = new Dictionary<long, LfgGroupDto>();
        foreach (var (player, c, _) in players)
        {
            var entry = (await player.Me()).Queue.SingleOrDefault();
            if (entry?.GroupId is not { } id) continue;
            groups[id] = await player.Group(id);
            Assert.True(seen.Add(c.Name), $"{c} is in two groups");
        }

        Assert.NotEmpty(groups);
        foreach (var g in groups.Values)
        {
            var ratings = g.Members.Select(m => m.Rating).ToList();
            Assert.True(ratings.Max() - ratings.Min() <= 300, $"group {g.Id} spans {ratings.Min()}–{ratings.Max()}");
            Assert.Equal(LfgCatalog.Size(g.Bracket), g.Members.Count);
            var comp = LfgCatalog.Comps.Single(c => c.Label == g.CompLabel && c.Bracket == g.Bracket);
            Assert.True(LfgCatalog.Fills(comp, g.Members.Select(m => m.Role).ToList()), $"group {g.Id} doesn't fill {comp.Label}");
        }
    }
}
