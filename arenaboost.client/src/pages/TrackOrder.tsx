import { useEffect, useState, type FormEvent } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { Badge, Button, Callout, Flex, Link, Text, TextField } from "@radix-ui/themes";
import type { OrderStatusDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, orderClient, paymentClient } from "../api";
import { statusColor, statusLabel } from "../orderStatus";
import { describeLabel, describeTicket, formatDate, timeGuarantee } from "../tickets";
import TicketMessages from "./TicketMessages";
import TicketReview from "./TicketReview";
import TicketRefundRequest from "./TicketRefundRequest";
import PageHeader from "../components/PageHeader";
import PolicyConsent from "../components/PolicyConsent";
import { Field, Money, Section } from "../components/TicketParts";
import TicketAgreement from "../components/TicketAgreement";
import TicketSessions from "../components/TicketSessions";

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export default function TrackOrder() {
  const { code } = useParams();
  const navigate = useNavigate();
  const [search] = useSearchParams();
  // Stripe sends the customer back with ?paid=1
  const returnedFromStripe = search.get("paid") === "1";
  const [input, setInput] = useState(code ?? "");
  const [acceptPolicy, setAcceptPolicy] = useState(false);
  const [order, setOrder] = useState<OrderStatusDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [paying, setPaying] = useState(false);
  const [payError, setPayError] = useState<string | null>(null);

  useEffect(() => {
    if (!code) return;
    let cancelled = false;
    const request = !guidPattern.test(code)
      ? Promise.reject(new Error("bad code"))
      : returnedFromStripe
        ? paymentClient.confirm(code)
        : orderClient.getStatus(code);
    request
      .then((o) => { if (!cancelled) { setOrder(o); setError(null); } })
      .catch((e) => {
        if (cancelled) return;
        setOrder(null);
        setError(e instanceof Error && e.message === "bad code"
          ? "That doesn't look like a tracking code."
          : errorMessage(e) === "Not found." ? "No ticket has that tracking code." : errorMessage(e));
      });
    return () => { cancelled = true; };
  }, [code, returnedFromStripe]);

  // the webhook can lag the redirect; check again a few times while payment is still pending
  useEffect(() => {
    if (!code || !returnedFromStripe || order?.status !== "AwaitingPayment") return;
    let tries = 0;
    const timer = setInterval(() => {
      if (++tries > 5) { clearInterval(timer); return; }
      paymentClient.confirm(code).then((o) => {
        setOrder(o);
        if (o.status !== "AwaitingPayment") clearInterval(timer);
      }).catch(() => {});
    }, 3000);
    return () => clearInterval(timer);
  }, [code, returnedFromStripe, order?.status]);

  function submit(e: FormEvent) {
    e.preventDefault();
    navigate(`/track/${input.trim()}`);
  }

  async function pay() {
    if (!order?.trackingCode) return;
    setPayError(null);
    setPaying(true);
    try {
      const checkout = await paymentClient.startCheckout(order.trackingCode, acceptPolicy);
      window.location.assign(checkout.url!);
    } catch (err) {
      setPayError(errorMessage(err));
      setPaying(false);
    }
  }

  const awaitingPayment = order?.status === "AwaitingPayment";
  const notices = (
    <>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {awaitingPayment && order?.paymentProcessing && (
        <Callout.Root color="blue">
          <Callout.Text>
            Your bank payment is on its way. Bank transfers take up to 4 business days to clear; this page and your
            ticket update on their own when it does.
          </Callout.Text>
        </Callout.Root>
      )}
      {awaitingPayment && !order?.paymentProcessing && (
        <Callout.Root color="amber">
          <Callout.Text>
            {returnedFromStripe
              ? "Thanks! We're confirming your payment with Stripe. This page updates on its own."
              : "This ticket isn't paid yet. Coaches only see it once it's paid."}
          </Callout.Text>
        </Callout.Root>
      )}
      {returnedFromStripe && order?.status === "Open" && (
        <Callout.Root color="green"><Callout.Text>Payment received. Sign the coaching agreement below and we'll assign your coach.</Callout.Text></Callout.Root>
      )}
      {payError && <Callout.Root color="red"><Callout.Text>{payError}</Callout.Text></Callout.Root>}
    </>
  );

  // no ticket yet: the lookup form
  if (!order?.status || !order.trackingCode) {
    return (
      <Flex direction="column" gap="4" className="max-w-2xl">
        <PageHeader eyebrow="Ticket" title="Track a ticket"
          subtitle={code ? undefined : "Paste the tracking code from your ticket link."} />
        {!code && (
          <form onSubmit={submit}>
            <Flex gap="2">
              <TextField.Root className="flex-1" placeholder="Tracking code" value={input}
                onChange={(e) => setInput(e.target.value)} required />
              <Button type="submit">Look up</Button>
            </Flex>
          </form>
        )}
        {notices}
        {code && !error && <Text color="gray">Loading ticket…</Text>}
      </Flex>
    );
  }

  const discount = (order.listPrice ?? 0) - (order.quotedPrice ?? 0);

  return (
    <Flex direction="column" gap="5">
      {/* header: the reference once, what was bought, and where it stands */}
      <Flex justify="between" align="end" gap="4" wrap="wrap">
        <div className="min-w-0">
          <div className="eyebrow font-mono !text-sm mb-2">Ticket {order.reference}</div>
          <h1 className="display text-3xl md:text-4xl text-white">{order.serviceName}</h1>
        </div>
        <Flex direction="column" gap="1" align="end">
          <Text size="1" color="gray" className="uppercase tracking-wider">Status</Text>
          <Badge size="3" variant="soft" color={statusColor[order.status]}>{statusLabel[order.status]}</Badge>
        </Flex>
      </Flex>

      {notices}

      {/* details on the left, the conversation on the right (stacked on small screens) */}
      <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)] items-start">
        <Flex direction="column" gap="4" className="min-w-0">
          <TicketAgreement trackingCode={order.trackingCode} paid={!!order.paidAt} />

          <Section title="Details">
            <Field label="Service">{order.serviceName}</Field>
            <Field label={describeLabel(order)}>{describeTicket(order)}</Field>
            {!!order.guaranteedHours && <Field label="Time guarantee">{timeGuarantee(order.guaranteedHours)}</Field>}
            <Field label="Character">
              <Link href={order.characterUrl} target="_blank" rel="noopener noreferrer" size="2" className="break-all">
                {order.characterUrl}
              </Link>
            </Field>
            <Field label="Opened">{formatDate(order.createdAt)}</Field>
          </Section>

          <Section title="Payment">
            <div className="grid gap-1.5 text-sm tabular-nums">
              {!!order.discountPercent && (
                <>
                  <Money label="List price" value={order.listPrice} muted />
                  <Money label={`Returning-customer discount (${order.discountPercent}%)`} value={-discount} color="green" />
                </>
              )}
              <Money label={order.paidAt ? "Total paid" : "Total"} value={order.quotedPrice} strong />
              {!!order.refundedAmount && (
                <Money label={`Refunded · ${formatDate(order.refundedAt)}`} value={-order.refundedAmount} color="amber" />
              )}
            </div>
            {!!order.refundedAmount && (
              <Text as="p" size="1" color="gray" mt="2">Card refunds usually show within 5–10 business days.</Text>
            )}
            <div className="border-t border-white/10 mt-3 pt-3">
              <Field label="Paid">{order.paidAt ? formatDate(order.paidAt) : <Text color="gray">Not yet</Text>}</Field>
              {order.policyAcceptedAt && (
                <Field label="Policy">
                  Accepted {formatDate(order.policyAcceptedAt)} (<a href="/policy" className="underline">version {order.policyVersion}</a>)
                </Field>
              )}
            </div>
            {awaitingPayment && !returnedFromStripe && !order.paymentProcessing && (
              <Flex direction="column" gap="3" mt="4" className="border-t border-white/10 pt-4">
                {order.payByBank && (
                  <Text as="p" size="2" color="gray">
                    Larger tickets are paid straight from a US bank account (ACH) instead of by card. Stripe verifies the
                    account in a few clicks; the payment then takes up to 4 business days to clear.
                  </Text>
                )}
                <PolicyConsent checked={acceptPolicy} onChange={setAcceptPolicy} />
                <Button className="self-start" onClick={pay} disabled={paying || !acceptPolicy}>
                  {paying ? "Opening payment…" : order.payByBank ? `Pay ${formatPrice(order.quotedPrice)} by bank` : `Pay ${formatPrice(order.quotedPrice)}`}
                </Button>
              </Flex>
            )}
          </Section>

          {(order.status === "InProgress" || order.status === "Completed") && (
            <TicketSessions mode="customer" trackingCode={order.trackingCode} />
          )}

          <TicketRefundRequest order={order} onChange={setOrder} />
          {order.status === "Completed" && <TicketReview trackingCode={order.trackingCode} />}
        </Flex>

        <div className="min-w-0 lg:sticky lg:top-24">
          <TicketMessages trackingCode={order.trackingCode} closed={order.status === "Cancelled"} />
        </div>
      </div>
    </Flex>
  );
}
