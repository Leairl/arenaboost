import { useCallback, useEffect, useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router";
import { Badge, Button, Callout, Card, Flex, Grid, Text } from "@radix-ui/themes";
import type { MatchmakingDto } from "../../clients/ArenaBoost";
import { errorMessage, formatPrice, matchmakingClient } from "../../api";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import { MATCHMAKING_PERKS, useMatchmakingPrice } from "../../matchmaking";
import PageHeader from "../../components/PageHeader";
import { RequestForm, RequestList } from "./MatchmakingRequests";

const steps = [
  { title: "Subscribe", text: "A monthly subscription through Stripe. Cancel any time; it stays on until the month you paid for ends." },
  { title: "Tell us what you need", text: "Your character and rating, when you play and who you're looking for. Or send a link to a VOD." },
  { title: "We set it up", text: "We pick partners from our player directory at your skill level and set up the session with you on Discord. For a VOD, one of our pros reviews it." },
];

// Matchmaking, the monthly subscription from the services list: what it is, subscribing, and the subscriber's requests
export default function Matchmaking() {
  const { user, can } = useAuth();
  const signedIn = !!user?.signedIn;
  const canUse = signedIn && can(P.matchmakingUse);
  const offerPrice = useMatchmakingPrice();
  const [search, setSearch] = useSearchParams();
  // back from Stripe after subscribing
  const subscribed = search.get("subscribed") === "1";
  const [data, setData] = useState<MatchmakingDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    if (!canUse) return;
    // returning from Stripe: confirm the payment first, so the subscription shows straight away
    (subscribed ? matchmakingClient.confirmSubscription() : matchmakingClient.mine())
      .then((d) => { setData(d); setError(null); }).catch((e) => setError(errorMessage(e)));
  }, [canUse, subscribed]);
  useEffect(load, [load]);

  const price = data?.monthlyPrice ?? offerPrice ?? 0;
  const member = !!data?.member;

  return (
    <>
      <PageHeader eyebrow="Subscription" title="Matchmaking"
        subtitle="Arena partners from our player directory, sessions set up for you, and a VOD review from one of our pros every month." />

      {subscribed && member && (
        <Callout.Root color="green" mb="5">
          <Callout.Text>
            Welcome aboard: your subscription is active. Send your first request below.{" "}
            <button className="underline" onClick={() => setSearch({}, { replace: true })}>Dismiss</button>
          </Callout.Text>
        </Callout.Root>
      )}
      {subscribed && data && !member && (
        <Callout.Root color="amber" mb="5">
          <Callout.Text>We're confirming your payment with Stripe. This can take a minute; refresh the page if it doesn't update.</Callout.Text>
        </Callout.Root>
      )}
      {error && <Callout.Root color="red" mb="5"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      <Grid columns={{ initial: "1", md: "3" }} gap="5" align="start">
        <Card size="3" className="md:col-span-2">
          {member && data ? (
            <Flex direction="column" gap="5">
              <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">New request</Text>
              <RequestForm data={data} onChange={setData} />
              <div className="border-t border-white/10 pt-5 flex flex-col gap-3">
                <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">Your requests</Text>
                <RequestList requests={data.requests ?? []} onChange={setData} />
              </div>
            </Flex>
          ) : (
            <Flex direction="column" gap="5">
              <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">How it works</Text>
              <ol className="flex flex-col gap-4">
                {steps.map((s, i) => (
                  <li key={s.title} className="flex gap-4">
                    <span className="display text-3xl leading-none w-6 shrink-0" style={{ color: "var(--accent-11)" }}>{i + 1}</span>
                    <div>
                      <Text as="div" size="3" weight="bold">{s.title}</Text>
                      <Text as="div" size="2" color="gray">{s.text}</Text>
                    </div>
                  </li>
                ))}
              </ol>
              {!!data?.requests?.length && (
                <div className="border-t border-white/10 pt-5 flex flex-col gap-3">
                  <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">Your requests</Text>
                  <RequestList requests={data.requests} onChange={setData} />
                </div>
              )}
            </Flex>
          )}
        </Card>

        <div className="panel p-6 flex flex-col gap-4 md:sticky md:top-24">
          <Flex justify="between" align="center">
            <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">Your subscription</Text>
            {data?.member && !data.exempt && <Badge color="green">Active</Badge>}
            {data?.exempt && <Badge color="blue">Staff</Badge>}
          </Flex>
          <div>
            <Text as="div" size="4" weight="bold">Matchmaking</Text>
            <Text as="div" size="2" color="gray">Monthly subscription</Text>
          </div>
          <ul className="flex flex-col gap-1.5 text-sm text-white/80">
            {MATCHMAKING_PERKS.map((p) => (
              <li key={p} className="flex gap-2"><span style={{ color: "var(--accent-11)" }}>✓</span>{p}</li>
            ))}
          </ul>
          <div className="border-t border-white/10 pt-4">
            <Text as="div" size="1" color="gray">Per month</Text>
            <Text as="div" className="display text-4xl text-white">{price > 0 ? formatPrice(price) : "—"}</Text>
          </div>
          <SubscriptionAction signedIn={signedIn} canUse={canUse} price={price} data={data} onChange={setData} />
          <ul className="flex flex-col gap-1.5 text-xs text-white/60">
            <li>✓ Secure card payment through Stripe</li>
            <li>✓ Renews monthly; cancel any time</li>
            <li>✓ Replies here and by email</li>
          </ul>
        </div>
      </Grid>
    </>
  );
}

function SubscriptionAction({ signedIn, canUse, price, data, onChange }: {
  signedIn: boolean;
  canUse: boolean;
  price: number;
  data: MatchmakingDto | null;
  onChange: (d: MatchmakingDto) => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<void>) {
    setError(null);
    setBusy(true);
    try {
      await action();
    } catch (e) {
      setError(errorMessage(e));
    }
    setBusy(false);
  }

  let body: ReactNode;
  if (!signedIn) {
    body = (
      <Flex direction="column" gap="2">
        <Button asChild size="3"><Link to="/signin?next=%2Fmatchmaking">Sign in to subscribe</Link></Button>
        <Text size="1" color="gray">New here? <Link to="/signup" className="underline">Create an account</Link> first.</Text>
      </Flex>
    );
  } else if (!canUse) {
    body = <Text size="2" color="gray">Your account can't subscribe to Matchmaking.</Text>;
  } else if (!data) {
    body = <Text size="2" color="gray">Loading…</Text>;
  } else if (data.exempt && !data.status) {
    body = <Text size="2" color="gray">Staff have everything here without a subscription.</Text>;
  } else if (data.member) {
    const until = data.currentPeriodEnd ? new Date(data.currentPeriodEnd).toLocaleDateString() : null;
    body = (
      <Flex direction="column" gap="3">
        <Text size="2">
          {data.cancelAtPeriodEnd
            ? <>Your subscription ends on <strong>{until}</strong>. Everything stays on until then.</>
            : <>Renews on <strong>{until}</strong>. VOD reviews left this month: <strong>{data.vodReviewsLeft}</strong>.</>}
        </Text>
        {data.cancelAtPeriodEnd ? (
          <Button variant="soft" disabled={busy}
            onClick={() => run(async () => onChange(await matchmakingClient.resumeSubscription()))}>Keep my subscription</Button>
        ) : (
          <Button variant="soft" color="gray" disabled={busy} onClick={() => {
            if (confirm(`Cancel your subscription? You keep it until ${until}, and you won't be charged again.`))
              run(async () => onChange(await matchmakingClient.cancelSubscription()));
          }}>Cancel subscription</Button>
        )}
      </Flex>
    );
  } else if (price <= 0) {
    body = <Text size="2" color="gray">Matchmaking isn't on sale right now.</Text>;
  } else {
    body = (
      <Flex direction="column" gap="2">
        {data.status === "past_due" && (
          <Callout.Root color="amber"><Callout.Text>Your last payment didn't go through. Update your card to keep your subscription.</Callout.Text></Callout.Root>
        )}
        <Button size="3" disabled={busy} onClick={() => run(async () => {
          const checkout = await matchmakingClient.subscribe();
          window.location.assign(checkout.url!);
        })}>{busy ? "Opening payment…" : "Subscribe"}</Button>
      </Flex>
    );
  }

  return (
    <>
      {body}
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
    </>
  );
}
