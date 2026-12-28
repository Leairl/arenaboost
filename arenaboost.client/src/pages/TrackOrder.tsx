import { useEffect, useState, type FormEvent } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { Button, Callout, Flex, Text, TextField } from "@radix-ui/themes";
import type { AgreementDto, OrderStatusDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, orderClient, paymentClient } from "../api";
import TicketSheet from "./TicketSheet";
import PageHeader from "../components/PageHeader";
import PayPalButtons from "../components/PayPalButtons";
import PaymentLink from "../components/PaymentLink";
import PolicyConsent from "../components/PolicyConsent";
import { isFullName, NO_CONSENT } from "../consent";
import AgreementSignature from "../components/AgreementSignature";
import { usePayPal } from "../hooks/usePayPal";
import { useAuth } from "../auth/context";
import { P } from "../permissions";

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export default function TrackOrder() {
  const { code } = useParams();
  const { can } = useAuth();
  const navigate = useNavigate();
  const payPal = usePayPal();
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

  // the webhook can lag the redirect, and PayPal can take a while to confirm; check again a few times while it's pending
  const payPalPending = !!order?.payPalPending;
  useEffect(() => {
    if (!code || !(returnedFromStripe || payPalPending) || order?.status !== "AwaitingPayment") return;
    let tries = 0;
    const timer = setInterval(() => {
      if (++tries > (payPalPending ? 20 : 5)) { clearInterval(timer); return; }
      paymentClient.confirm(code).then((o) => {
        setOrder(o);
        if (o.status !== "AwaitingPayment") clearInterval(timer);
      }).catch(() => {});
    }, payPalPending ? 15000 : 3000);
    return () => clearInterval(timer);
  }, [code, returnedFromStripe, payPalPending, order?.status]);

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

  async function startPayPal() {
    const trackingCode = order!.trackingCode!;
    setPayError(null);
    const { orderId } = await paymentClient.startPayPal({
      trackingCode, acceptPolicy: consent.policy, acceptRefunds: consent.refunds, signedName, agreementSha256: toSign?.textSha256,
    });
    return { trackingCode, orderId: orderId! };
  }

  // paid, declined or unclear: the ticket says which
  function refresh(trackingCode: string) {
    orderClient.getStatus(trackingCode).then(setOrder).catch((e) => setPayError(errorMessage(e)));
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

  const ready = consent.policy && consent.refunds && isFullName(signedName) && !!toSign;
  const takesPayPal = !!payPal && !order.payByBank;
  const canPay = awaitingPayment && !returnedFromStripe && !order.paymentProcessing;

  const bankNote = order.payByBank && (
    <p className="text-[13px] leading-5 text-white/60 text-pretty">
      Larger tickets are paid straight from a US bank account (ACH) instead of by card. Stripe verifies the
      account in a few clicks; the payment then takes up to 4 business days to clear.
    </p>
  );
  const payFailed = payError && <Callout.Root color="red" role="alert"><Callout.Text>{payError}</Callout.Text></Callout.Root>;
  const payButton = (
    <Button size="4" onClick={pay} disabled={paying || !ready}>
      {paying ? "Opening payment…" : `Pay ${formatPrice(order.quotedPrice)}${order.payByBank ? " by bank" : takesPayPal ? " by card" : ""}`}
    </Button>
  );
  const payPalButtons = takesPayPal && (
    <PayPalButtons config={payPal} disabled={paying || !ready} sideBySide start={startPayPal} onPaid={refresh}
      onStopped={(message) => { if (message) { setPayError(message); refresh(order.trackingCode!); } }} />
  );

  return (
    <>
      {/* whoever can open custom tickets sends the customer this link */}
      {order.isCustom && canPay && can(P.adminCustomTickets) && (
        <div className="mx-auto mb-6 max-w-[680px]"><PaymentLink trackingCode={order.trackingCode} /></div>
      )}
      <TicketSheet order={order} onChange={setOrder} notice={canPay ? undefined : nextStep(order, returnedFromStripe)}
        payment={canPay && (
          <>
            <PolicyConsent large naOnly={order.serviceKind === "Hourly"} custom={order.isCustom} value={consent} onChange={setConsent} />
            <AgreementSignature line agreement={toSign} error={agreementError} name={signedName} onName={setSignedName} />
            <div className="flex flex-col gap-3">
              {bankNote}
              {payFailed}
              {payButton}
              {payPalButtons}
              {!ready && <p className="text-sm text-white/60">To pay, accept both policies and type your full name.</p>}
            </div>
          </>
        )} />
    </>
  );
}

// what the customer should know or do now
function nextStep(order: OrderStatusDto, returnedFromStripe: boolean): string {
  switch (order.status) {
    case "AwaitingPayment":
      if (order.payPalPending)
        return "We're confirming your payment with PayPal. Don't pay again: this page updates on its own.";
      if (order.paymentProcessing)
        return "Your bank payment is on its way. Bank transfers take up to 4 business days to clear, and this page updates on its own.";
      if (returnedFromStripe) return "Thank you. We're confirming your payment with Stripe, and this page updates on its own.";
      return "Complete your payment and we'll assign your coach.";
    case "Open": return "Payment received. We're assigning your coach, and you'll get an email as soon as they're approved.";
    case "InProgress":
      return order.isCustom ? "Payment received. We'll be in touch to plan your sessions."
        : "Your coaching is under way. Plan your sessions in your private Discord group or in the messages here.";
    case "Completed": return "Your coaching is complete. Thank you for training with us.";
    default: return "This ticket is cancelled.";
  }
}
