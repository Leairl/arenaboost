namespace ArenaBoost.Server.Data;

public record LfgSpec(string Name, LfgRole Role);
public record LfgClass(string Name, string Color, IReadOnlyList<LfgSpec> Specs);

// a team composition: one slot per player. Dps takes Melee or Ranged; a tank spec fills a Melee slot.
public enum LfgSlot
{
    Healer,
    Melee,
    Ranged,
    Dps,
}

public record LfgComp(string Key, LfgBracket Bracket, string Label, IReadOnlyList<LfgSlot> Slots);

// the playable classes and specs (retail), and the compositions players can ask for
public static class LfgCatalog
{
    private static LfgSpec H(string n) => new(n, LfgRole.Healer);
    private static LfgSpec M(string n) => new(n, LfgRole.Melee);
    private static LfgSpec R(string n) => new(n, LfgRole.Ranged);
    private static LfgSpec T(string n) => new(n, LfgRole.Tank);

    public static readonly IReadOnlyList<LfgClass> Classes =
    [
        new("Death Knight", "#C41E3A", [T("Blood"), M("Frost"), M("Unholy")]),
        new("Demon Hunter", "#A330C9", [M("Havoc"), T("Vengeance"), R("Devourer")]),
        new("Druid", "#FF7C0A", [R("Balance"), M("Feral"), T("Guardian"), H("Restoration")]),
        new("Evoker", "#33937F", [R("Devastation"), H("Preservation"), R("Augmentation")]),
        new("Hunter", "#AAD372", [R("Beast Mastery"), R("Marksmanship"), M("Survival")]),
        new("Mage", "#3FC7EB", [R("Arcane"), R("Fire"), R("Frost")]),
        new("Monk", "#00FF98", [T("Brewmaster"), H("Mistweaver"), M("Windwalker")]),
        new("Paladin", "#F48CBA", [H("Holy"), T("Protection"), M("Retribution")]),
        new("Priest", "#FFFFFF", [H("Discipline"), H("Holy"), R("Shadow")]),
        new("Rogue", "#FFF468", [M("Assassination"), M("Outlaw"), M("Subtlety")]),
        new("Shaman", "#0070DD", [R("Elemental"), M("Enhancement"), H("Restoration")]),
        new("Warlock", "#8788EE", [R("Affliction"), R("Demonology"), R("Destruction")]),
        new("Warrior", "#C69B6D", [M("Arms"), M("Fury"), T("Protection")]),
    ];

    // every group has exactly one healer: 2v2 is a healer and a DPS, 3v3 a healer and two DPS. The label only
    // describes the group; who plays with whom is each player's choice of partner specs (see Partners).
    public static readonly IReadOnlyList<LfgComp> Comps =
    [
        new("2-healer-dps", LfgBracket.TwoVsTwo, "Healer + DPS", [LfgSlot.Healer, LfgSlot.Dps]),
        new("3-healer-melee-ranged", LfgBracket.ThreeVsThree, "Healer + melee + caster", [LfgSlot.Healer, LfgSlot.Melee, LfgSlot.Ranged]),
        new("3-healer-melee-melee", LfgBracket.ThreeVsThree, "Healer + double melee", [LfgSlot.Healer, LfgSlot.Melee, LfgSlot.Melee]),
        new("3-healer-ranged-ranged", LfgBracket.ThreeVsThree, "Healer + double caster", [LfgSlot.Healer, LfgSlot.Ranged, LfgSlot.Ranged]),
    ];

    // compositions from before every group needed a healer, still named on old groups
    private static readonly Dictionary<string, string> RetiredLabels = new()
    {
        ["2-dps-dps"] = "Double DPS",
        ["3-dps-dps-dps"] = "Triple DPS",
    };

    public static string Label(string compKey) => Comp(compKey)?.Label ?? RetiredLabels.GetValueOrDefault(compKey, compKey);

    public static int Size(LfgBracket bracket) => bracket == LfgBracket.TwoVsTwo ? 2 : 3;

    public static LfgClass? Class(string name) =>
        Classes.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    public static LfgSpec? Spec(string className, string spec) =>
        Class(className)?.Specs.FirstOrDefault(s => string.Equals(s.Name, spec, StringComparison.OrdinalIgnoreCase));

    public static LfgComp? Comp(string key) => Comps.FirstOrDefault(c => c.Key == key);

    public static bool Fits(LfgSlot slot, LfgRole role) => slot switch
    {
        LfgSlot.Healer => role == LfgRole.Healer,
        LfgSlot.Melee => role is LfgRole.Melee or LfgRole.Tank,
        LfgSlot.Ranged => role == LfgRole.Ranged,
        _ => role != LfgRole.Healer,
    };

    // whether these players' roles fill the composition's slots, one player per slot
    public static bool Fills(LfgComp comp, IReadOnlyList<LfgRole> roles)
    {
        if (roles.Count != comp.Slots.Count) return false;
        var used = new bool[comp.Slots.Count];
        bool Place(int i)
        {
            if (i == roles.Count) return true;
            for (var s = 0; s < comp.Slots.Count; s++)
            {
                if (used[s] || !Fits(comp.Slots[s], roles[i])) continue;
                used[s] = true;
                if (Place(i + 1)) return true;
                used[s] = false;
            }
            return false;
        }
        return Place(0);
    }

    // the composition these roles make, if they make one (exactly one healer)
    public static LfgComp? CompFor(LfgBracket bracket, IReadOnlyList<LfgRole> roles) =>
        Comps.FirstOrDefault(c => c.Bracket == bracket && Fills(c, roles));

    // a spec as players pick it for their partners: "Priest:Discipline"
    public static string SpecKey(string className, string spec) => $"{className}:{spec}";

    public static IEnumerable<(LfgClass Class, LfgSpec Spec)> AllSpecs() =>
        Classes.SelectMany(c => c.Specs.Select(s => (c, s)));

    public static LfgRole? RoleOf(string specKey)
    {
        var parts = specKey.Split(':', 2);
        return parts.Length == 2 ? Spec(parts[0], parts[1])?.Role : null;
    }

    // a composition slot can name a spec ("Priest:Discipline") or take anyone of a kind
    public const string AnyHealer = "any-healer";
    public const string AnyDps = "any-dps";
    public const int MaxComps = 50;

    public static bool IsHealerSlot(string slot) =>
        slot == AnyHealer || (slot != AnyDps && RoleOf(slot) == LfgRole.Healer);

    public static IEnumerable<string> HealerSpecs() => AllSpecs().Where(x => x.Spec.Role == LfgRole.Healer).Select(x => SpecKey(x.Class.Name, x.Spec.Name));
    public static IEnumerable<string> DpsSpecs() => AllSpecs().Where(x => x.Spec.Role != LfgRole.Healer).Select(x => SpecKey(x.Class.Name, x.Spec.Name));

    // a composition is the players a poster wants beside them; every group has exactly one healer, so:
    //   2v2: a healer lists one DPS, a DPS lists one healer
    //   3v3: a healer lists two DPS, a DPS lists one healer and one DPS
    public static (int Healers, int Dps) SlotsFor(LfgBracket bracket, LfgRole role) => (bracket, role == LfgRole.Healer) switch
    {
        (LfgBracket.TwoVsTwo, true) => (0, 1),
        (LfgBracket.TwoVsTwo, false) => (1, 0),
        (_, true) => (0, 2),
        _ => (1, 1),
    };

    // the compositions cleaned up (catalog spelling, healer first, no repeats), or why they can't be used
    public static (List<List<string>>? Comps, string? Error) CheckComps(LfgBracket bracket, LfgRole role, IEnumerable<IEnumerable<string>> comps)
    {
        var (healers, dps) = SlotsFor(bracket, role);
        var shape = (healers, dps) switch
        {
            (0, 1) => "one DPS", (1, 0) => "one healer", (0, 2) => "two DPS", _ => "one healer and one DPS",
        };
        var known = AllSpecs().Select(x => SpecKey(x.Class.Name, x.Spec.Name)).ToDictionary(k => k, StringComparer.OrdinalIgnoreCase);
        var result = new List<List<string>>();
        var seen = new HashSet<string>();
        foreach (var comp in comps)
        {
            var slots = new List<string>();
            foreach (var raw in comp.Select(x => x.Trim()))
            {
                if (raw.Equals(AnyHealer, StringComparison.OrdinalIgnoreCase)) slots.Add(AnyHealer);
                else if (raw.Equals(AnyDps, StringComparison.OrdinalIgnoreCase)) slots.Add(AnyDps);
                else if (known.TryGetValue(raw, out var key)) slots.Add(key);
                else return (null, $"{raw} isn't a class and spec we know.");
            }
            if (slots.Count(IsHealerSlot) != healers || slots.Count(x => !IsHealerSlot(x)) != dps)
                return (null, $"Each composition is {shape} beside you: every group has exactly one healer.");
            // healer first, then the DPS in a fixed order, so the same composition is never listed twice
            var ordered = slots.Where(IsHealerSlot).Concat(slots.Where(x => !IsHealerSlot(x)).Order(StringComparer.Ordinal)).ToList();
            if (seen.Add(string.Join("+", ordered))) result.Add(ordered);
        }
        if (result.Count == 0) return (null, "Add at least one composition.");
        if (result.Count > MaxComps) return (null, $"You can list up to {MaxComps} compositions.");
        return (result, null);
    }

    // stored as "Priest:Discipline+Mage:Frost|any-healer+Rogue:Subtlety"
    public static string CompsText(IEnumerable<IEnumerable<string>> comps) => string.Join("|", comps.Select(c => string.Join("+", c)));

    public static List<List<string>> ParseComps(string text) => text
        .Split('|', StringSplitOptions.RemoveEmptyEntries)
        .Select(c => c.Split('+', StringSplitOptions.RemoveEmptyEntries).ToList()).ToList();

    private static bool SlotTakes(string slot, string specKey) =>
        slot == AnyHealer ? RoleOf(specKey) == LfgRole.Healer
        : slot == AnyDps ? RoleOf(specKey) is { } r && r != LfgRole.Healer
        : string.Equals(slot, specKey, StringComparison.OrdinalIgnoreCase);

    // whether one of these compositions is exactly these other players (in any order)
    public static bool Wants(IEnumerable<List<string>> comps, IReadOnlyList<string> others) => comps.Any(comp =>
    {
        if (comp.Count != others.Count) return false;
        return comp.Count switch
        {
            1 => SlotTakes(comp[0], others[0]),
            2 => (SlotTakes(comp[0], others[0]) && SlotTakes(comp[1], others[1])) || (SlotTakes(comp[0], others[1]) && SlotTakes(comp[1], others[0])),
            _ => false,
        };
    });
}
