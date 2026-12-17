import { useEffect, useState } from "react";
import type { LfgBracket, LfgCatalogDto, LfgCharacterDto, LfgRole } from "./clients/ArenaBoost";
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

export const compLabel = (catalog: LfgCatalogDto | null, key: string) =>
  catalog?.comps?.find((c) => c.key === key)?.label ?? key;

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
