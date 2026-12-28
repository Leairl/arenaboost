import { useEffect, useState } from "react";
import { Button, Code, Text } from "@radix-ui/themes";

// the link a customer opens to review and pay for a ticket, for whoever sends it to them
export default function PaymentLink({ trackingCode }: { trackingCode: string }) {
  const link = `${window.location.origin}/track/${trackingCode}`;
  const [result, setResult] = useState<"copied" | "refused" | null>(null);

  useEffect(() => {
    if (result !== "copied") return;
    const timer = setTimeout(() => setResult(null), 2000);
    return () => clearTimeout(timer);
  }, [result]);

  async function copy() {
    try {
      await navigator.clipboard.writeText(link);
      setResult("copied");
    } catch {
      setResult("refused");
    }
  }

  return (
    <div className="flex min-w-0 flex-col items-start gap-3">
      <div>
        <h2 className="text-base font-semibold text-white">Payment link</h2>
        <p className="mt-1.5 text-sm leading-6 text-white/70 text-pretty">
          Send it only to your customer: anyone with the link can see the ticket.
        </p>
      </div>
      <Code size="3" className="max-w-full select-all break-all !px-3 !py-2.5">{link}</Code>
      <Button type="button" size="3" onClick={copy}>{result === "copied" ? "Copied" : "Copy link"}</Button>
      {result === "refused" && (
        <Text size="2" color="amber" role="alert">Your browser didn't allow copying. Select the link above and copy it.</Text>
      )}
    </div>
  );
}
