import { useEffect, useRef, useState, type FormEvent } from "react";
import { useSearchParams } from "react-router";
import { Badge, Button, Callout, Flex, RadioGroup, Text, TextField } from "@radix-ui/themes";
import type { PayoutsDto, PayPalPayoutDto, PayPalPayoutWallet } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, payoutClient } from "../api";
import PageHeader from "../components/PageHeader";
import Paginator from "../components/Paginator";
import { Section } from "../components/TicketParts";
import { usePage } from "../hooks/usePage";
import { payoutRoleLabel, payoutStatusColor, payoutStatusLabel } from "../payouts";
import { formatDate } from "../tickets";

const RECHECKS = 3;

// where a coach or advertiser is paid (Stripe, and PayPal or Venmo) and what they've been paid. Stripe sends people back here:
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
        subtitle={data?.payPal?.enabled
          ? "We pay you when an admin completes a ticket you worked on or referred: through Stripe when the customer paid by card or bank, and to your PayPal or Venmo when they paid that way."
          : "We pay you through Stripe when an admin completes a ticket you worked on or referred."} />
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {busy === "setup" && <Text color="gray">Opening Stripe…</Text>}
      {!data && !error && busy !== "setup" && <Text color="gray">{checking ? "Checking with Stripe…" : "Loading…"}</Text>}

      {data && !data.enabled && (
        <Callout.Root color="gray"><Callout.Text>Payouts through Stripe aren't turned on yet.</Callout.Text></Callout.Root>
      )}
      {data?.enabled && <SetupPanel data={data} checking={checking} busy={busy} onSetup={openSetup} onDashboard={openDashboard} />}
      {data?.payPal?.enabled && <PayPalPanel payPal={data.payPal} onSaved={setData} />}
      {data && (data.enabled || data.payPal?.enabled || !!data.payouts?.length) && <PayoutList data={data} />}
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

// their PayPal or Venmo, for their part of tickets customers paid that way. The owner can keep theirs in the business
function PayPalPanel({ payPal, onSaved }: { payPal: PayPalPayoutDto; onSaved: (d: PayoutsDto) => void }) {
  const saved = payPal.keepInBusiness || !!payPal.sendTo;
  const [editing, setEditing] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function remove() {
    if (!confirm(payPal.keepInBusiness ? "Stop keeping your part in the business?" : `Remove your ${payPal.wallet}? Parts of PayPal and Venmo tickets wait until you add one again.`)) return;
    setBusy(true);
    setError(null);
    try {
      onSaved(await payoutClient.savePayPal({ keepInBusiness: false }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Section title="Your PayPal or Venmo" action={<Badge color={saved ? "green" : "amber"}>{saved ? "Ready" : "Not set up"}</Badge>}>
      <Text as="p" size="2" color="gray" className="max-w-xl text-pretty">
        For tickets the customer paid with PayPal or Venmo.{" "}
        {payPal.keepInBusiness ? "Nothing is sent to you. The money is already in the site's PayPal and goes to the business's bank account with PayPal's transfers."
          : payPal.automatic ? "Your part is sent here when an admin completes the ticket."
          : "An admin sends your part here by hand after the ticket is completed."}
      </Text>
      {editing || !saved
        ? (
          <PayPalForm payPal={payPal} onSaved={(d) => { setEditing(false); onSaved(d); }}
            onCancel={saved ? () => setEditing(false) : undefined} />
        ) : (
          <>
            <div className="mt-4 min-w-0">
              <Text as="div" size="1" color="gray">{payPal.keepInBusiness ? "Your part" : payPal.wallet}</Text>
              <Text as="div" size="3" weight="bold" className="break-all">{payPal.keepInBusiness ? "Kept in the business" : payPal.sendTo}</Text>
            </div>
            <Flex gap="3" mt="4" wrap="wrap">
              <Button variant="soft" disabled={busy} onClick={() => setEditing(true)}>Change</Button>
              <Button variant="soft" color="gray" disabled={busy} onClick={remove}>Remove</Button>
            </Flex>
            {error && <Text as="p" size="2" color="red" mt="2">{error}</Text>}
          </>
        )}
    </Section>
  );
}

const BUSINESS = "Business";

function PayPalForm({ payPal, onSaved, onCancel }: {
  payPal: PayPalPayoutDto;
  onSaved: (d: PayoutsDto) => void;
  onCancel?: () => void;
}) {
  const [choice, setChoice] = useState<string>(payPal.keepInBusiness ? BUSINESS : payPal.wallet ?? "PayPal");
  const [sendTo, setSendTo] = useState("");
  const [again, setAgain] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const business = choice === BUSINESS;
  const what = choice === "Venmo" ? "Venmo phone number or @username" : "PayPal email";

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    const to = sendTo.trim();
    if (!business && to.toLowerCase() !== again.trim().toLowerCase()) {
      setError("The two don't match. Check them and try again.");
      return;
    }
    setBusy(true);
    try {
      onSaved(await payoutClient.savePayPal(business
        ? { keepInBusiness: true }
        : { wallet: choice as PayPalPayoutWallet, sendTo: to, keepInBusiness: false }));
    } catch (err) {
      setError(errorMessage(err));
      setBusy(false);
    }
  }

  return (
    <form onSubmit={submit} className="mt-4 flex max-w-xl flex-col gap-4">
      <RadioGroup.Root value={choice} aria-label="Where your part goes"
        onValueChange={(v) => { setChoice(v); setSendTo(""); setAgain(""); setError(null); }}>
        <RadioGroup.Item value="PayPal">PayPal</RadioGroup.Item>
        <RadioGroup.Item value="Venmo">Venmo</RadioGroup.Item>
        {payPal.canKeepInBusiness && (
          <RadioGroup.Item value={BUSINESS}>
            This is my business: keep my part
          </RadioGroup.Item>
        )}
      </RadioGroup.Root>
      {business ? (
        <Text as="p" size="2" color="gray" className="text-pretty">
          Only choose this if you own the business. Nothing is sent: the money is already in the site's PayPal and goes to the business's bank account with PayPal's transfers.
        </Text>
      ) : (
        <div key={choice} className="grid gap-3 sm:grid-cols-2">
          <label>
            <Text as="div" size="2" mb="1">{what}</Text>
            <TextField.Root type={choice === "PayPal" ? "email" : "text"} required maxLength={254} autoComplete="off"
              value={sendTo} onChange={(e) => setSendTo(e.target.value)} />
          </label>
          <label>
            <Text as="div" size="2" mb="1">Type it again</Text>
            <TextField.Root type={choice === "PayPal" ? "email" : "text"} required maxLength={254} autoComplete="off"
              value={again} onChange={(e) => setAgain(e.target.value)} />
          </label>
          <Text as="p" size="1" color="gray" className="text-pretty sm:col-span-2">
            Check it carefully: money sent to the wrong {choice} account is hard to get back.
          </Text>
        </div>
      )}
      {error && <Text as="p" size="2" color="red" role="alert">{error}</Text>}
      <Flex gap="3" wrap="wrap">
        <Button type="submit" disabled={busy}>{busy ? "Saving…" : "Save"}</Button>
        {onCancel && <Button type="button" variant="soft" color="gray" disabled={busy} onClick={onCancel}>Cancel</Button>}
      </Flex>
    </form>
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
            {data.payPal?.enabled
              ? "Paid means it's in your Stripe balance, which Stripe then sends to your bank account, or in your PayPal or Venmo."
              : "Paid means it's in your Stripe balance. Stripe then sends it to your bank account."}
            {data.setup !== "Ready" && data.enabled && " Payouts waiting on Stripe are sent once your Stripe account is ready."}
          </Text>
        </>
      )}
    </Section>
  );
}
