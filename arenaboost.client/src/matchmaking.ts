import { useEffect, useState } from "react";
import type { ArenaBracket, MatchmakingKind, MatchmakingRequestDto, MatchmakingStatus } from "./clients/ArenaBoost";
import { matchmakingClient } from "./api";

// Matchmaking: the monthly subscription listed with the services

// what the subscription includes; shown wherever it's offered
export const MATCHMAKING_PERKS = [
  "Introductions to arena partners at your skill level",
  "Session scheduling handled by our staff",
  "One live VOD review with a pro every month",
];

const bracketLabel: Record<ArenaBracket, string> = { TwoVsTwo: "2v2", ThreeVsThree: "3v3" };

// "Partners", or "Partners · 3v3" on older requests, which had a bracket
export const requestTitle = (r: MatchmakingRequestDto) =>
  matchmakingKindLabel[r.kind!] + (r.bracket ? ` · ${bracketLabel[r.bracket]}` : "");

export const matchmakingStatusLabel: Record<MatchmakingStatus, string> = { Open: "Waiting", InProgress: "In progress", Done: "Done", Cancelled: "Cancelled" };
export const matchmakingStatusColor: Record<MatchmakingStatus, "amber" | "blue" | "green" | "gray"> = { Open: "amber", InProgress: "blue", Done: "green", Cancelled: "gray" };
const matchmakingKindLabel: Record<MatchmakingKind, string> = { Session: "Partners", VodReview: "VOD review" };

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
