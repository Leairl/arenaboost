import { useState, type FormEvent } from "react";
import { Button, Callout, Flex, Text, TextArea } from "@radix-ui/themes";
import type { OrderStatusDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, orderClient } from "../api";
import { formatDate } from "../tickets";
import { Section } from "../components/TicketParts";
import { useFlatSections } from "../components/flatSections";
import { SOFT } from "../components/bookingPanel";

// the customer asks for their money back on a paid ticket; an admin refunds through Stripe or replies with a no
export default function TicketRefundRequest({ order, onChange }: {
  order: OrderStatusDto;
  onChange: (o: OrderStatusDto) => void;
}) {
  const sheet = useFlatSections() === "sheet";
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const left = Math.round(((order.quotedPrice ?? 0) - (order.refundedAmount ?? 0)) * 100) / 100;
  const canAsk = !!order.paidAt && order.status !== "AwaitingPayment" && order.status !== "Cancelled" && left > 0
    && order.refundRequestStatus !== "Pending";
  const status = order.refundRequestStatus;
  if (!canAsk && !status) return null;

  const terms = (
    <Text as="p" size="2" color="gray">
      Not happy, or can't continue? You can ask for a refund under our{" "}
      <a href="/policy#refunds" className="underline">refund policy</a>: a full refund before your coaching starts,
      and {order.isCustom ? "the part we haven't delivered" : "unused hours"} after that. Delivered sessions aren't
      refundable, unless one wasn't delivered as described.
    </Text>
  );

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSending(true);
    try {
      onChange(await orderClient.requestRefund({ trackingCode: order.trackingCode, reason }));
      setOpen(false);
      setReason("");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSending(false);
    }
  }

  // a custom ticket's page only has the button until it's needed
  if (sheet && !status && !open) {
    return <Button variant="ghost" color="gray" size="3" mt="6" onClick={() => setOpen(true)}>Request a refund</Button>;
  }

  return (
    <Section title="Refund">
      <Flex direction="column" gap="3">

        {status === "Pending" && (
          <Callout.Root color="amber">
            <Callout.Text>
              You asked for a refund on {formatDate(order.refundRequestedAt)}. An admin will look at it and answer
              here. If you opened this ticket from your account, we'll email you too.
              <Text as="div" size="2" mt="2" className="whitespace-pre-wrap opacity-80">“{order.refundRequestReason}”</Text>
            </Callout.Text>
          </Callout.Root>
        )}
        {status === "Refunded" && (
          <Callout.Root color="green">
            <Callout.Text>
              Your refund request was answered on {formatDate(order.refundRequestDecidedAt)}: we've refunded{" "}
              {formatPrice(order.refundedAmount)} in total to your original payment method. Refunds usually show within 5–10 business days.
            </Callout.Text>
          </Callout.Root>
        )}
        {status === "Declined" && (
          <Callout.Root color="gray">
            <Callout.Text>
              Your refund request wasn't approved ({formatDate(order.refundRequestDecidedAt)}). Our admin's reply:
              <Text as="div" size="2" mt="2" className="whitespace-pre-wrap">“{order.refundRequestReply}”</Text>
            </Callout.Text>
          </Callout.Root>
        )}

        {canAsk && !open && (
          <Flex direction="column" gap="4">
            {terms}
            <Button variant="soft" color="gray" className="!self-start" onClick={() => setOpen(true)}>
              {status ? "Ask for a refund again" : "Request a refund"}
            </Button>
          </Flex>
        )}

        {canAsk && open && (
          <form onSubmit={submit}>
            <Flex direction="column" gap="2">
              {sheet && !status && terms}
              <Text as="label" size="2" weight="medium" htmlFor="refund-reason">Why would you like a refund?</Text>
              <TextArea {...SOFT} id="refund-reason" minLength={10} maxLength={1000} rows={4} required value={reason}
                placeholder="For example: my coach couldn't make our sessions, or I only used 2 of my 4 hours."
                onChange={(e) => setReason(e.target.value)} />
              <Text size="1" color="gray">
                Up to {formatPrice(left)} can be refunded on this ticket. An admin decides how much, based on the policy.
              </Text>
              {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
              <Flex gap="2">
                <Button type="submit" color="amber" disabled={sending || reason.trim().length < 10}>
                  {sending ? "Sending…" : "Send refund request"}
                </Button>
                <Button type="button" variant="soft" color="gray" onClick={() => { setOpen(false); setError(null); }}>Cancel</Button>
              </Flex>
            </Flex>
          </form>
        )}
      </Flex>
    </Section>
  );
}
