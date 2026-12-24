import { useCallback, useEffect, useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router";
import { Badge, Button, Callout, Flex, Text } from "@radix-ui/themes";
import type { MatchmakingDto } from "../../clients/ArenaBoost";
import { errorMessage, formatPrice, matchmakingClient } from "../../api";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import { useMatchmakingPrice } from "../../matchmaking";
import { ASIDE, COLUMNS, PANEL } from "../../components/bookingPanel";
import { SecurePayment, SummaryLine, SummaryService, Total } from "../../components/bookingForm";
import PolicyConsent from "../../components/PolicyConsent";
import { NO_CONSENT } from "../../consent";
import BookingPage from "../../components/BookingPage";
import { MATCHMAKING_LOOK } from "../../serviceLook";
import { RequestForms, RequestList } from "./MatchmakingRequests";

const HEADING = "pb-4 text-base font-semibold text-white";

// everything a subscription covers, and how to use it
const included = [
  { title: "Arena partners", text: "Introductions to partners at your skill level, picked from our player directory." },
  { title: "Session scheduling", text: "Our staff arrange the session with you and your partners on Discord." },
  { title: "Monthly VOD review", text: "Send a recording of your games, and go through it with one of our pros on a live Discord call. One call is included each month." },
  { title: "Region", text: "North American (NA) World of Warcraft accounts only." },
  { title: "Getting started", text: "Once you subscribe, send your requests from this page. Replies come here and by email." },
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
    <BookingPage look={MATCHMAKING_LOOK} title="Matchmaking"
      subtitle="Arena partners from our player directory, sessions set up for you and a live VOD review with a pro every month.">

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

      {/* one panel, like the order page: what's included or the request forms, beside the subscription */}
      <div className={PANEL}>
        <div className={COLUMNS}>
          <div className="min-w-0 p-5 sm:p-8 lg:p-7">
            {member && data ? (
              <RequestForms data={data} onChange={setData} />
            ) : (
              <>
                <h2 className={HEADING}>What's included</h2>
                <dl>
                  {included.map((s) => (
                    <div key={s.title} className="grid gap-x-6 gap-y-1.5 border-t border-white/10 py-5 sm:grid-cols-[10rem_minmax(0,1fr)]">
                      <dt className="text-sm font-medium leading-6 text-white">{s.title}</dt>
                      <dd className="text-sm leading-6 text-white/65 text-pretty">{s.text}</dd>
                    </div>
                  ))}
                </dl>
              </>
            )}
            {(member || !!data?.requests?.length) && (
              <>
                <h2 className={`pt-7 ${HEADING}`}>Your requests</h2>
                <RequestList requests={data?.requests ?? []} onChange={setData} />
              </>
            )}
          </div>

          <div className={ASIDE}>
            <div className="flex flex-col gap-5">
              <div className="flex items-center justify-between gap-3">
                <h2 className="text-base font-semibold text-white">{member ? "Your subscription" : "Order summary"}</h2>
                {data?.member && !data.exempt && <Badge color="green">Active</Badge>}
                {data?.exempt && <Badge color="blue">Staff</Badge>}
              </div>
              <SummaryService look={MATCHMAKING_LOOK} name="Matchmaking" />
              {/* no price to show when it isn't on sale */}
              {(price > 0 || member) && (
                <>
                  <dl className="flex flex-col gap-2.5 text-sm tabular-nums">
                    {price > 0 && <SummaryLine label="Monthly subscription" value={formatPrice(price)} />}
                    {!member && <SummaryLine label="Renews monthly" value="Cancel any time" />}
                    {member && !data?.exempt && !data?.cancelAtPeriodEnd && (
                      <>
                        <SummaryLine label="Renews on" value={formatDay(data?.currentPeriodEnd)} />
                        <SummaryLine label="VOD reviews left this month" value={String(data?.vodReviewsLeft ?? 0)} />
                      </>
                    )}
                  </dl>
                  {price > 0 && <Total label="Per month (USD)" amount={price} />}
                </>
              )}
              <SubscriptionAction signedIn={signedIn} canUse={canUse} price={price} data={data} onChange={setData} />
            </div>
          </div>
        </div>
      </div>
    </BookingPage>
  );
}

const formatDay = (d?: string | null) => (d ? new Date(d).toLocaleDateString() : "");

function SubscriptionAction({ signedIn, canUse, price, data, onChange }: {
  signedIn: boolean;
  canUse: boolean;
  price: number;
  data: MatchmakingDto | null;
  onChange: (d: MatchmakingDto) => void;
}) {
  const [busy, setBusy] = useState(false);
  const [consent, setConsent] = useState(NO_CONSENT);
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

  // a payment failed: Stripe may try the card again until this is cancelled
  const unpaid = data?.status === "past_due" || data?.status === "unpaid" || data?.status === "incomplete";
  const cancelUnpaid = (
    <Button size="3" variant="soft" color="gray" disabled={busy} onClick={() => {
      if (confirm("Cancel your subscription? It ends now, and we won't try your card again."))
        run(async () => onChange(await matchmakingClient.cancelSubscription()));
    }}>Cancel subscription</Button>
  );

  let body: ReactNode;
  if (!signedIn) {
    body = (
      <Flex direction="column" gap="3">
        <Button asChild size="3"><Link to="/signin?next=%2Fmatchmaking">Sign in to subscribe</Link></Button>
        <p className="text-center text-sm text-white/70">New here? <Link to="/signup" className="underline">Create an account</Link> first.</p>
        <SecurePayment />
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
      <Flex direction="column" gap="4">
        {data.cancelAtPeriodEnd && (
          <Text size="2" className="text-white/80">Your subscription ends on <strong>{until}</strong>. Everything stays on until then.</Text>
        )}
        {data.cancelAtPeriodEnd ? (
          <Button size="3" disabled={busy}
            onClick={() => run(async () => onChange(await matchmakingClient.resumeSubscription()))}>Keep my subscription</Button>
        ) : (
          <Button size="3" variant="soft" color="gray" disabled={busy} onClick={() => {
            if (confirm(`Cancel your subscription? You keep it until ${until}, and you won't be charged again.`))
              run(async () => onChange(await matchmakingClient.cancelSubscription()));
          }}>Cancel subscription</Button>
        )}
      </Flex>
    );
  } else if (price <= 0) {
    body = (
      <Flex direction="column" gap="4">
        <Text size="2" color="gray">Matchmaking isn't on sale right now.</Text>
        {unpaid && cancelUnpaid}
      </Flex>
    );
  } else {
    body = (
      <Flex direction="column" gap="4">
        {unpaid && (
          <Callout.Root color="amber"><Callout.Text>
            Your last payment didn't go through. To keep Matchmaking, start again below: it replaces your old subscription, so
            you only ever pay for one.
          </Callout.Text></Callout.Root>
        )}
        <PolicyConsent value={consent} onChange={setConsent} monthlyPrice={price} naOnly />
        <Button size="3" disabled={busy || !consent.policy || !consent.refunds} onClick={() => run(async () => {
          const checkout = await matchmakingClient.subscribe(consent.policy, consent.refunds);
          window.location.assign(checkout.url!);
        })}>{busy ? "Opening payment…" : "Continue to payment"}</Button>
        <SecurePayment />
        {unpaid && cancelUnpaid}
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
