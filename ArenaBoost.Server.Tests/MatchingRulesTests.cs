using ArenaBoost.Server.Data;
using ArenaBoost.Server.Services;

namespace ArenaBoost.Server.Tests;

// the matching rules on their own, no database: which rating a character is matched on, which roles fill which
// compositions, and which queued players make a group
public class MatchingRulesTests
{
    private static LfgCharacter Character(int r2 = 0, int r3 = 0, string shuffle = "", int best2 = 0, int best3 = 0) => new()
    {
        Rating2v2 = r2, Rating3v3 = r3, ShuffleRatings = shuffle, Best2v2 = best2, Best3v3 = best3,
    };

    // experience profile → the rating the queue uses
    public static TheoryData<string, LfgCharacter, LfgBracket, string, int> Profiles => new()
    {
        { "rated this season uses the bracket rating", Character(r2: 2100, r3: 2300, shuffle: "Frost=2600", best2: 2700), LfgBracket.TwoVsTwo, "Frost", 2100 },
        { "3v3 uses the 3v3 rating", Character(r2: 2100, r3: 2300), LfgBracket.ThreeVsThree, "Frost", 2300 },
        { "unrated in the bracket falls back to the spec's Shuffle", Character(r3: 0, shuffle: "Frost=2400;Fire=1900"), LfgBracket.ThreeVsThree, "Frost", 2400 },
        { "Shuffle of another spec doesn't count", Character(shuffle: "Fire=1900", best3: 2250), LfgBracket.ThreeVsThree, "Frost", 2250 },
        { "returning player falls back to best ever", Character(best2: 2650, best3: 2900), LfgBracket.TwoVsTwo, "Arms", 2650 },
        { "fresh character is unrated", Character(), LfgBracket.TwoVsTwo, "Arms", 0 },
        { "Gladiator-level current rating", Character(r2: 2950, r3: 3100), LfgBracket.ThreeVsThree, "Holy", 3100 },
    };

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Match_rating_follows_experience(string why, LfgCharacter c, LfgBracket bracket, string spec, int expected)
    {
        Assert.True(expected == BattleNetService.MatchRating(c, bracket, spec), why);
    }

    [Theory]
    [InlineData("2-healer-dps", new[] { LfgRole.Healer, LfgRole.Ranged }, true)]
    [InlineData("2-healer-dps", new[] { LfgRole.Tank, LfgRole.Healer }, true)]
    [InlineData("2-healer-dps", new[] { LfgRole.Healer, LfgRole.Healer }, false)]
    [InlineData("2-healer-dps", new[] { LfgRole.Melee, LfgRole.Ranged }, false)]
    [InlineData("3-healer-melee-ranged", new[] { LfgRole.Ranged, LfgRole.Healer, LfgRole.Melee }, true)]
    [InlineData("3-healer-melee-ranged", new[] { LfgRole.Ranged, LfgRole.Healer, LfgRole.Tank }, true)]
    [InlineData("3-healer-melee-ranged", new[] { LfgRole.Ranged, LfgRole.Healer, LfgRole.Ranged }, false)]
    [InlineData("3-healer-melee-melee", new[] { LfgRole.Melee, LfgRole.Healer, LfgRole.Melee }, true)]
    [InlineData("3-healer-ranged-ranged", new[] { LfgRole.Melee, LfgRole.Healer, LfgRole.Ranged }, false)]
    public void Roles_fill_compositions(string comp, LfgRole[] roles, bool fills)
    {
        Assert.Equal(fills, LfgCatalog.Fills(LfgCatalog.Comp(comp)!, roles));
    }

    // every group has exactly one healer
    [Theory]
    [InlineData(LfgBracket.TwoVsTwo, new[] { LfgRole.Healer, LfgRole.Melee }, "Healer + DPS")]
    [InlineData(LfgBracket.TwoVsTwo, new[] { LfgRole.Melee, LfgRole.Ranged }, null)]
    [InlineData(LfgBracket.TwoVsTwo, new[] { LfgRole.Healer, LfgRole.Healer }, null)]
    [InlineData(LfgBracket.ThreeVsThree, new[] { LfgRole.Healer, LfgRole.Melee, LfgRole.Ranged }, "Healer + melee + caster")]
    [InlineData(LfgBracket.ThreeVsThree, new[] { LfgRole.Ranged, LfgRole.Healer, LfgRole.Ranged }, "Healer + double caster")]
    [InlineData(LfgBracket.ThreeVsThree, new[] { LfgRole.Melee, LfgRole.Tank, LfgRole.Healer }, "Healer + double melee")]
    [InlineData(LfgBracket.ThreeVsThree, new[] { LfgRole.Melee, LfgRole.Ranged, LfgRole.Ranged }, null)]
    [InlineData(LfgBracket.ThreeVsThree, new[] { LfgRole.Healer, LfgRole.Healer, LfgRole.Ranged }, null)]
    public void Groups_need_exactly_one_healer(LfgBracket bracket, LfgRole[] roles, string? label)
    {
        Assert.Equal(label, LfgCatalog.CompFor(bracket, roles)?.Label);
    }

    private const string H = LfgCatalog.AnyHealer, D = LfgCatalog.AnyDps;

    // what a composition may hold: the players beside you, one healer per group
    [Theory]
    [InlineData(LfgBracket.TwoVsTwo, LfgRole.Healer, new[] { "Rogue:Subtlety" }, null)]
    [InlineData(LfgBracket.TwoVsTwo, LfgRole.Healer, new[] { D }, null)]
    [InlineData(LfgBracket.TwoVsTwo, LfgRole.Healer, new[] { "Priest:Holy" }, "Each composition is one DPS beside you: every group has exactly one healer.")]
    [InlineData(LfgBracket.TwoVsTwo, LfgRole.Melee, new[] { "Priest:Discipline" }, null)]
    [InlineData(LfgBracket.TwoVsTwo, LfgRole.Melee, new[] { "Mage:Frost" }, "Each composition is one healer beside you: every group has exactly one healer.")]
    [InlineData(LfgBracket.TwoVsTwo, LfgRole.Melee, new[] { "Priest:Discipline", "Mage:Frost" }, "Each composition is one healer beside you: every group has exactly one healer.")]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Melee, new[] { "Monk:Mistweaver", "Mage:Fire" }, null)]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Melee, new[] { H, D }, null)]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Melee, new[] { "Monk:Mistweaver", "Priest:Holy" }, "Each composition is one healer and one DPS beside you: every group has exactly one healer.")]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Ranged, new[] { "Mage:Fire", "Rogue:Subtlety" }, "Each composition is one healer and one DPS beside you: every group has exactly one healer.")]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Healer, new[] { "Mage:Fire", "Rogue:Subtlety" }, null)]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Healer, new[] { "Mage:Fire" }, "Each composition is two DPS beside you: every group has exactly one healer.")]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Tank, new[] { "Warrior:Protection", "Druid:Restoration" }, null)]
    [InlineData(LfgBracket.ThreeVsThree, LfgRole.Healer, new[] { "Mage:Frostfire", "Mage:Fire" }, "Mage:Frostfire isn't a class and spec we know.")]
    public void Compositions_follow_the_one_healer_rule(LfgBracket bracket, LfgRole role, string[] comp, string? error)
    {
        var (comps, problem) = LfgCatalog.CheckComps(bracket, role, [comp]);
        Assert.Equal(error, problem);
        if (error is null) Assert.Single(comps!);
    }

    [Fact]
    public void Compositions_are_cleaned_up()
    {
        var (comps, _) = LfgCatalog.CheckComps(LfgBracket.ThreeVsThree, LfgRole.Melee,
            [["mage:fire", "monk:mistweaver"], ["Monk:Mistweaver", "Mage:Fire"], [D, H]]);
        // healer first, catalog spelling, the repeat dropped
        Assert.Equal([["Monk:Mistweaver", "Mage:Fire"], [H, D]], comps);
        Assert.Equal("Add at least one composition.", LfgCatalog.CheckComps(LfgBracket.TwoVsTwo, LfgRole.Melee, []).Error);
        Assert.Equal("Monk:Mistweaver+Mage:Fire|any-healer+any-dps", LfgCatalog.CompsText(comps!));
        Assert.Equal(comps, LfgCatalog.ParseComps(LfgCatalog.CompsText(comps!)));
    }

    [Theory]
    [InlineData("Monk:Mistweaver+Mage:Fire", new[] { "Mage:Fire", "Monk:Mistweaver" }, true)]
    [InlineData("Monk:Mistweaver+Mage:Fire", new[] { "Mage:Frost", "Monk:Mistweaver" }, false)]
    [InlineData("any-healer+Mage:Fire", new[] { "Priest:Holy", "Mage:Fire" }, true)]
    [InlineData("any-healer+any-dps", new[] { "Priest:Holy", "Priest:Discipline" }, false)]
    [InlineData("any-dps+any-dps", new[] { "Rogue:Subtlety", "Mage:Fire" }, true)]
    [InlineData("Priest:Holy|Druid:Restoration", new[] { "Druid:Restoration" }, true)]
    [InlineData("Priest:Holy|Druid:Restoration", new[] { "Monk:Mistweaver" }, false)]
    public void A_player_wants_the_others_when_they_are_one_composition(string comps, string[] others, bool wants)
    {
        Assert.Equal(wants, LfgCatalog.Wants(LfgCatalog.ParseComps(comps), others));
    }

    private static long ids;

    private static LfgQueueEntry Entry(string specKey, int rating, LfgBracket bracket = LfgBracket.TwoVsTwo, params string[][] comps) =>
        Ranged(specKey, rating, 300, bracket, comps);

    private static LfgQueueEntry Ranged(string specKey, int rating, int range, LfgBracket bracket = LfgBracket.TwoVsTwo, params string[][] comps)
    {
        var role = LfgCatalog.RoleOf(specKey)!.Value;
        var (healers, dps) = LfgCatalog.SlotsFor(bracket, role);
        string[] open = [.. Enumerable.Repeat(H, healers), .. Enumerable.Repeat(D, dps)];
        return new LfgQueueEntry
        {
            Id = ++ids,
            UserId = ids,
            SpecKey = specKey,
            Role = role,
            Rating = rating,
            Bracket = bracket,
            Comps = LfgCatalog.CompsText(comps.Length > 0 ? comps : [open]),
            RatingRange = range,
        };
    }

    [Theory]
    [InlineData(2000, 2300, true)]   // exactly the gap
    [InlineData(2000, 2301, false)]  // one over
    [InlineData(2300, 2000, true)]   // either direction
    [InlineData(1400, 2900, false)]  // newcomer and gladiator
    [InlineData(0, 250, true)]       // two unrated-ish characters
    public void Two_player_gap(int healer, int dps, bool matches)
    {
        var a = Entry("Priest:Discipline", healer);
        var b = Entry("Mage:Frost", dps);
        Assert.Equal(matches, LfgQueueService.Find(a, [b], 2) is not null);
    }

    [Theory]
    [InlineData(100, 100, 100, true)]   // both at the default, exactly 100 apart
    [InlineData(100, 100, 101, false)]
    [InlineData(300, 100, 150, false)]  // one widened, the other didn't: the narrower range counts
    [InlineData(300, 200, 150, true)]
    [InlineData(500, 500, 500, true)]
    public void Each_players_range_is_respected(int healerRange, int dpsRange, int apart, bool matches)
    {
        var healer = Ranged("Priest:Discipline", 2000, healerRange);
        var dps = Ranged("Mage:Frost", 2000 + apart, dpsRange);
        Assert.Equal(matches, LfgQueueService.Find(healer, [dps], 2) is not null);
        Assert.Equal(matches, LfgQueueService.Find(dps, [healer], 2) is not null);
    }

    [Fact]
    public void Three_player_gap_is_measured_across_the_whole_group()
    {
        const LfgBracket three = LfgBracket.ThreeVsThree;
        var healer = Entry("Shaman:Restoration", 2150, three);
        // each is within 300 of the healer, but 350 apart from each other
        var low = Entry("Rogue:Subtlety", 1975, three);
        var high = Entry("Mage:Frost", 2325, three);
        Assert.Null(LfgQueueService.Find(healer, [low, high], 3));

        var close = Entry("Warlock:Affliction", 2200, three);
        var found = LfgQueueService.Find(healer, [low, high, close], 3);
        Assert.NotNull(found);
        Assert.Equal([healer.Id, low.Id, close.Id], found.Value.Members.Select(m => m.Id));
    }

    [Fact]
    public void Two_dps_never_group_without_a_healer()
    {
        var a = Entry("Rogue:Subtlety", 2000);
        var b = Entry("Mage:Frost", 2000);
        Assert.Null(LfgQueueService.Find(a, [b], 2));

        const LfgBracket three = LfgBracket.ThreeVsThree;
        var c = Entry("Rogue:Subtlety", 2000, three);
        var d = Entry("Mage:Frost", 2000, three);
        var e = Entry("Warrior:Arms", 2000, three);
        Assert.Null(LfgQueueService.Find(c, [d, e], 3));
    }

    [Fact]
    public void Everyone_has_to_list_the_others()
    {
        // the healer only plays with Rogues; the Mage is left out
        var healer = Entry("Priest:Discipline", 2000, LfgBracket.TwoVsTwo, ["Rogue:Subtlety"], ["Rogue:Assassination"]);
        var mage = Entry("Mage:Frost", 2000);
        Assert.Null(LfgQueueService.Find(healer, [mage], 2));
        Assert.Null(LfgQueueService.Find(mage, [healer], 2));

        // the Rogue picked only Holy Paladins, so a Disc Priest isn't enough either
        var picky = Entry("Rogue:Subtlety", 2000, LfgBracket.TwoVsTwo, ["Paladin:Holy"]);
        Assert.Null(LfgQueueService.Find(healer, [picky], 2));

        var rogue = Entry("Rogue:Subtlety", 2000);
        Assert.NotNull(LfgQueueService.Find(healer, [mage, picky, rogue], 2));
    }

    [Fact]
    public void In_3v3_the_two_dps_must_pick_each_other()
    {
        const LfgBracket three = LfgBracket.ThreeVsThree;
        var healer = Entry("Monk:Mistweaver", 2100, three);
        var mage = Entry("Mage:Frost", 2100, three, [H, "Rogue:Subtlety"]);
        var warrior = Entry("Warrior:Arms", 2100, three, [H, "Mage:Frost"]);
        // the Mage wants a Rogue, not the Warrior
        Assert.Null(LfgQueueService.Find(healer, [mage, warrior], 3));

        var rogue = Entry("Rogue:Subtlety", 2120, three, [H, "Mage:Frost"]);
        var found = LfgQueueService.Find(healer, [mage, warrior, rogue], 3);
        Assert.Equal([healer.Id, mage.Id, rogue.Id], found!.Value.Members.Select(m => m.Id));
        Assert.Equal("Healer + melee + caster", found.Value.Comp.Label);
    }

    [Fact]
    public void Longest_waiting_partner_is_picked_first()
    {
        var first = Entry("Rogue:Subtlety", 2250);
        var second = Entry("Mage:Frost", 2000);
        var healer = Entry("Priest:Discipline", 2010);
        // candidates arrive oldest first, as TryMatch loads them
        var found = LfgQueueService.Find(healer, [first, second], 2);
        Assert.Equal(first.Id, found!.Value.Members[1].Id);
    }

    [Fact]
    public void Old_groups_keep_their_composition_names()
    {
        Assert.Equal("Double DPS", LfgCatalog.Label("2-dps-dps"));
        Assert.Equal("Triple DPS", LfgCatalog.Label("3-dps-dps-dps"));
        Assert.Equal("Healer + DPS", LfgCatalog.Label("2-healer-dps"));
    }
}
