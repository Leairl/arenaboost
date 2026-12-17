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

    public static readonly IReadOnlyList<LfgComp> Comps =
    [
        new("2-healer-dps", LfgBracket.TwoVsTwo, "Healer + DPS", [LfgSlot.Healer, LfgSlot.Dps]),
        new("2-dps-dps", LfgBracket.TwoVsTwo, "Double DPS", [LfgSlot.Dps, LfgSlot.Dps]),
        new("3-healer-melee-ranged", LfgBracket.ThreeVsThree, "Healer + melee + caster", [LfgSlot.Healer, LfgSlot.Melee, LfgSlot.Ranged]),
        new("3-healer-melee-melee", LfgBracket.ThreeVsThree, "Healer + double melee", [LfgSlot.Healer, LfgSlot.Melee, LfgSlot.Melee]),
        new("3-healer-ranged-ranged", LfgBracket.ThreeVsThree, "Healer + double caster", [LfgSlot.Healer, LfgSlot.Ranged, LfgSlot.Ranged]),
        new("3-dps-dps-dps", LfgBracket.ThreeVsThree, "Triple DPS", [LfgSlot.Dps, LfgSlot.Dps, LfgSlot.Dps]),
    ];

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

    // the comps a player with this role can be part of in this bracket
    public static IEnumerable<LfgComp> For(LfgBracket bracket, LfgRole role) =>
        Comps.Where(c => c.Bracket == bracket && c.Slots.Any(s => Fits(s, role)));
}
