import type { ServiceKind } from "./clients/ArenaBoost";

export const kindLabel: Record<ServiceKind, string> = {
  Hourly: "Hourly",
  GuaranteedRating: "Guaranteed rating",
  Pilot: "Pilot",
  Title: "Road to title",
  VodReview: "VOD review",
};

type Sold = { hours?: number | null; currentRating?: number; targetRating?: number; isPilot?: boolean; guaranteedHours?: number | null };

// what describeTicket's answer is called in a ticket's details
export const describeLabel = (t: Sold) => (t.hours ? "Hours" : t.isPilot || !t.targetRating ? "Type" : "Rating");

// "Reached within 5 hours of play, or a full refund"; null without a time guarantee
export const timeGuarantee = (hours: number | null | undefined) =>
  hours ? `Reached within ${hours} hour${hours === 1 ? "" : "s"} of play, or a full refund` : null;

// "3 hours", "1500 → 1800", "Title pilot" or "until you earn the title"
export function describeTicket(t: Sold): string {
  if (t.isPilot) return "Title pilot";
  if (t.hours) return `${t.hours} hour${t.hours === 1 ? "" : "s"}`;
  // only guaranteed-rating tickets have a target; the rest are played until the title is earned
  if (!t.targetRating) return "alongside our coaches until the title is earned";
  return `${t.currentRating} → ${t.targetRating}`;
}

export const formatDate = (d: string | null | undefined) => (d ? new Date(d).toLocaleString() : "");

// "45 min", "1 h" or "1 h 30 min"
export function formatMinutes(m: number) {
  const h = Math.floor(m / 60);
  return h ? `${h} h${m % 60 ? ` ${m % 60} min` : ""}` : `${m} min`;
}
