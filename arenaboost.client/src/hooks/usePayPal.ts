import { useEffect, useState } from "react";
import type { PayPalConfigDto } from "../clients/ArenaBoost";
import { paymentClient } from "../api";

let config: Promise<PayPalConfigDto> | undefined;

// PayPal's settings; null while loading and while PayPal is off
export function usePayPal() {
  const [value, setValue] = useState<PayPalConfigDto | null>(null);
  useEffect(() => {
    let cancelled = false;
    config ??= paymentClient.payPalConfig();
    config.then((c) => { if (!cancelled && c.clientId) setValue(c); })
      // asked again next time; the card button works without it
      .catch(() => { config = undefined; });
    return () => { cancelled = true; };
  }, []);
  return value;
}
