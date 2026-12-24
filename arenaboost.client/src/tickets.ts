import type { ServiceKind } from "./clients/ArenaBoost";

export const kindLabel: Record<ServiceKind, string> = {
  Hourly: "Hourly",
  GuaranteedRating: "Guaranteed rating",
  Pilot: "Pilot",
  Title: "Road to title",
  VodReview: "VOD review",
  Custom: "Custom service",
};

// kinds that can no longer be ordered or put on sale; old tickets of these kinds still show
export const retiredKinds: ServiceKind[] = ["GuaranteedRating", "Pilot", "Title"];

type Sold = { hours?: number | null; currentRating?: number; targetRating?: number; isPilot?: boolean; isCustom?: boolean; guaranteedHours?: number | null };

// what describeTicket's answer is called in a ticket's details
export const describeLabel = (t: Sold) => (t.hours ? "Hours" : t.isCustom || t.isPilot || !t.targetRating ? "Type" : "Rating");

// "Reached within 5 hours of play, or a full refund"; null without a time guarantee
export const timeGuarantee = (hours: number | null | undefined) =>
  hours ? `Reached within ${hours} hour${hours === 1 ? "" : "s"} of play, or a full refund` : null;

// "3 hours, 1800 rating", "custom service", and for older tickets "1500 → 1800" or the title they were for
export function describeTicket(t: Sold): string {
  if (t.isCustom) return "custom service";
  if (t.isPilot) return "Title pilot";
  // the rating the customer gave, which sets the hourly price
  if (t.hours) return `${t.hours} hour${t.hours === 1 ? "" : "s"}${t.currentRating ? `, ${t.currentRating} rating` : ""}`;
  // only guaranteed-rating tickets have a target; the rest are played until the title is earned
  if (!t.targetRating) return "alongside our coaches until the title is earned";
  return `${t.currentRating} → ${t.targetRating}`;
}

// "Dec 24, 2026, 5:00 AM"
export const formatDate = (d: string | null | undefined) =>
  d ? new Date(d).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" }) : "";

export const formatDay = (d: string | null | undefined) => (d ? new Date(d).toLocaleDateString(undefined, { dateStyle: "medium" }) : "");

// to the second, for records an admin may send to a bank
export const formatExact = (d: string | null | undefined) =>
  d ? new Date(d).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "medium" }) : "";

// "45 min", "1 h" or "1 h 30 min"
export function formatMinutes(m: number) {
  const h = Math.floor(m / 60);
  return h ? `${h} h${m % 60 ? ` ${m % 60} min` : ""}` : `${m} min`;
}
