import type { RatingBracket } from "./clients/ArenaBoost";

// what a guaranteed-rating climb costs: each bracket charges its own rate for the points of the climb inside it.
// Mirrors RatingPricing.Price on the server, which sets the real price.
export function ratingPrice(brackets: RatingBracket[] | undefined, from: number, to: number) {
  const total = (brackets ?? []).reduce((sum, b) =>
    sum + Math.max(0, Math.min(to, b.to ?? 0) - Math.max(from, b.from ?? 0)) * (b.pricePerPoint ?? 0), 0);
  return Math.round(total * 100) / 100;
}
