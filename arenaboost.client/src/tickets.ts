import type { ServiceKind } from "./clients/ArenaBoost";

export const kindLabel: Record<ServiceKind, string> = {
  Hourly: "Hourly",
  GuaranteedRating: "Guaranteed rating",
  Pilot: "Pilot",
};

// "3 hours", "1500 → 1800" or "Title pilot"
export function describeTicket(t: { hours?: number | null; currentRating?: number; targetRating?: number; isPilot?: boolean }): string {
  if (t.isPilot) return "Title pilot";
  if (t.hours) return `${t.hours} hour${t.hours === 1 ? "" : "s"}`;
  return `${t.currentRating} → ${t.targetRating}`;
}

export const formatDate = (d: string | null | undefined) => (d ? new Date(d).toLocaleString() : "");

// "45 min", "1 h" or "1 h 30 min"
export function formatMinutes(m: number) {
  const h = Math.floor(m / 60);
  return h ? `${h} h${m % 60 ? ` ${m % 60} min` : ""}` : `${m} min`;
}
