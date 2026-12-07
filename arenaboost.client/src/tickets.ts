import type { ServiceKind } from "./clients/ArenaBoost";

export const kindLabel: Record<ServiceKind, string> = {
  Hourly: "Hourly",
  GuaranteedRating: "Guaranteed rating",
};

// "3 hours" or "1500 → 1800"
export function describeTicket(t: { hours?: number | null; currentRating?: number; targetRating?: number }): string {
  if (t.hours) return `${t.hours} hour${t.hours === 1 ? "" : "s"}`;
  return `${t.currentRating} → ${t.targetRating}`;
}

export const formatDate = (d: string | null | undefined) => (d ? new Date(d).toLocaleString() : "");
