import { useEffect, useState } from "react";
import type { PayoutsDto } from "../clients/ArenaBoost";
import { payoutClient } from "../api";

// whether Stripe can pay the signed-in coach or advertiser. Null while loading, when they can't see earnings, or if
// it fails: the pages that use it work without it, and the server checks again anyway
export function useMyPayouts(enabled: boolean) {
  const [payouts, setPayouts] = useState<PayoutsDto | null>(null);
  useEffect(() => {
    if (enabled) payoutClient.mine().then(setPayouts).catch(() => setPayouts(null));
  }, [enabled]);
  return payouts;
}
