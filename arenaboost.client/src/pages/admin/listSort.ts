import type { ServiceKind } from "../../clients/ArenaBoost";

// filtering and sorting for the admin tables; the controls are in listControls.tsx

export type KindFilter = "all" | ServiceKind;

export const matchesKind = (filter: KindFilter, kind: ServiceKind | undefined) => filter === "all" || kind === filter;

// "none" keeps the list's own order
export type PriceSort = "none" | "desc" | "asc";

// each click: highest first, then lowest first, then back to the default order
export const nextSort = (s: PriceSort): PriceSort => (s === "none" ? "desc" : s === "desc" ? "asc" : "none");

export function sortByPrice<T>(items: T[], sort: PriceSort, price: (t: T) => number | undefined): T[] {
  if (sort === "none") return items;
  const dir = sort === "desc" ? -1 : 1;
  return [...items].sort((a, b) => dir * ((price(a) ?? 0) - (price(b) ?? 0)));
}
