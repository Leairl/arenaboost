import { useState } from "react";
import { Badge, Button, Callout, Flex, Text } from "@radix-ui/themes";
import type { LfgMeDto } from "../../clients/ArenaBoost";
import { errorMessage, formatPrice, lfgClient } from "../../api";
import { Section } from "../../components/TicketParts";
import { MATCHMAKING_PERKS } from "../../lfg";

export function MatchmakingPerks() {
  return (
    <ul className="flex flex-col gap-1.5">
      {MATCHMAKING_PERKS.map((p) => (
        <li key={p} className="flex gap-2 text-sm text-white/80">
          <span className="text-emerald-400" aria-hidden="true">✓</span>
          {p}
        </li>
      ))}
    </ul>
  );
}

// the Matchmaking membership: a monthly Stripe subscription. Browsing the board and posting characters stay free.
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
  const badge = sub.active ? <Badge color="green">Member</Badge> : sub.exempt ? <Badge color="blue">Admin</Badge> : undefined;

  return (
    <Section title="Matchmaking membership" action={badge}>
      <Flex direction="column" gap="3">
        {sub.exempt && !sub.active ? (
          <Text size="2" color="gray">Admins have every Matchmaking feature without a membership.</Text>
        ) : sub.active ? (
          <>
            <Text size="2">
              {sub.cancelAtPeriodEnd
                ? <>Your membership ends on <strong>{until}</strong>. Everything stays on until then.</>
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
              <strong>{formatPrice(sub.monthlyPrice)} a month</strong>, cancel any time. Browsing the board and posting your
              characters stay free.
            </Text>
            <MatchmakingPerks />
            {sub.status === "past_due" && <Callout.Root color="amber"><Callout.Text>Your last payment didn't go through. Update your card to keep your membership.</Callout.Text></Callout.Root>}
            <Button className="self-start" disabled={busy} onClick={subscribe}>{busy ? "Opening payment…" : "Become a member"}</Button>
          </>
        )}
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </Section>
  );
}
