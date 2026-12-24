import { useEffect, useState } from "react";
import type { AgreementDto } from "../clients/ArenaBoost";
import { errorMessage, orderClient } from "../api";

// the coaching agreement for the order being filled in; null until it matches what's on the form right now, so
// nobody signs a text with another price. Off without a service or a valid number of hours.
export function useAgreementPreview(serviceId: number | null, hours: number, rating: number | null, characterUrl: string) {
  const key = serviceId && Number.isInteger(hours) && hours >= 1 && hours <= 50 ? JSON.stringify([serviceId, hours, rating, characterUrl.trim()]) : null;
  const [loaded, setLoaded] = useState<{ key: string; agreement: AgreementDto | null; error: string | null } | null>(null);
  useEffect(() => {
    if (!key) return;
    let live = true;
    const [id, h, currentRating, link] = JSON.parse(key) as [number, number, number | null, string];
    // wait for a pause in typing
    const timer = setTimeout(() => {
      orderClient.previewAgreement({ serviceId: id, hours: h, currentRating: currentRating ?? undefined, characterUrl: link || undefined })
        .then((agreement) => { if (live) setLoaded({ key, agreement, error: null }); })
        .catch((e) => { if (live) setLoaded({ key, agreement: null, error: errorMessage(e) }); });
    }, 300);
    return () => { live = false; clearTimeout(timer); };
  }, [key]);
  const current = key !== null && loaded?.key === key ? loaded : null;
  return { agreement: current?.agreement ?? null, error: current?.error ?? null };
}
