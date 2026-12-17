import { useEffect, useState } from "react";
import type { LfgBracket, LfgCatalogDto, LfgCharacterDto, LfgRole, MatchmakingKind, MatchmakingStatus } from "./clients/ArenaBoost";
import { lfgClient } from "./api";

export const bracketLabel: Record<LfgBracket, string> = { TwoVsTwo: "2v2", ThreeVsThree: "3v3" };
export const roleLabel: Record<LfgRole, string> = { Healer: "Healer", Melee: "Melee", Ranged: "Caster / ranged", Tank: "Tank" };
export const roleColor: Record<LfgRole, "green" | "red" | "blue" | "gray"> = { Healer: "green", Melee: "red", Ranged: "blue", Tank: "gray" };
export const regionLabel = (r?: string) => (r ?? "").toUpperCase();

// the class and spec list from the server, loaded once per page load
let catalogPromise: Promise<LfgCatalogDto> | null = null;
export function useLfgCatalog(): LfgCatalogDto | null {
  const [catalog, setCatalog] = useState<LfgCatalogDto | null>(null);
  useEffect(() => {
    catalogPromise ??= lfgClient.catalog();
    let live = true;
    catalogPromise.then((c) => { if (live) setCatalog(c); }).catch(() => { catalogPromise = null; });
    return () => { live = false; };
  }, []);
  return catalog;
}

export const classColor = (catalog: LfgCatalogDto | null, className?: string) =>
  catalog?.classes?.find((c) => c.name === className)?.color ?? "#E6ECF5";

// "3 hours ago"
export function timeAgo(iso?: string | null): string {
  if (!iso) return "never";
  const s = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  if (s < 60) return "just now";
  const units: [number, string][] = [[86400, "day"], [3600, "hour"], [60, "minute"]];
  for (const [size, name] of units) {
    if (s >= size) {
      const n = Math.floor(s / size);
      return `${n} ${name}${n === 1 ? "" : "s"} ago`;
    }
  }
  return "just now";
}

// the highest rating a character has shown in a bracket: this season's, or the best it ever reached
export const bestFor = (c: LfgCharacterDto | undefined, bracket: LfgBracket) =>
  Math.max(bracket === "TwoVsTwo" ? (c?.rating2v2 ?? 0) : (c?.rating3v3 ?? 0), bracket === "TwoVsTwo" ? (c?.best2v2 ?? 0) : (c?.best3v3 ?? 0));

// a spec as partner lists name it, "Priest:Discipline" → "Discipline Priest"
export const specLabel = (key: string) => {
  const [cls, spec] = key.split(":");
  return spec ? `${spec} ${cls}` : key;
};

export const ANY_HEALER = "any-healer";
export const ANY_DPS = "any-dps";
export type SlotKind = "healer" | "dps";

// a composition slot as people read it: "Any healer", "Discipline Priest"
export const slotLabel = (slot: string) => slot === ANY_HEALER ? "Any healer" : slot === ANY_DPS ? "Any DPS" : specLabel(slot);
export const compLabel = (comp: string[]) => comp.map(slotLabel).join(" + ");

// the players a poster lists beside them, as the server checks it (every group has exactly one healer):
// 2v2: a healer lists a DPS, a DPS a healer; 3v3: a healer lists two DPS, a DPS a healer and a DPS
export function slotsFor(bracket: LfgBracket, role: LfgRole | undefined): SlotKind[] {
  if (!role) return [];
  const healer = role === "Healer";
  if (bracket === "TwoVsTwo") return healer ? ["dps"] : ["healer"];
  return healer ? ["dps", "dps"] : ["healer", "dps"];
}

export const slotKind = (catalog: LfgCatalogDto | null, slot: string): SlotKind => {
  if (slot === ANY_HEALER) return "healer";
  if (slot === ANY_DPS) return "dps";
  const [cls, spec] = slot.split(":");
  const role = catalog?.classes?.find((c) => c.name === cls)?.specs?.find((s) => s.name === spec)?.role;
  return role === "Healer" ? "healer" : "dps";
};

// whether a composition has the shape this role needs in this bracket
export function fitsShape(catalog: LfgCatalogDto | null, comp: string[], bracket: LfgBracket, role: LfgRole | undefined) {
  const want = slotsFor(bracket, role);
  const kinds = comp.map((s) => slotKind(catalog, s));
  return want.length === kinds.length && (["healer", "dps"] as SlotKind[]).every((k) => want.filter((w) => w === k).length === kinds.filter((x) => x === k).length);
}

// the specs of one kind, grouped by class, for the slot pickers; keys are built the same way the server builds them
export function specsOfKind(catalog: LfgCatalogDto | null, kind: SlotKind) {
  return (catalog?.classes ?? [])
    .map((c) => ({
      className: c.name!,
      specs: (c.specs ?? []).filter((s) => (s.role === "Healer") === (kind === "healer"))
        .map((s) => ({ key: `${c.name}:${s.name}`, spec: s.name! })),
    }))
    .filter((c) => c.specs.length > 0);
}

// Matchmaking (the monthly membership)
// what the Matchmaking membership includes; shown wherever it's offered
export const MATCHMAKING_PERKS = [
  "Queue with our directory of players, matched on composition and rating",
  "Ask us for partners any time and we set up the session for you",
  "One VOD review from one of our pros every month",
];
export const matchmakingStatusLabel: Record<MatchmakingStatus, string> = { Open: "Waiting", InProgress: "In progress", Done: "Done", Cancelled: "Cancelled" };
export const matchmakingStatusColor: Record<MatchmakingStatus, "amber" | "blue" | "green" | "gray"> = { Open: "amber", InProgress: "blue", Done: "green", Cancelled: "gray" };
export const matchmakingKindLabel: Record<MatchmakingKind, string> = { Session: "Partners", VodReview: "VOD review" };
