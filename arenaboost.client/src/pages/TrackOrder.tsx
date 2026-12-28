import { useEffect, useState, type FormEvent } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { Badge, Button, Callout, Flex, Link, Text, TextField } from "@radix-ui/themes";
import type { AgreementDto, OrderStatusDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, orderClient, paymentClient } from "../api";
import { statusColor, statusLabel } from "../orderStatus";
import { describeLabel, describeTicket, formatDay, timeGuarantee } from "../tickets";
import TicketMessages from "./TicketMessages";
import TicketReview from "./TicketReview";
import TicketRefundRequest from "./TicketRefundRequest";
import PageHeader from "../components/PageHeader";
import PaymentLink from "../components/PaymentLink";
import PolicyConsent from "../components/PolicyConsent";
import { isFullName, NO_CONSENT } from "../consent";
import AgreementSignature from "../components/AgreementSignature";
import BookingPage from "../components/BookingPage";
import { SecurePayment, SummaryLine, Total } from "../components/bookingForm";
import { ASIDE, COLUMNS, PANEL } from "../components/bookingPanel";
import { FlatSections } from "../components/flatSections";
import { Section } from "../components/TicketParts";
import TicketProgress from "../components/TicketProgress";
import { useAuth } from "../auth/context";
import { P } from "../permissions";
import { serviceLook } from "../serviceLook";
import { business } from "../legal/business";
import TicketSessions from "../components/TicketSessions";

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export default function TrackOrder() {
  const { code } = useParams();
  const { can } = useAuth();
  const navigate = useNavigate();
  const [search] = useSearchParams();
  // Stripe sends the customer back with ?paid=1
  const returnedFromStripe = search.get("paid") === "1";
  const [input, setInput] = useState(code ?? "");
  const [consent, setConsent] = useState(NO_CONSENT);
  const [signedName, setSignedName] = useState("");
  // the agreement to sign with the payment
  const [toSign, setToSign] = useState<AgreementDto | null>(null);
  const [agreementError, setAgreementError] = useState<string | null>(null);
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
      const checkout = await paymentClient.startCheckout({
        trackingCode: order.trackingCode, acceptPolicy: consent.policy, acceptRefunds: consent.refunds,
        signedName, agreementSha256: toSign?.textSha256,
      });
      window.location.assign(checkout.url!);
    } catch (err) {
      setPayError(errorMessage(err));
      setPaying(false);
    }
  }

  const awaitingPayment = order?.status === "AwaitingPayment";
  const unpaidCode = awaitingPayment ? order.trackingCode : undefined;
  useEffect(() => {
    if (!unpaidCode) return;
    orderClient.agreement(unpaidCode).then(setToSign).catch((e) => setAgreementError(errorMessage(e)));
  }, [unpaidCode]);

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
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {code && !error && <Text color="gray">Loading ticket…</Text>}
      </Flex>
    );
  }

  const look = serviceLook(order.serviceKind);
  const discount = (order.listPrice ?? 0) - (order.quotedPrice ?? 0);
  const canPay = awaitingPayment && !returnedFromStripe && !order.paymentProcessing;

  return (
    <BookingPage look={look} title={order.serviceName ?? "Ticket"}
      subtitle={<>Ticket <span className="font-mono">{order.reference}</span> · Opened {formatDay(order.createdAt)}</>}
      back={can(P.ticketsViewOwn) ? { to: "/tickets", label: "My tickets" } : { to: "/", label: "Home" }}
      action={<Badge size="2" variant="soft" color={statusColor[order.status]}>{statusLabel[order.status]}</Badge>}>
      <div className={PANEL}>
        <TicketProgress status={order.status} text={nextStep(order, returnedFromStripe)} />
        <div className={`flex flex-col ${COLUMNS}`}>
          <FlatSections value={true}>
            <div className="min-w-0">
              {/* whoever can open custom tickets sends the customer this link */}
              {order.isCustom && canPay && can(P.adminCustomTickets) && (
                <div className="p-5 sm:px-8 sm:py-7"><PaymentLink trackingCode={order.trackingCode} /></div>
              )}
              {order.isCustom && (
                <Section title="What you get">
                  {order.customDescription && (
                    <p className="whitespace-pre-wrap break-words text-sm leading-6 text-white/90">{order.customDescription}</p>
                  )}
                  <p className="mt-4 text-sm leading-6 text-white/60">
                    Questions about this ticket? Email{" "}
                    <a href={`mailto:${business.contactEmail}`} className="inline-block max-w-full break-words underline">{business.contactEmail}</a>.
                  </p>
                </Section>
              )}
              {order.status === "Completed" && <TicketReview trackingCode={order.trackingCode} />}
              {/* on an open ticket too: its coach may have changed after some sessions */}
              {(order.status === "Open" || order.status === "InProgress" || order.status === "Completed") && (
                <TicketSessions mode="customer" trackingCode={order.trackingCode} />
              )}
              {/* custom tickets have no messages: whoever opened one already talks with the customer */}
              {!order.isCustom && <TicketMessages trackingCode={order.trackingCode} closed={order.status === "Cancelled"} />}
              <TicketRefundRequest order={order} onChange={setOrder} />
            </div>
          </FlatSections>

          {/* on phones, a ticket that needs paying shows that first; a custom one says what it is before that */}
          <aside className={`${ASIDE} flex flex-col gap-5 ${canPay && !order.isCustom ? "order-first border-t-0 lg:order-none" : ""}`}>
            <h2 className="text-base font-semibold text-white">Order summary</h2>
            <dl className="empty:hidden flex flex-col gap-2.5 text-sm tabular-nums">
              {!order.isCustom && <SummaryLine label={describeLabel(order)} value={describeTicket(order)} />}
              {!!order.guaranteedHours && <SummaryLine label="Time guarantee" value={timeGuarantee(order.guaranteedHours) ?? ""} />}
              {!!order.discountPercent && (
                <>
                  <SummaryLine label="List price" value={formatPrice(order.listPrice)} />
                  <SummaryLine label={`Returning customer, ${order.discountPercent}% off`} value={`−${formatPrice(discount)}`} green />
                </>
              )}
            </dl>
            <Total label={order.paidAt ? "Total paid (USD)" : "Total (USD)"} amount={order.quotedPrice} />

            {(order.paidAt || order.policyAcceptedAt || !!order.refundedAmount || order.characterUrl) && (
              <dl className="flex flex-col gap-2.5 border-t border-white/10 pt-5 text-sm tabular-nums">
                {order.paidAt && <SummaryLine label="Paid" value={formatDay(order.paidAt)} />}
                {!!order.refundedAmount && (
                  <SummaryLine label={`Refunded ${formatDay(order.refundedAt)}`} value={`−${formatPrice(order.refundedAmount)}`} />
                )}
                {order.characterUrl && (
                  <SummaryLine label="Character" value={
                    <Link href={order.characterUrl} target="_blank" rel="noopener noreferrer" size="2" className="break-all">
                      {characterName(order.characterUrl)}
                    </Link>
                  } />
                )}
                {order.policyAcceptedAt && (
                  <SummaryLine label="Service policy" value={<Link href="/policy" size="2">Accepted {formatDay(order.policyAcceptedAt)}</Link>} />
                )}
              </dl>
            )}
            {!!order.refundedAmount && <p className="text-xs leading-5 text-white/60">Refunds usually show within 5–10 business days.</p>}

            {canPay && (
              <>
                {order.payByBank && (
                  <p className="text-[13px] leading-5 text-white/60 text-pretty">
                    Larger tickets are paid straight from a US bank account (ACH) instead of by card. Stripe verifies the
                    account in a few clicks; the payment then takes up to 4 business days to clear.
                  </p>
                )}
                <PolicyConsent naOnly={order.serviceKind === "Hourly"} custom={order.isCustom} value={consent} onChange={setConsent} />
                <AgreementSignature agreement={toSign} error={agreementError} name={signedName} onName={setSignedName} />
                {payError && <Callout.Root color="red" role="alert"><Callout.Text>{payError}</Callout.Text></Callout.Root>}
                <div className="flex flex-col gap-3">
                  <Button size="3" onClick={pay} disabled={paying || !consent.policy || !consent.refunds || !isFullName(signedName) || !toSign}>
                    {paying ? "Opening payment…" : order.payByBank ? `Pay ${formatPrice(order.quotedPrice)} by bank` : `Pay ${formatPrice(order.quotedPrice)}`}
                  </Button>
                  <SecurePayment />
                </div>
              </>
            )}
          </aside>
        </div>
      </div>
    </BookingPage>
  );
}

// what the customer should know or do now
function nextStep(order: OrderStatusDto, returnedFromStripe: boolean): string {
  switch (order.status) {
    case "AwaitingPayment":
      if (order.paymentProcessing)
        return "Your bank payment is on its way. Bank transfers take up to 4 business days to clear, and this page updates on its own.";
      if (returnedFromStripe) return "Thank you. We're confirming your payment with Stripe, and this page updates on its own.";
      return order.isCustom ? "Review the details and complete your payment to get started." : "Complete your payment and we'll assign your coach.";
    case "Open": return "Payment received. We're assigning your coach, and you'll get an email as soon as they're approved.";
    case "InProgress":
      return order.isCustom ? `Payment received. We'll be in touch to plan your sessions; you can also email us at ${business.contactEmail}.`
        : "Your coaching is under way. Plan your sessions in your private Discord group or in the messages here.";
    case "Completed": return "Your coaching is complete. Thank you for training with us.";
    default: return "This ticket is cancelled.";
  }
}

// the last part of an armory link ("awaken"), or the link's site when there isn't one
function characterName(url: string) {
  try {
    const u = new URL(url);
    return decodeURIComponent(u.pathname.split("/").filter(Boolean).pop() ?? u.hostname);
  } catch {
    return url;
  }
}
