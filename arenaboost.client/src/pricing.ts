import type { RatingBracket } from "./clients/ArenaBoost";

// what a guaranteed-rating climb costs: each bracket charges its own rate for the points of the climb inside it.
// Mirrors RatingPricing.Price on the server, which sets the real price.
export function ratingPrice(brackets: RatingBracket[] | undefined, from: number, to: number) {
  const total = (brackets ?? []).reduce((sum, b) =>
    sum + Math.max(0, Math.min(to, b.to ?? 0) - Math.max(from, b.from ?? 0)) * (b.pricePerPoint ?? 0), 0);
  return Math.round(total * 100) / 100;
}

// the arena ratings players aim for; offered as one-click targets
export const RATING_MILESTONES = [
  { rating: 1800, name: "Rival I" },
  { rating: 2100, name: "Duelist" },
  { rating: 2300, name: "Elite" },
];

// where a climb can start and end: the edges of the price brackets, such as 0, 1400, 1600 … 2300
export function ratingEdges(brackets: RatingBracket[] | undefined) {
  const list = brackets ?? [];
  return list.length ? [...list.map((b) => b.from ?? 0), list[list.length - 1].to ?? 0] : [];
}

// the time guarantee on a climb, in hours of play: only climbs from the bottom of the service can have one.
// Mirrors RatingPricing.GuaranteedHours on the server.
export const guaranteedHours = (brackets: RatingBracket[] | undefined, from: number, to: number) =>
  (brackets?.[0]?.from ?? 0) === from ? brackets?.find((b) => b.to === to)?.guaranteedHours ?? null : null;

// a climb moved onto the edges: each end goes to the nearest edge, and the target stays above the start
export function snapClimb(brackets: RatingBracket[] | undefined, from: number, to: number): [number, number] {
  const edges = ratingEdges(brackets);
  if (edges.length < 2) return [from, to];
  const nearest = (rating: number) =>
    edges.reduce((best, e, i) => (Math.abs(e - rating) < Math.abs(edges[best] - rating) ? i : best), 0);
  const lo = Math.min(nearest(from), edges.length - 2);
  const hi = Math.max(nearest(to), lo + 1);
  return [edges[lo], edges[hi]];
}
