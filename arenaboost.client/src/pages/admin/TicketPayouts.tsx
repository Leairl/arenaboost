import { useEffect, useState } from "react";
import { Badge, Button, Callout, Dialog, Flex, Text } from "@radix-ui/themes";
import type { AdminOrderDto, AdminPayoutDto, TicketSessionDto } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { Money, Section } from "../../components/TicketParts";
import { SessionRow } from "../../components/TicketSessions";
import { feeOwner, payoutRoleLabel, payoutStatusColor, payoutStatusLabel } from "../../payouts";
import { formatDate } from "../../tickets";

type Run = (action: () => Promise<AdminOrderDto>) => Promise<void>;

// on a ticket paid through Stripe or PayPal: check the sessions, then complete it, which pays everyone
export function CompletePanel({ order, busy, onDone }: { order: AdminOrderDto; busy: boolean; onDone: (o: AdminOrderDto) => void }) {
  const [open, setOpen] = useState(false);
  const blocked = order.completeBlocker;
  return (
    <Callout.Root color={blocked ? "gray" : "blue"}>
      <Flex align="center" justify="between" gap="3" wrap="wrap" width="100%">
        <Callout.Text className="min-w-0 flex-1 basis-52">
          {order.coachFinishedAt && <>{order.boosterName} marked this finished on {formatDate(order.coachFinishedAt)}. </>}
          {blocked ?? "Check the logged sessions, then complete the ticket to pay the coaching."}
        </Callout.Text>
        <Dialog.Root open={open} onOpenChange={setOpen}>
          <Dialog.Trigger><Button size="1" disabled={busy || !!blocked}>{completeLabel(order)}…</Button></Dialog.Trigger>
          <Dialog.Content maxWidth="640px">
            {open && <CompleteDialog order={order} onDone={(o) => { setOpen(false); onDone(o); }} />}
          </Dialog.Content>
        </Dialog.Root>
      </Flex>
    </Callout.Root>
  );
}

const completeLabel = (o: AdminOrderDto) => (o.coachCount === 2 ? "Complete and pay coaches" : "Complete and pay coach");

function CompleteDialog({ order, onDone }: { order: AdminOrderDto; onDone: (o: AdminOrderDto) => void }) {
  const [sessions, setSessions] = useState<TicketSessionDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    adminClient.ticketEvidence(order.trackingCode).then((e) => setSessions(e.sessions ?? [])).catch((e) => setError(errorMessage(e)));
  }, [order.trackingCode]);

  async function complete() {
    setBusy(true);
    setError(null);
    try {
      onDone(await adminClient.completeOrder({ trackingCode: order.trackingCode }));
    } catch (e) {
      setError(errorMessage(e));
      setBusy(false);
    }
  }

  return (
    <>
      <Dialog.Title size="5" mb="1">Complete ticket {order.reference}?</Dialog.Title>
      <Dialog.Description size="2" color="gray">Check that the coaching was delivered. Completing it pays everyone below.</Dialog.Description>
      <Flex direction="column" gap="4" mt="4">
        <Section title="Sessions">
          {!sessions && !error && <Text size="2" color="gray">Loading…</Text>}
          <Flex direction="column" gap="2">
            {sessions?.some((s) => s.questionedAt) && (
              <Callout.Root color="amber"><Callout.Text>The customer reported a problem below. Look into it before you pay; the site won't stop you.</Callout.Text></Callout.Root>
            )}
            {sessions?.map((s) => <SessionRow key={s.id} session={s} />)}
          </Flex>
        </Section>
        <Section title="Who gets paid">
          <div className="grid gap-1.5 text-sm tabular-nums">
            {order.coaches?.map((c) => <Money key={c.coachId} label={`Coach · ${c.name}`} value={c.share} />)}
            {order.formerCoaches?.filter((c) => c.amount).map((c) => (
              <Money key={c.name} label={`Coach for part of it · ${c.name}`} value={c.amount} />
            ))}
            {!!order.advertiserEarning && <Money label={`Advertiser · ${order.advertiserName}`} value={order.advertiserEarning} />}
          </div>
          <Text as="p" size="1" color="gray" mt="3" className="text-pretty">
            These are estimates before {feeOwner(order)} fee. The fee{order.refundedAmount ? ` and the ${formatPrice(order.refundedAmount)} refund come` : " comes"} off
            first, so each gets a little less.
          </Text>
          {order.payPalCaptureId && (
            <Text as="p" size="2" color="gray" mt="2" className="text-pretty">
              The customer paid with {order.paymentMethodType === "venmo" ? "Venmo" : "PayPal"}, so each part goes to the person's own PayPal or
              Venmo. If someone hasn't added one, their part waits until they do. The owner's part stays in the business if they chose that.
            </Text>
          )}
          {/* payoutsReady is only about Stripe */}
          {!order.payPalCaptureId && order.coaches?.filter((c) => !c.payoutsReady).map((c) => (
            <Text key={c.coachId} as="p" size="2" color="amber" mt="2" className="text-pretty">
              {c.name} hasn't finished Stripe setup. Their part waits and is sent once they have.
            </Text>
          ))}
        </Section>
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        <Flex gap="3" justify="end" wrap="wrap">
          <Dialog.Close><Button variant="soft" color="gray" disabled={busy}>Not yet</Button></Dialog.Close>
          <Button disabled={busy || !sessions} onClick={complete}>{busy ? "Completing…" : completeLabel(order)}</Button>
        </Flex>
      </Flex>
    </>
  );
}

// a completed ticket's real figures from Stripe or PayPal, and where each person's part stands
export function PayoutsSection({ order, busy, run }: { order: AdminOrderDto; busy: boolean; run: Run }) {
  const m = order.money;
  const payouts = order.payouts ?? [];
  if (!m && !payouts.length) return null;
  const waiting = payouts.some((p) => p.status === "Pending");
  // rounding, and the site's cut if it has one, stay in the site's own balance
  const kept = m ? Math.round(((m.net ?? 0) - (m.refunded ?? 0) - payouts.reduce((n, p) => n + (p.amount ?? 0), 0)) * 100) / 100 : 0;
  return (
    <Section title="Payouts" action={waiting && (
      <Button size="1" variant="soft" disabled={busy}
        onClick={() => run(() => adminClient.retryPayouts({ trackingCode: order.trackingCode }))}>Retry</Button>
    )}>
      {m && (
        <div className="grid gap-1.5 text-sm tabular-nums pb-3">
          <Money label="Customer paid" value={m.gross} />
          <Money label={`${feeOwner(order)} fee`} value={-(m.fee ?? 0)} muted />
          <Money label="Left after the fee" value={m.net} strong />
          {!!m.refunded && <Money label="Refunded before the split" value={-m.refunded} color="amber" />}
          {kept > 0 && <Money label="Stays with the site" value={kept} muted />}
        </div>
      )}
      <div className="divide-y divide-white/10 border-t border-white/10">
        {payouts.map((p) => <PayoutRow key={p.id} payout={p} payPal={!!order.payPalCaptureId} busy={busy} run={run} />)}
      </div>
    </Section>
  );
}

function PayoutRow({ payout: p, payPal, busy, run }: {
  payout: AdminPayoutDto;
  // the customer paid with PayPal or Venmo, so this part goes out from there
  payPal: boolean;
  busy: boolean;
  run: Run;
}) {
  const settled = p.status === "Paid" || p.status === "PaidOutside" || p.status === "KeptInBusiness";
  function settle() {
    if (!confirm(`Mark ${formatPrice(p.amount)} to ${p.recipientName} as paid another way? ${payPal ? "PayPal" : "Stripe"} won't send it, and this can't be undone.`)) return;
    run(() => adminClient.settlePayout({ payoutId: p.id }));
  }
  return (
    <div className="py-3">
      <Flex justify="between" align="start" gap="3">
        <div className="min-w-0">
          <Text as="div" size="2" weight="bold">{p.recipientName}</Text>
          <Text as="div" size="1" color="gray">{p.role && payoutRoleLabel[p.role]}{p.paidAt && ` · ${formatDate(p.paidAt)}`}</Text>
        </div>
        <Flex direction="column" align="end" gap="1" flexShrink="0">
          <Text size="2" weight="bold" className="tabular-nums">{formatPrice(p.amount)}</Text>
          {p.status && <Badge color={payoutStatusColor[p.status]}>{payoutStatusLabel[p.status]}</Badge>}
        </Flex>
      </Flex>
      {p.status === "KeptInBusiness" && (
        <Text as="p" size="1" color="gray" mt="1" className="text-pretty">Nothing was sent: this part is already in the site's PayPal and goes to the business's bank account with PayPal's transfers.</Text>
      )}
      {p.sendTo && p.status !== "KeptInBusiness" && (
        <Text as="p" size="1" color="gray" mt="1" className="break-all">{p.wallet ?? "PayPal"}: {p.sendTo}</Text>
      )}
      {!settled && p.note && <Text as="p" size="2" color="amber" mt="1" className="text-pretty">{p.note}</Text>}
      {p.stripeTransferId && <Text as="div" size="1" color="gray" mt="1" className="font-mono break-all">{p.stripeTransferId}</Text>}
      {p.payPalPayoutId && <Text as="div" size="1" color="gray" mt="1" className="font-mono break-all">{p.payPalPayoutId}</Text>}
      {p.status === "Pending" && (
        <Button size="1" variant="soft" color="gray" mt="2" disabled={busy} onClick={settle}>Mark as paid another way</Button>
      )}
    </div>
  );
}
