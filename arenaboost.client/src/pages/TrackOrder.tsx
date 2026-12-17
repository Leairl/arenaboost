import { useEffect, useState, type FormEvent } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { Badge, Button, Callout, Card, DataList, Flex, Link, Text, TextField } from "@radix-ui/themes";
import type { OrderStatusDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, orderClient, paymentClient } from "../api";
import { statusColor, statusLabel } from "../orderStatus";
import { describeTicket, formatDate, kindLabel } from "../tickets";
import TicketMessages from "./TicketMessages";
import TicketReview from "./TicketReview";
import TicketRefundRequest from "./TicketRefundRequest";
import PageHeader from "../components/PageHeader";
import PolicyConsent from "../components/PolicyConsent";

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

  return (
    <Flex direction="column" gap="4" className="max-w-2xl">
      <PageHeader eyebrow="Ticket" title={order ? `Ticket ${order.reference}` : "Track a ticket"}
        subtitle={order ? undefined : "Paste the tracking code from your ticket link."} />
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

      {order?.status === "AwaitingPayment" && (
        <Callout.Root color="amber">
          <Callout.Text>
            {returnedFromStripe
              ? "Thanks! We're confirming your payment with Stripe. This page updates on its own."
              : "This ticket isn't paid yet. Coaches only see it once it's paid."}
          </Callout.Text>
        </Callout.Root>
      )}
      {returnedFromStripe && order?.status === "Open" && (
        <Callout.Root color="green"><Callout.Text>Payment received. Your ticket is open for coaches.</Callout.Text></Callout.Root>
      )}
      {payError && <Callout.Root color="red"><Callout.Text>{payError}</Callout.Text></Callout.Root>}

      {order && order.status && (
        <Card size="3">
          <DataList.Root>
            <DataList.Item>
              <DataList.Label>Status</DataList.Label>
              <DataList.Value>
                <Badge color={statusColor[order.status]}>{statusLabel[order.status]}</Badge>
              </DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>Service</DataList.Label>
              <DataList.Value>
                {order.serviceName}{order.serviceKind && ` (${kindLabel[order.serviceKind]})`}
              </DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>{order.hours ? "Hours" : "Rating"}</DataList.Label>
              <DataList.Value>{describeTicket(order)}</DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>Character</DataList.Label>
              <DataList.Value>
                <Link href={order.characterUrl} target="_blank" rel="noopener noreferrer" className="break-all">
                  {order.characterUrl}
                </Link>
              </DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>Price</DataList.Label>
              <DataList.Value>
                {formatPrice(order.quotedPrice)}
                {!!order.discountPercent && (
                  <Text color="green" className="ml-2">
                    {order.discountPercent}% returning-customer discount (was {formatPrice(order.listPrice)})
                  </Text>
                )}
              </DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>Paid</DataList.Label>
              <DataList.Value>{order.paidAt ? formatDate(order.paidAt) : <Text color="gray">Not yet</Text>}</DataList.Value>
            </DataList.Item>
            {!!order.refundedAmount && (
              <DataList.Item>
                <DataList.Label>Refunded</DataList.Label>
                <DataList.Value>
                  {formatPrice(order.refundedAmount)} to your card on {formatDate(order.refundedAt)}
                  <Text as="div" size="1" color="gray">Card refunds usually show within 5–10 business days.</Text>
                </DataList.Value>
              </DataList.Item>
            )}
            {order.policyAcceptedAt && (
              <DataList.Item>
                <DataList.Label>Policy</DataList.Label>
                <DataList.Value>
                  Accepted {formatDate(order.policyAcceptedAt)} (<a href="/policy" className="underline">version {order.policyVersion}</a>)
                </DataList.Value>
              </DataList.Item>
            )}
            <DataList.Item>
              <DataList.Label>Opened</DataList.Label>
              <DataList.Value>{formatDate(order.createdAt)}</DataList.Value>
            </DataList.Item>
          </DataList.Root>
          {order.status === "AwaitingPayment" && !returnedFromStripe && (
            <Flex direction="column" gap="3" mt="4">
              <PolicyConsent checked={acceptPolicy} onChange={setAcceptPolicy} />
              <Button className="self-start" onClick={pay} disabled={paying || !acceptPolicy}>
                {paying ? "Opening payment…" : `Pay ${formatPrice(order.quotedPrice)}`}
              </Button>
            </Flex>
          )}
        </Card>
      )}

      {order?.trackingCode && <TicketRefundRequest order={order} onChange={setOrder} />}
      {order?.trackingCode && order.status === "Completed" && <TicketReview trackingCode={order.trackingCode} />}
      {order?.trackingCode && <TicketMessages trackingCode={order.trackingCode} closed={order.status === "Cancelled"} />}
    </Flex>
  );
}
