import { useEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router";
import { Badge, Button, Callout, Flex, Text } from "@radix-ui/themes";
import type { PayoutsDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, payoutClient } from "../api";
import PageHeader from "../components/PageHeader";
import Paginator from "../components/Paginator";
import { Section } from "../components/TicketParts";
import { usePage } from "../hooks/usePage";
import { payoutRoleLabel, payoutStatusColor, payoutStatusLabel } from "../payouts";
import { formatDate } from "../tickets";

const RECHECKS = 3;

// a coach's or advertiser's Stripe account and what they've been paid. Stripe sends people back here:
// ?setup=done after the form, ?setup=refresh when its link had expired and they need a new one
export default function Payouts() {
  const [params, setParams] = useSearchParams();
  const setup = params.get("setup");
  const [data, setData] = useState<PayoutsDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<"setup" | "dashboard" | null>(setup === "refresh" ? "setup" : null);
  const [checking, setChecking] = useState(setup === "done");
  // asks for one new link, even when React runs the effect twice in development
  const resumed = useRef(false);

  async function openSetup() {
    setError(null);
    setBusy("setup");
    try {
      window.location.assign((await payoutClient.setupLink()).url!);
    } catch (e) {
      setError(errorMessage(e));
      setBusy(null);
    }
  }

  useEffect(() => {
    if (setup === "done") return;
    payoutClient.mine().then(setData).catch((e) => setError(errorMessage(e)));
  }, [setup]);

  useEffect(() => {
    if (setup !== "refresh" || resumed.current) return;
    resumed.current = true;
    payoutClient.setupLink().then((l) => window.location.replace(l.url!)).catch((e) => {
      setError(errorMessage(e));
      setBusy(null);
      // so reloading the page doesn't send them off again
      setParams({}, { replace: true });
    });
  }, [setup, setParams]);

  // back from the form: Stripe can take a few seconds to approve the account
  useEffect(() => {
    if (setup !== "done") return;
    let live = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const check = (left: number) => payoutClient.refresh().then((d) => {
      if (!live) return;
      setData(d);
      if (d.setup !== "Ready" && left > 0) timer = setTimeout(() => check(left - 1), 4000);
      else setChecking(false);
    }).catch((e) => {
      if (!live) return;
      setError(errorMessage(e));
      setChecking(false);
      payoutClient.mine().then((d) => { if (live) setData(d); }).catch(() => {});
    });
    check(RECHECKS);
    return () => { live = false; clearTimeout(timer); };
  }, [setup]);

  async function openDashboard() {
    setError(null);
    setBusy("dashboard");
    // opened before the request, or the browser blocks it as a pop-up
    const tab = window.open("", "_blank");
    try {
      const { url } = await payoutClient.dashboardLink();
      if (tab) {
        tab.opener = null;
        tab.location.replace(url!);
      } else window.location.assign(url!);
    } catch (e) {
      tab?.close();
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  return (
    <Flex direction="column" gap="4" className="max-w-3xl">
      <PageHeader eyebrow="Payouts" title="Getting paid"
        subtitle="We pay you through Stripe when an admin completes a ticket you worked on or referred." />
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {busy === "setup" && <Text color="gray">Opening Stripe…</Text>}
      {!data && !error && busy !== "setup" && <Text color="gray">{checking ? "Checking with Stripe…" : "Loading…"}</Text>}

      {data && !data.enabled && (
        <Callout.Root color="gray"><Callout.Text>Payouts through Stripe aren't turned on yet.</Callout.Text></Callout.Root>
      )}
      {data?.enabled && <SetupPanel data={data} checking={checking} busy={busy} onSetup={openSetup} onDashboard={openDashboard} />}
      {data && (data.enabled || !!data.payouts?.length) && <PayoutList data={data} />}
    </Flex>
  );
}

function SetupPanel({ data, checking, busy, onSetup, onDashboard }: {
  data: PayoutsDto;
  checking: boolean;
  busy: "setup" | "dashboard" | null;
  onSetup: () => void;
  onDashboard: () => void;
}) {
  const ready = data.setup === "Ready";
  const started = data.setup === "Incomplete";
  return (
    <Section title="Your Stripe account" action={
      <Badge color={ready ? "green" : "amber"}>
        {ready ? "Ready" : checking ? "Checking…" : data.inReview ? "Stripe is checking" : started ? "Not finished" : "Not set up"}
      </Badge>}>
      <Text as="p" size="2" color="gray" className="max-w-xl text-pretty">
        {ready ? "You're all set. Stripe sends what you earn to your bank account. Open your Stripe dashboard to see your balance and bank transfers, or to change your bank account."
          : checking ? "Checking your account with Stripe. This takes a few seconds."
          : data.inReview ? "Stripe has your details and is checking them. This page updates once it's done. If Stripe needs anything else, you can add it below."
          : started ? "Stripe still needs a few details before we can pay you. You can carry on where you stopped."
          : "Stripe asks for your name, date of birth, address and a US bank account. It takes a few minutes. Your bank details stay with Stripe; we never see them."}
      </Text>
      {!ready && !checking && data.requiredToClaim && (
        <Text as="p" size="2" color="amber" mt="2">You can request tickets once this is finished.</Text>
      )}
      {!checking && (
        <Flex gap="3" mt="4" wrap="wrap">
          {!ready && (
            <Button disabled={busy !== null} variant={data.inReview ? "soft" : "solid"} onClick={onSetup}>
              {started ? "Continue setup" : "Set up payouts with Stripe"}
            </Button>
          )}
          {(ready || data.inReview) && (
            <Button disabled={busy !== null} variant={ready ? "solid" : "soft"} onClick={onDashboard}>
              {busy === "dashboard" ? "Opening…" : "Open Stripe dashboard"}
            </Button>
          )}
        </Flex>
      )}
    </Section>
  );
}

function PayoutList({ data }: { data: PayoutsDto }) {
  const pager = usePage(data.payouts);
  return (
    <Section title="Your payouts">
      {!data.payouts?.length && (
        <Text size="2" color="gray">No payouts yet. They show up here when a ticket is completed.</Text>
      )}
      {!!data.payouts?.length && (
        <>
          <div className="divide-y divide-white/10">
            {pager.slice.map((p) => (
              <Flex key={`${p.reference}-${p.role}-${p.createdAt}`} justify="between" align="start" gap="3" py="3">
                <div className="min-w-0">
                  <Text as="div" size="2" weight="bold">{p.serviceName}</Text>
                  <Text as="div" size="1" color="gray">
                    <span className="font-mono">{p.reference}</span> · {p.role && payoutRoleLabel[p.role]} · {formatDate(p.paidAt ?? p.createdAt)}
                  </Text>
                </div>
                <Flex direction="column" align="end" gap="1" flexShrink="0">
                  <Text size="2" weight="bold" className="tabular-nums">{formatPrice(p.amount)}</Text>
                  {p.status && <Badge color={payoutStatusColor[p.status]}>{payoutStatusLabel[p.status]}</Badge>}
                </Flex>
              </Flex>
            ))}
          </div>
          <Paginator page={pager.page} pageSize={pager.pageSize} total={pager.total} onChange={pager.setPage} />
          <Text as="p" size="1" color="gray" mt="2">
            Paid means it's in your Stripe balance. Stripe then sends it to your bank account.
            {data.setup !== "Ready" && data.enabled && " Waiting payouts are sent once your Stripe account is ready."}
          </Text>
        </>
      )}
    </Section>
  );
}
