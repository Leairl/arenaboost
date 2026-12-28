import { useEffect, useState } from "react";
import { useParams } from "react-router";
import { Badge, Button, Callout, Flex, Link, Table, Text } from "@radix-ui/themes";
import type { TicketEvidenceDto } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { statusLabel } from "../../orderStatus";
import { describeTicket, formatExact, formatMinutes } from "../../tickets";
import { Field, Section } from "../../components/TicketParts";
import { SessionProof, SessionStatus } from "../../components/TicketSessions";
import { PaymentMethod } from "./AdminOrders";

// everything kept about one ticket, on one printable page: what to send the bank when a payment is disputed.
// "Fill in evidence in Stripe" copies it into the open chargeback (without submitting) for an admin to check.
export default function TicketEvidence() {
  const { code } = useParams();
  const [ev, setEv] = useState<TicketEvidenceDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(false);

  useEffect(() => {
    if (code) adminClient.ticketEvidence(code).then(setEv).catch((e) => setError(errorMessage(e)));
  }, [code]);

  async function prepare() {
    if (!code) return;
    setBusy(true);
    setError(null);
    try {
      setEv(await adminClient.prepareDisputeEvidence({ trackingCode: code }));
      setDone(true);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  if (!ev) return error ? <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root> : <Text color="gray">Loading…</Text>;
  const o = ev.order!;
  const a = ev.agreement;
  const disputeOpen = !!o.disputeStatus && !["won", "lost", "warning_closed", "under_review", "warning_under_review"].includes(o.disputeStatus);
  // a screenshot, or what older sessions were proven with
  const proven = ev.sessions?.filter((s) => s.screenshotUrl || s.vodUrl || s.discordUrl || s.discordLog).length ?? 0;
  const reported = ev.sessions?.filter((s) => s.questionedAt).length ?? 0;

  return (
    <Flex direction="column" gap="4" className="evidence-page">
      <Flex justify="between" align="end" gap="4" wrap="wrap">
        <div>
          <div className="eyebrow font-mono !text-sm mb-2">Ticket {o.reference} · evidence</div>
          <h1 className="display text-3xl text-white">{o.serviceName}, {describeTicket(o)}</h1>
          <Text size="2" color="gray">Generated {new Date().toLocaleString()} · status {o.status && statusLabel[o.status]}</Text>
        </div>
        <Flex gap="2" className="print:hidden">
          {disputeOpen && !o.payPalCaptureId && (
            <Button color="red" disabled={busy} onClick={prepare}>{busy ? "Sending…" : "Fill in evidence in Stripe"}</Button>
          )}
          <Button variant="soft" onClick={() => window.print()}>Print / save as PDF</Button>
        </Flex>
      </Flex>

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {done && (
        <Callout.Root color="green">
          <Callout.Text>
            The evidence is filled in on the chargeback in Stripe, not submitted. Check it there, attach this page as a PDF
            (Print → Save as PDF) and submit.{" "}
            {o.disputeUrl && <Link href={o.disputeUrl} target="_blank" rel="noopener noreferrer">Open in Stripe ↗</Link>}
          </Callout.Text>
        </Callout.Root>
      )}
      {o.disputeStatus && (
        <Callout.Root color={disputeOpen ? "red" : "gray"}>
          <Callout.Text>
            {o.payPalCaptureId ? "PayPal dispute" : "Chargeback"} {o.disputeStatus.replace(/_/g, " ")} · {formatPrice(o.disputeAmount ?? 0)} · reason {o.disputeReason?.replace(/_/g, " ")}
            {o.disputeEvidenceDueBy && <> · evidence due {formatExact(o.disputeEvidenceDueBy)}</>}
            {disputeOpen && o.payPalCaptureId && <>. Save this page as a PDF and attach it to your answer in{" "}
              <Link href={o.disputeUrl} target="_blank" rel="noopener noreferrer">PayPal's Resolution Center ↗</Link></>}
          </Callout.Text>
        </Callout.Root>
      )}

      {/* the strongest points first, the way a bank reads it */}
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
        <Check ok={!!a} label="Signed agreement" detail={a ? `as ${a.signedName}, ${formatExact(a.signedAt)}` : "not signed"} />
        <Check ok={o.threeDSecureResult === "authenticated"} label="3D Secure"
          detail={o.paymentMethodType === "us_bank_account" ? "bank payment (ACH)" : o.payPalCaptureId ? "not used by PayPal" : o.threeDSecureResult?.replace(/_/g, " ") ?? "not used"} />
        <Check ok={!!o.policyAcceptedAt} label="Policy accepted"
          detail={!o.policyAcceptedAt ? "no" : `version ${o.policyVersion}${o.refundTermsAcceptedAt ? ", refund terms in their own box" : ""}`} />
        <Check ok={!!ev.sessions?.length && reported === 0} label="No problems reported"
          detail={!ev.sessions?.length ? "no sessions logged" : reported ? `${reported} of ${ev.sessions.length} reported by the customer` : "by the customer"} />
        <Check ok={proven > 0} label="Proof of delivery" detail={`${proven} of ${ev.sessions?.length ?? 0} with a screenshot, a VOD or a Discord record`} />
      </div>

      <div className="grid gap-4 lg:grid-cols-2 items-start">
        <Section title="Customer & payment">
          <Field label="Customer">{o.customerName}</Field>
          {ev.buyerEmail && <Field label="Account email">{ev.buyerEmail}</Field>}
          <Field label="Discord">{o.discordId}</Field>
          {o.customDescription && <Field label="What was sold"><span className="whitespace-pre-wrap">{o.customDescription}</span></Field>}
          <Field label="Paid">{o.paidAt ? `${formatPrice(o.quotedPrice)} on ${formatExact(o.paidAt)}` : "not paid"}</Field>
          {o.paymentMethodType && <Field label="Paid with"><PaymentMethod order={o} /></Field>}
          <Field label={o.payPalCaptureId ? "Payer" : "Cardholder"}>{o.billingName ?? <Text color="gray">not recorded</Text>}</Field>
          {o.billingEmail && <Field label="Billing email">{o.billingEmail}</Field>}
          {o.stripePaymentIntentId && <Field label="Stripe payment"><Text className="font-mono text-xs">{o.stripePaymentIntentId}</Text></Field>}
          {o.payPalCaptureId && <Field label="PayPal payment"><Text className="font-mono text-xs">{o.payPalCaptureId}</Text></Field>}
          {!!o.refundedAmount && <Field label="Refunded">{formatPrice(o.refundedAmount)} on {formatExact(o.refundedAt)}</Field>}
          <Field label="Coach">{o.boosterName ?? "none"}</Field>
        </Section>

        <Section title="Coaching agreement" action={a ? <Badge color="green">Signed</Badge> : <Badge color="amber">Not signed</Badge>}>
          {a ? (
            <>
              <Field label="Signed as">{a.signedName}</Field>
              <Field label="Billing name">{a.billingName ?? <Text color="gray">not recorded (paid outside the site)</Text>}</Field>
              <Field label="When">{formatExact(a.signedAt)}</Field>
              <Field label="IP">{a.ip ?? "unknown"}{a.signedInToAccount && <Text color="gray"> · signed in to their account</Text>}</Field>
              <Field label="Browser"><Text size="1" className="break-all">{a.userAgent}</Text></Field>
              <Field label="SHA-256"><Text size="1" className="font-mono break-all">{a.textSha256}</Text></Field>
              <pre className="mt-3 whitespace-pre-wrap font-sans text-[13px] leading-relaxed rounded-lg bg-black/30 p-3 print:bg-transparent">{a.text}</pre>
            </>
          ) : <Text size="2" color="gray">The customer hasn't signed it.</Text>}
        </Section>
      </div>

      <Section title="Sessions delivered"
        action={<Text size="1" color="gray">{ev.sessions?.length ?? 0} · {formatMinutes(ev.sessions?.reduce((n, s) => n + (s.minutes ?? 0), 0) ?? 0)}</Text>}>
        {ev.sessions?.length ? (
          <Table.Root size="1">
            <Table.Header>
              <Table.Row>
                <Table.ColumnHeaderCell>When</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Length</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Coach</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>What was covered, and proof</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Customer</Table.ColumnHeaderCell>
              </Table.Row>
            </Table.Header>
            <Table.Body>
              {ev.sessions.map((s) => (
                <Table.Row key={s.id}>
                  <Table.Cell className="whitespace-nowrap">{formatExact(s.heldAt)}</Table.Cell>
                  <Table.Cell>{formatMinutes(s.minutes ?? 0)}</Table.Cell>
                  <Table.Cell>{s.coachName}</Table.Cell>
                  <Table.Cell className="whitespace-pre-wrap">{s.summary}{s.questionNote && <Text as="div" color="red">“{s.questionNote}”</Text>}<SessionProof s={s} printable /></Table.Cell>
                  <Table.Cell><SessionStatus s={s} />{(s.questionedAt ?? s.confirmedAt) ? <Text as="div" size="1" color="gray">{formatExact(s.questionedAt ?? s.confirmedAt)}</Text> : <Text size="1" color="gray">No problem reported</Text>}</Table.Cell>
                </Table.Row>
              ))}
            </Table.Body>
          </Table.Root>
        ) : <Text size="2" color="gray">No sessions logged.</Text>}
      </Section>

      <Section title="Timeline">
        <Table.Root size="1">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>When</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Who</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>What</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>IP</Table.ColumnHeaderCell>
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {ev.events?.map((e, i) => (
              <Table.Row key={i}>
                <Table.Cell className="whitespace-nowrap">{formatExact(e.at)}</Table.Cell>
                <Table.Cell className="whitespace-nowrap">{e.actorRole}{e.actorName && <Text color="gray"> · {e.actorName}</Text>}</Table.Cell>
                <Table.Cell>{e.detail}</Table.Cell>
                <Table.Cell className="font-mono text-xs">{e.ip}</Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
        {!ev.events?.length && <Text size="2" color="gray">Nothing logged yet (tickets from before the paper trail have no timeline).</Text>}
      </Section>

      <Section title="Messages on the ticket">
        {ev.messages?.length ? (
          <Flex direction="column" gap="2">
            {ev.messages.map((m, i) => (
              <div key={i} className="text-sm">
                <Text color="gray" size="1">{formatExact(m.createdAt)} · {m.authorRole} · {m.authorName}</Text>
                <div className="whitespace-pre-wrap">{m.body}</div>
              </div>
            ))}
          </Flex>
        ) : <Text size="2" color="gray">No messages.</Text>}
      </Section>
    </Flex>
  );
}

function Check({ ok, label, detail }: { ok: boolean; label: string; detail: string }) {
  return (
    <div className={`panel p-3 border-l-4 ${ok ? "!border-l-emerald-400" : "!border-l-amber-400"}`}>
      <Text as="div" size="2" weight="bold">{ok ? "✓" : "✗"} {label}</Text>
      <Text as="div" size="1" color="gray">{detail}</Text>
    </div>
  );
}
