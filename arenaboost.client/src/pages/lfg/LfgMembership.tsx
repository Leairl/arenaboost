import { useState } from "react";
import { Badge, Button, Callout, Flex, Text } from "@radix-ui/themes";
import type { LfgMeDto } from "../../clients/ArenaBoost";
import { errorMessage, formatPrice, lfgClient } from "../../api";
import { Section } from "../../components/TicketParts";

// the monthly membership the queue needs; browsing and posting stay free
export default function LfgMembership({ me, onChange }: { me: LfgMeDto; onChange: (me: LfgMeDto) => void }) {
  const sub = me.subscription;
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  if (!sub?.paywallEnabled) return null;

  async function run(action: () => Promise<void>) {
    setError(null);
    setBusy(true);
    try {
      await action();
    } catch (e) {
      setError(errorMessage(e));
      setBusy(false);
      return;
    }
    setBusy(false);
  }

  const subscribe = () => run(async () => {
    const checkout = await lfgClient.subscribe();
    window.location.assign(checkout.url!);
  });
  const until = sub.currentPeriodEnd ? new Date(sub.currentPeriodEnd).toLocaleDateString() : null;

  return (
    <Section title="Membership" action={sub.active ? <Badge color="green">Active</Badge> : sub.exempt ? <Badge color="blue">Admin</Badge> : undefined}>
      <Flex direction="column" gap="3">
        {sub.exempt && !sub.active ? (
          <Text size="2" color="gray">Admins can queue without a membership.</Text>
        ) : sub.active ? (
          <>
            <Text size="2">
              {sub.cancelAtPeriodEnd
                ? <>Your membership ends on <strong>{until}</strong>. You can queue until then.</>
                : <>Your membership renews on <strong>{until}</strong> at {formatPrice(sub.monthlyPrice)}.</>}
            </Text>
            {sub.cancelAtPeriodEnd ? (
              <Button className="self-start" variant="soft" disabled={busy}
                onClick={() => run(async () => onChange(await lfgClient.resumeSubscription()))}>Keep my membership</Button>
            ) : (
              <Button className="self-start" variant="soft" color="gray" disabled={busy} onClick={() => {
                if (confirm(`Cancel your membership? You keep it until ${until}, and you won't be charged again.`))
                  run(async () => onChange(await lfgClient.cancelSubscription()));
              }}>Cancel membership</Button>
            )}
          </>
        ) : (
          <>
            <Text size="2">
              The queue is for members: <strong>{formatPrice(sub.monthlyPrice)} a month</strong>, cancel any time. Browsing the
              board and posting your characters stay free.
            </Text>
            {sub.status === "past_due" && <Callout.Root color="amber"><Callout.Text>Your last payment didn't go through. Update your card to keep queueing.</Callout.Text></Callout.Root>}
            <Button className="self-start" disabled={busy} onClick={subscribe}>{busy ? "Opening payment…" : "Become a member"}</Button>
          </>
        )}
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </Section>
  );
}
