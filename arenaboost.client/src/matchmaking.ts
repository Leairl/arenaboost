import { useEffect, useState } from "react";
import type { ArenaBracket, MatchmakingKind, MatchmakingStatus } from "./clients/ArenaBoost";
import { matchmakingClient } from "./api";

// Matchmaking: the monthly subscription listed with the services

// what the subscription includes; shown wherever it's offered
export const MATCHMAKING_PERKS = [
  "Partners from our player directory, matched to your skill level",
  "Ask for partners any time and we set up the session for you",
  "One VOD review from one of our pros every month",
];

export const bracketLabel: Record<ArenaBracket, string> = { TwoVsTwo: "2v2", ThreeVsThree: "3v3" };
export const matchmakingStatusLabel: Record<MatchmakingStatus, string> = { Open: "Waiting", InProgress: "In progress", Done: "Done", Cancelled: "Cancelled" };
export const matchmakingStatusColor: Record<MatchmakingStatus, "amber" | "blue" | "green" | "gray"> = { Open: "amber", InProgress: "blue", Done: "green", Cancelled: "gray" };
export const matchmakingKindLabel: Record<MatchmakingKind, string> = { Session: "Partners", VodReview: "VOD review" };

// the monthly price for the services list, 0 when it isn't on sale; null while loading or when it fails
export function useMatchmakingPrice(): number | null {
  const [price, setPrice] = useState<number | null>(null);
  useEffect(() => {
    let live = true;
    matchmakingClient.offer().then((o) => { if (live) setPrice(o.monthlyPrice ?? 0); }).catch(() => { if (live) setPrice(null); });
    return () => { live = false; };
  }, []);
  return price;
}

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
