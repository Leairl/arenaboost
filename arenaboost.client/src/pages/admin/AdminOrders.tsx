import { useCallback, useEffect, useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Callout, Card, Checkbox, Code, Dialog, Flex, Link, Select, Table, Text, TextArea, TextField } from "@radix-ui/themes";
import type { TicketCoachDto, AdminOrderDto, AdminOrderPageDto, AdminOrderSummaryDto, OrderStatus, TicketSort } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { orderStatuses, statusColor, statusLabel } from "../../orderStatus";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import { describeTicket, formatDate, formatMinutes, kindLabel, timeGuarantee } from "../../tickets";
import Paginator from "../../components/Paginator";
import PaymentLink from "../../components/PaymentLink";
import UnreadBadge from "../../components/UnreadBadge";
import TicketMessages from "../TicketMessages";
import { Field, Money, Section } from "../../components/TicketParts";
import { CompletePanel, PayoutsSection } from "./TicketPayouts";
import { KindFilterControl, PriceHeader } from "./listControls";
import type { KindFilter, PriceSort } from "./listSort";

const PAGE_SIZE = 50;
const serverSort: Record<PriceSort, TicketSort> = { none: "Newest", desc: "PriceHighest", asc: "PriceLowest" };

// every ticket, in one section per status; each section pages through its tickets 50 at a time on the server
export default function AdminOrders() {
  const { can } = useAuth();
  const [filter, setFilter] = useState<OrderStatus | "all" | "removed">("all");
  const [kind, setKind] = useState<KindFilter>("all");
  const [sort, setSort] = useState<PriceSort>("none");
  // only tickets with a refund request waiting for an answer
  const [refundsOnly, setRefundsOnly] = useState(false);
  const removed = filter === "removed";
  const [summary, setSummary] = useState<AdminOrderSummaryDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<AdminOrderDto | null>(null);
  // bumped after a change or Refresh, so the summary and every section load again
  const [version, setVersion] = useState(0);

  useEffect(() => {
    adminClient.getOrderSummary(kind === "all" ? null : kind, refundsOnly, removed)
      .then((s) => { setSummary(s); setError(null); })
      .catch((e) => setError(errorMessage(e)));
  }, [kind, refundsOnly, removed, version]);

  const refresh = () => setVersion((v) => v + 1);
  const changed = (updated: AdminOrderDto) => {
    setOpen(updated);
    refresh();
  };

  // straight from the list, without opening the ticket
  function remove(o: AdminOrderDto) {
    if (!confirmRemove(o)) return;
    setError(null);
    adminClient.removeOrder({ trackingCode: o.trackingCode }).then(refresh).catch((e) => setError(errorMessage(e)));
  }

  const count = (s: OrderStatus) => summary?.counts?.[s] ?? 0;
  const sections = orderStatuses.filter((s) => (filter === "all" || removed || filter === s) && count(s) > 0);
  const total = orderStatuses.reduce((n, s) => n + count(s), 0);
  const totals = [
    { label: "Paid revenue", value: summary?.paidRevenue },
    { label: "Coach earnings", value: summary?.coachEarnings },
    { label: "Advertiser earnings", value: summary?.advertiserEarnings },
    { label: "Site earnings", value: summary?.siteEarnings },
    { label: "Refunded", value: summary?.refunded },
  ].filter((t) => t.label !== "Refunded" || !!t.value);

  return (
    <Flex direction="column" gap="4">
      <Flex gap="3" align="center" wrap="wrap">
        <Text size="2">Show</Text>
        <Select.Root value={filter} onValueChange={(v) => setFilter(v as typeof filter)}>
          <Select.Trigger />
          <Select.Content>
            <Select.Item value="all">All tickets</Select.Item>
            {orderStatuses.map((s) => <Select.Item key={s} value={s}>{statusLabel[s]} {!removed && ` (${count(s)})`}</Select.Item>)}
            <Select.Item value="removed">Removed ({summary?.removed ?? 0})</Select.Item>
          </Select.Content>
        </Select.Root>
        <KindFilterControl value={kind} onChange={setKind} />
        <Button variant="soft" size="1" onClick={refresh}>Refresh</Button>
        {can(P.adminCustomTickets) && (
          <Button asChild size="1"><RouterLink to="/order?for=customer&custom=1">New custom ticket</RouterLink></Button>
        )}
      </Flex>

      {(!!summary?.pendingRefundRequests || refundsOnly) && (
        <Callout.Root color="amber">
          <Flex align="center" justify="between" gap="3" wrap="wrap" width="100%">
            <Callout.Text>
              {summary?.pendingRefundRequests
                ? `${summary.pendingRefundRequests} refund request${summary.pendingRefundRequests === 1 ? "" : "s"} waiting for an answer.`
                : "No refund requests waiting."}
            </Callout.Text>
            <Button size="1" variant="soft" color="amber" onClick={() => setRefundsOnly((v) => !v)}>
              {refundsOnly ? "Show all tickets" : "Show only those"}
            </Button>
          </Flex>
        </Callout.Root>
      )}

      {removed && <Text size="2" color="gray">Tickets you removed. Their records are kept; open one to put it back.</Text>}

      {total > 0 && !removed && (
        <Flex gap="3" wrap="wrap">
          {totals.map((t) => (
            <Card key={t.label} size="1" className="min-w-40">
              <Text as="div" size="1" color="gray">{t.label}</Text>
              <Text as="div" size="5" weight="bold">{formatPrice(t.value ?? 0)}</Text>
            </Card>
          ))}
          <Text size="1" color="gray" className="self-end">
            Paid, not cancelled tickets{kind === "all" ? "" : ` (${kindLabel[kind]} only)`}. Earnings are before Stripe's fees.
          </Text>
        </Flex>
      )}

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!summary && !error && <Text color="gray">Loading tickets…</Text>}
      {summary && sections.length === 0 && <Text color="gray">No tickets{kind === "all" && filter === "all" ? "" : " match"}.</Text>}

      {sections.map((s) => (
        <StatusSection key={s} status={s} total={count(s)} kind={kind} sort={sort} onSort={setSort} refundsOnly={refundsOnly}
          removed={removed} version={version} onManage={setOpen} onRemove={remove} />
      ))}

      <Dialog.Root open={open !== null} onOpenChange={(v) => { if (!v) setOpen(null); }}>
        <Dialog.Content maxWidth={open?.isCustom ? "720px" : "1120px"}>
          {open && <ManageTicket order={open} onChange={changed} />}
        </Dialog.Content>
      </Dialog.Root>
    </Flex>
  );
}

// one status's tickets, a page at a time
function StatusSection({ status, total, kind, sort, onSort, refundsOnly, removed, version, onManage, onRemove }: {
  status: OrderStatus;
  removed: boolean;
  refundsOnly: boolean;
  total: number;
  kind: KindFilter;
  sort: PriceSort;
  onSort: (s: PriceSort) => void;
  version: number;
  onManage: (o: AdminOrderDto) => void;
  onRemove: (o: AdminOrderDto) => void;
}) {
  const [page, setPage] = useState(1);
  const [data, setData] = useState<AdminOrderPageDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  // a new filter or sort starts again from the first page
  const filterKey = `${kind}|${sort}|${refundsOnly}|${removed}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setPage(1);
  }
  // a change can shrink the section below the current page
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const current = Math.min(page, lastPage);

  const load = useCallback(() => {
    adminClient.getOrders(status, kind === "all" ? null : kind, serverSort[sort], current, PAGE_SIZE, refundsOnly, removed)
      .then((d) => { setData(d); setError(null); })
      .catch((e) => setError(errorMessage(e)));
  }, [status, kind, sort, current, refundsOnly, removed]);

  useEffect(load, [load, version]);

  // opening a ticket shows its messages, so its "new" badge goes away
  function manage(o: AdminOrderDto) {
    setData((d) => d && { ...d, items: d.items?.map((x) => (x.trackingCode === o.trackingCode ? { ...x, unreadMessages: 0 } : x)) });
    onManage(o);
  }

  return (
    <Flex direction="column" gap="2">
      <Flex align="center" gap="2">
        <Badge size="2" color={statusColor[status]}>{statusLabel[status]}</Badge>
        <Text size="2" color="gray">{total} ticket{total === 1 ? "" : "s"}</Text>
      </Flex>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      <Table.Root variant="surface">
        <Table.Header>
          <Table.Row>
            <Table.ColumnHeaderCell>Ticket</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell>Customer</Table.ColumnHeaderCell>
            <PriceHeader sort={sort} onChange={onSort} />
            <Table.ColumnHeaderCell>Earnings</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell>Coach</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell />
          </Table.Row>
        </Table.Header>
        <Table.Body>
          {!data && (
            <Table.Row><Table.Cell colSpan={7}><Text color="gray">Loading…</Text></Table.Cell></Table.Row>
          )}
          {data?.items?.map((o) => {
            const pending = o.requests?.filter((r) => r.status === "Pending").length ?? 0;
            return (
              <Table.Row key={o.trackingCode} className="cursor-pointer transition-colors hover:bg-white/[0.04]"
                onClick={() => manage(o)}>
                <Table.Cell>
                  <Flex gap="2" align="center">
                    <span className="font-mono">{o.reference}</span>
                    {!o.isCustom && <UnreadBadge count={o.unreadMessages} />}
                  </Flex>
                  <Text as="div" size="1" color="gray">{formatDate(o.createdAt)}</Text>
                </Table.Cell>
                <Table.Cell>{o.serviceName}, {describeTicket(o)}</Table.Cell>
                <Table.Cell>
                  <Text as="div">{o.customerName}</Text>
                  <Text as="div" size="1" color="gray">{o.discordId}</Text>
                </Table.Cell>
                <Table.Cell>
                  {formatPrice(o.quotedPrice)}{" "}
                  {o.paidAt ? <Badge color="green">paid</Badge> : <Badge color="amber">unpaid</Badge>}
                  {!!o.refundedAmount && <Text as="div" size="1" color="amber">refunded {formatPrice(o.refundedAmount)}</Text>}
                  {o.refundRequestStatus === "Pending" && <Badge color="red" mt="1">Refund requested</Badge>}
                  {o.disputeStatus && !["won", "lost", "warning_closed"].includes(o.disputeStatus) &&
                    <Badge color="red" mt="1">Chargeback</Badge>}
                </Table.Cell>
                <Table.Cell>
                  <Text as="div" size="1">Coach {formatPrice(o.boosterEarning)}</Text>
                  <Text as="div" size="1" color="gray">
                    {o.advertiserName ? `${o.advertiserName} ${formatPrice(o.advertiserEarning)}` : "No advertiser"}
                  </Text>
                </Table.Cell>
                <Table.Cell>
                  {o.coachFinishedAt && o.status === "InProgress" && <Badge color="blue" mb="1">Coach finished</Badge>}
                  {o.boosterName && <Text as="div">{o.boosterName}</Text>}
                  {missingCoaches(o) > 0 && (pending > 0
                    ? <Badge color="amber">{pending} request{pending === 1 ? "" : "s"}</Badge>
                    : o.boosterName ? <Badge color="gray">Needs a second coach</Badge>
                    : <Text color="gray">—</Text>)}
                </Table.Cell>
                <Table.Cell>
                  {/* the whole row opens the ticket; this button is the keyboard way in */}
                  <Flex direction="column" gap="2" align="start">
                    <Button size="1" variant="soft" onClick={(e) => { e.stopPropagation(); manage(o); }}>Open</Button>
                    {/* the opened ticket shows the whole link, to copy by hand */}
                    {needsPaymentLink(o) && <CopyLink trackingCode={o.trackingCode!} onRefused={() => manage(o)} />}
                    {!removed && (o.status === "AwaitingPayment" || o.status === "Cancelled") && (
                      <Button size="1" variant="ghost" color="red" onClick={(e) => { e.stopPropagation(); onRemove(o); }}>Remove</Button>
                    )}
                  </Flex>
                </Table.Cell>
              </Table.Row>
            );
          })}
        </Table.Body>
      </Table.Root>
      <Paginator page={current} pageSize={PAGE_SIZE} total={data?.total ?? total} onChange={setPage} />
    </Flex>
  );
}

function confirmRemove(o: AdminOrderDto) {
  return confirm(`Remove ticket ${o.reference} (${o.customerName}) from the list?${o.status === "AwaitingPayment"
    ? " It's unpaid, so it's cancelled and its payment link stops working."
    : o.paidAt ? " It also leaves the revenue figures. The customer still sees it." : ""} You can put it back from Show → Removed.`);
}

function ManageTicket({ order, onChange }: { order: AdminOrderDto; onChange: (o: AdminOrderDto) => void }) {
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function run(action: () => Promise<AdminOrderDto>) {
    setError(null);
    setBusy(true);
    try {
      onChange(await action());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function changeStatus(status: OrderStatus) {
    if (status === order.status) return;
    if (order.status === "AwaitingPayment" && status !== "Cancelled"
        && !confirm("This ticket hasn't been paid on the site. Mark it as paid outside the site?")) return;
    if (status === "Cancelled" && refundable(order) > 0
        && !confirm("This ticket was paid online. Use Refund below to give the money back. Cancel it without a refund?")) return;
    run(() => adminClient.setOrderStatus({ trackingCode: order.trackingCode, status }));
  }

  const left = refundable(order);

  return (
    <Flex direction="column" gap="4">
      {/* header: reference, what it is, and the status control */}
      <Flex justify="between" align="start" gap="4" wrap="wrap" pr="1">
        <div>
          <Dialog.Title mb="1" className="font-mono tracking-wide">Ticket {order.reference}</Dialog.Title>
          <Dialog.Description size="2" color="gray">
            {order.serviceName} · {describeTicket(order)}{order.guaranteedHours && ` (${timeGuarantee(order.guaranteedHours)!.toLowerCase()})`} · opened {formatDate(order.createdAt)}
          </Dialog.Description>
          <RouterLink to={`/admin/tickets/${order.trackingCode}/evidence`} target="_blank" className="text-sm underline text-white/70">
            Evidence &amp; paper trail ↗
          </RouterLink>
          {order.removedAt ? (
            <Flex mt="2" gap="3" align="center" wrap="wrap">
              <Badge color="gray">Removed {formatDate(order.removedAt)}</Badge>
              <Button size="1" variant="soft" disabled={busy} onClick={() => run(() => adminClient.putBackOrder({ trackingCode: order.trackingCode }))}>Put back on the list</Button>
            </Flex>
          ) : order.status !== "Open" && order.status !== "InProgress" && (
            <Button size="1" variant="ghost" color="red" ml="4" disabled={busy}
              onClick={() => { if (confirmRemove(order)) run(() => adminClient.removeOrder({ trackingCode: order.trackingCode })); }}>Remove ticket</Button>
          )}
        </div>
        <Flex direction="column" gap="1" align="end">
          <Text size="1" color="gray" className="uppercase tracking-wider">Status</Text>
          <Select.Root value={order.status} onValueChange={(v) => changeStatus(v as OrderStatus)}
            disabled={busy || (order.status === "Completed" && !!order.payouts?.length)}>
            <Select.Trigger color={order.status ? statusColor[order.status] : undefined} variant="soft" />
            <Select.Content>
              {/* a ticket that pays out is completed with its own button, which sends the money */}
              {orderStatuses.filter((s) => s !== "Completed" || !order.paysOut || order.status === s)
                .map((s) => <Select.Item key={s} value={s}>{statusLabel[s]}</Select.Item>)}
            </Select.Content>
          </Select.Root>
        </Flex>
      </Flex>

      {/* the ticket on the left, its conversation on the right; custom tickets have no messages */}
      <div className={`grid gap-4 items-start ${order.isCustom ? "" : "md:grid-cols-[minmax(0,1fr)_minmax(0,0.9fr)]"}`}>
      <Flex direction="column" gap="4" className="min-w-0">
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      {needsPaymentLink(order) && <div className="panel p-4"><PaymentLink trackingCode={order.trackingCode!} /></div>}

      {order.disputeStatus && <DisputeBanner order={order} />}

      {order.paysOut && order.status === "InProgress" && <CompletePanel order={order} busy={busy} onDone={onChange} />}

      {!order.paysOut && order.coachFinishedAt && order.status === "InProgress" && (
        <Callout.Root color="blue">
          <Flex align="center" justify="between" gap="3" wrap="wrap" width="100%">
            <Callout.Text>
              {order.boosterName} marked this finished on {formatDate(order.coachFinishedAt)}. Check with the customer, then:
            </Callout.Text>
            <Button size="1" disabled={busy}
              onClick={() => run(() => adminClient.setOrderStatus({ trackingCode: order.trackingCode, status: "Completed" }))}>
              Confirm completed
            </Button>
          </Flex>
        </Callout.Root>
      )}

      <RefundRequestPanel order={order} busy={busy} run={run} />

      <Section title="Customer">
        <Field label="Name">
          {order.customerName}
          <Text size="1" color="gray" ml="2">{order.buyerName ? "has an account" : "no account"}</Text>
        </Field>
        <Field label="Discord"><Code variant="ghost" size="2">{order.discordId}</Code></Field>
        {order.customDescription && (
          <Field label="What was sold"><span className="whitespace-pre-wrap">{order.customDescription}</span></Field>
        )}
        {order.characterUrl && (
          <Field label="Character">
            <Link href={order.characterUrl} target="_blank" rel="noopener noreferrer" size="2" className="break-all">{order.characterUrl}</Link>
          </Field>
        )}
        {order.notes && <Field label="Notes"><span className="whitespace-pre-wrap">{order.notes}</span></Field>}
        <Field label="Ticket page">
          <RouterLink className="underline" to={`/track/${order.trackingCode}`}>See it as the customer does</RouterLink>
        </Field>
        {order.isCustom && !needsPaymentLink(order) && (
          <Field label="Customer's ticket link"><CopyLink trackingCode={order.trackingCode!} /></Field>
        )}
      </Section>

      <Section title="Payment">
        <div className="grid gap-1.5 text-sm tabular-nums">
          {!!order.discountPercent && (
            <>
              <Money label="List price" value={order.listPrice} muted />
              <Money label={`Returning-customer discount (${order.discountPercent}%)`}
                value={-((order.listPrice ?? 0) - (order.quotedPrice ?? 0))} color="green" />
            </>
          )}
          <Money label="Customer pays" value={order.quotedPrice} strong />
          {!order.money && <>
          <div className="border-t border-white/10 my-1" />
          {order.paysOut && <Text size="1" color="gray">Estimated split, before Stripe's fee</Text>}
          <Money label={order.isCustom ? "Whoever opened it (full price)" : order.coachCount === 2 ? "Coaches (half each)" : "Coach"} value={order.boosterEarning} />
          <Money label={order.advertiserName ? `Advertiser · ${order.advertiserName}` : "Advertiser · none (came directly)"}
            value={order.advertiserEarning} muted={!order.advertiserName} />
          {!!order.siteEarning && <Money label="Site" value={order.siteEarning} />}
          </>}
          {!!order.refundedAmount && (
            <>
              <div className="border-t border-white/10 my-1" />
              <Money label={`Refunded · ${formatDate(order.refundedAt)}`} value={-(order.refundedAmount ?? 0)} color="amber" />
            </>
          )}
        </div>

        <div className="mt-4 grid gap-2">
          <Field label="Paid">
            {order.paidAt ? formatDate(order.paidAt) : <Badge color="amber">Not paid</Badge>}
            {!!order.refundedAmount && (
              <Badge color="amber" ml="2">{left > 0 ? "Partly refunded" : "Fully refunded"}</Badge>
            )}
          </Field>
          {order.stripePaymentIntentId && (
            <Field label="Stripe"><PaymentId id={order.stripePaymentIntentId} url={order.stripePaymentUrl} /></Field>
          )}
          {order.payPalCaptureId && (
            <Field label="PayPal"><PaymentId id={order.payPalCaptureId} /></Field>
          )}
          {order.paymentMethodType && (
            <Field label="Paid with"><PaymentMethod order={order} /></Field>
          )}
          {order.billingName && <Field label={order.payPalCaptureId ? "Payer" : "Cardholder"}>{order.billingName}</Field>}
          <Field label="Policy">
            {order.policyAcceptedAt
              ? <>Accepted {formatDate(order.policyAcceptedAt)} <Text color="gray">(version {order.policyVersion}{order.refundTermsAcceptedAt && ", refund terms ticked separately"})</Text></>
              : <Text color="gray">Not accepted yet</Text>}
          </Field>
        </div>

        {left > 0 && <RefundPanel order={order} busy={busy} run={run} />}
      </Section>

      {order.payPalCaptureId && !!order.boosterName && order.status !== "Cancelled" && (
        <Callout.Root color="amber">
          <Callout.Text>
            Paid with {order.paymentMethodType === "venmo" ? "Venmo" : "PayPal"}, so the money is in your PayPal account and
            the site can't pay {order.isCustom ? "whoever opened it" : "the coach or advertiser"} automatically. Send them their part yourself
            {" "}(PayPal's fee isn't taken off the amounts above).
          </Callout.Text>
        </Callout.Root>
      )}

      <PayoutsSection order={order} busy={busy} run={run} />

      <Section title="Coach">
        {order.agreementSignedAt && (
          <Field label="Agreement">
            <Badge color="green">Signed</Badge> <Text size="2" color="gray">by {order.agreementSignedName}, {formatDate(order.agreementSignedAt)}</Text>
          </Field>
        )}
        {order.boosterName ? (
          <Flex direction="column" gap="2">
            {order.coaches?.map((c) => <CoachOnTicket key={c.coachId} order={order} coach={c} busy={busy} run={run} />)}
            {missingCoaches(order) === 0 && <Field label="Discord group">
              {order.discordGroupReadyAt ? (
                <Badge color="green">Set up {formatDate(order.discordGroupReadyAt)}</Badge>
              ) : (
                <Flex direction="column" gap="2" align="start">
                  <Text size="2" color="gray">
                    {order.discordChannelUrl
                      ? <>The bot made the channel but couldn't add everyone. Add {order.discordId} and {order.boosterDiscordId ?? order.boosterName} to it, then:</>
                      : <>Make a Discord group with {order.discordId} and {order.boosterDiscordId ?? order.boosterName}, then:</>}
                  </Text>
                  <Button size="1" disabled={busy}
                    onClick={() => run(() => adminClient.markDiscordGroupReady({ trackingCode: order.trackingCode }))}>
                    Discord group is set up
                  </Button>
                </Flex>
              )}
            </Field>}
            {order.discordChannelUrl && (
              <Field label="Channel">
                <Link href={order.discordChannelUrl} target="_blank" rel="noopener noreferrer" size="2">Open in Discord ↗</Link>
              </Field>
            )}
          </Flex>
        ) : null}
        {order.formerCoaches?.map((c) => (
          <Text key={c.name} as="p" size="2" color="gray" mt="2">
            {c.name} was taken off on {formatDate(c.removedAt)}{!!c.minutes && ` after ${formatMinutes(c.minutes)}`} and earned {formatPrice(c.amount ?? 0)}.
          </Text>
        ))}
        {order.status === "Open" && order.coachCount === 2 && (
          <Text as="p" size="2" color="amber" my="2">
            3v3 takes two coaches. Approve {order.boosterName ? "one more" : "both"} to start the ticket.
          </Text>
        )}
        {missingCoaches(order) === 0 ? null : order.requests?.length ? (
          <Table.Root size="1">
            <Table.Header>
              <Table.Row>
                <Table.ColumnHeaderCell>Coach</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Discord</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Asked</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell />
              </Table.Row>
            </Table.Header>
            <Table.Body>
              {order.requests.map((r) => (
                <Table.Row key={r.id} align="center">
                  <Table.Cell>{r.boosterName}</Table.Cell>
                  <Table.Cell>{r.boosterDiscordId}</Table.Cell>
                  <Table.Cell>{formatDate(r.createdAt)}</Table.Cell>
                  <Table.Cell justify="end">
                    {r.status === "Pending" ? (
                      <Flex gap="2" justify="end">
                        <Button size="1" disabled={busy || order.status !== "Open"}
                          onClick={() => run(() => adminClient.decideRequest({ requestId: r.id, approve: true }))}>Approve</Button>
                        <Button size="1" variant="soft" color="gray" disabled={busy}
                          onClick={() => run(() => adminClient.decideRequest({ requestId: r.id, approve: false }))}>Decline</Button>
                      </Flex>
                    ) : <Badge color={r.status === "Approved" ? "green" : "gray"}>{r.status}</Badge>}
                  </Table.Cell>
                </Table.Row>
              ))}
            </Table.Body>
          </Table.Root>
        ) : (
          <Text size="2" color="gray">
            {order.status === "Open" ? "No coach has asked for it yet."
              : order.status === "AwaitingPayment" ? "Coaches can ask for it once it's paid."
              : "No coach was assigned."}
          </Text>
        )}
      </Section>
      </Flex>

      {!order.isCustom && (
        <div className="min-w-0 md:sticky md:top-0">
          <TicketMessages trackingCode={order.trackingCode} closed={order.status === "Cancelled"}
            hint="Talk with the customer and their coach here. New messages show up on their own." />
        </div>
      )}
      </div>

      <Flex justify="end"><Dialog.Close><Button variant="soft" color="gray">Close</Button></Dialog.Close></Flex>
    </Flex>
  );
}

// a custom ticket the customer still has to pay for; a bank payment that's clearing is already on its way
const needsPaymentLink = (o: AdminOrderDto) => !!o.isCustom && o.status === "AwaitingPayment" && !o.paymentProcessing;

// copies the link to the customer's ticket page; shows it to copy by hand if the browser refuses
function CopyLink({ trackingCode, onRefused }: { trackingCode: string; onRefused?: () => void }) {
  const link = `${window.location.origin}/track/${trackingCode}`;
  const [result, setResult] = useState<"copied" | "refused" | null>(null);

  async function copy() {
    try {
      await navigator.clipboard.writeText(link);
      setResult("copied");
      setTimeout(() => setResult(null), 2000);
    } catch {
      if (onRefused) onRefused();
      else setResult("refused");
    }
  }

  if (result === "refused") return <span className="select-all break-all">{link}</span>;
  return (
    <Button size="1" variant="soft" color="gray" className="!whitespace-nowrap" onClick={(e) => { e.stopPropagation(); copy(); }}>
      {result === "copied" ? "Copied" : "Copy link"}
    </Button>
  );
}

// coaches still to be approved: 3v3 takes two
const missingCoaches = (o: AdminOrderDto) => (o.coachCount ?? 1) - (o.coaches?.length ?? 0);

// one coach on the ticket, what they earn from it, and taking them off
function CoachOnTicket({ order, coach, busy, run }: {
  order: AdminOrderDto;
  coach: TicketCoachDto;
  busy: boolean;
  run: (action: () => Promise<AdminOrderDto>) => Promise<void>;
}) {
  return (
    <div className="border-b border-white/10 pb-3">
      <Field label="Coach">{coach.name}</Field>
      <Field label="Discord"><Code variant="ghost" size="2">{coach.discordId ?? "not set"}</Code></Field>
      <Field label="Earns">
        {formatPrice(coach.share ?? 0)}{order.paysOut && !order.money && <Text color="gray"> before Stripe's fee</Text>}
        {!!coach.minutesHeld && <Text color="gray"> · {formatMinutes(coach.minutesHeld)} logged so far</Text>}
      </Field>
      {order.paysOut && order.status !== "Completed" && order.status !== "Cancelled" && !coach.payoutsReady && (
        <Field label="Payouts"><Badge color="amber">Stripe setup not finished</Badge></Field>
      )}
      {(order.status === "Open" || order.status === "InProgress") && !order.isCustom && (
        <ChangeCoach order={order} coach={coach} busy={busy} run={run} />
      )}
    </div>
  );
}

// the customer needs another coach: take this one off, and the ticket goes back to the coaches' board
function ChangeCoach({ order, coach, busy, run }: {
  order: AdminOrderDto;
  coach: TicketCoachDto;
  busy: boolean;
  run: (action: () => Promise<AdminOrderDto>) => Promise<void>;
}) {
  const [asking, setAsking] = useState(false);
  const [reason, setReason] = useState("");
  // only asked for when it can't be worked out from the hours
  const [amount, setAmount] = useState("");
  const byHour = coach.completedPay != null;
  const left = coach.share ?? 0;
  const amountOk = byHour || (amount !== "" && Number(amount) >= 0 && Number(amount) <= left);

  if (!asking) {
    return <Button size="1" variant="soft" color="gray" className="self-start" mt="2" onClick={() => setAsking(true)}>Change coach…</Button>;
  }
  return (
    <Flex direction="column" gap="2" mt="2" pt="3" className="border-t border-white/10">
      <Text size="2" weight="bold">Take {coach.name} off this ticket?</Text>
      <Text size="2" color="gray" className="text-pretty">
        The ticket goes back to the coaches' board, and you approve the next coach here. Anyone else who had asked for it is
        waiting again. Logged sessions stay on record, and the customer and {coach.name} are emailed.
      </Text>
      <Text size="2" color="amber" className="text-pretty">
        {byHour
          ? <>{coach.name} gets {formatPrice(coach.completedPay ?? 0)} for {formatMinutes(coach.minutesHeld ?? 0)} logged, and
              the next coach gets the other {formatPrice(left - (coach.completedPay ?? 0))}. Make sure all their sessions are
              logged first: they can't log any afterwards. Sessions the customer said didn't happen don't count.</>
          : <>This ticket isn't sold by the hour, so enter what {coach.name} gets for the work they did, up to {formatPrice(left)}. The next coach gets the rest.</>}
      </Text>
      {!byHour && (
        <TextField.Root type="number" min={0} max={left} step="0.01" value={amount} className="w-32" aria-label="What they get"
          onChange={(e) => setAmount(e.target.value)}><TextField.Slot>$</TextField.Slot></TextField.Root>
      )}
      <TextField.Root value={reason} maxLength={300} onChange={(e) => setReason(e.target.value)}
        aria-label="Reason" placeholder="Reason, for the ticket's record (not shown to the customer)" />
      <Flex gap="2">
        <Button size="1" color="red" disabled={busy || reason.trim().length < 3 || !amountOk}
          onClick={() => run(() => adminClient.removeCoach({
            trackingCode: order.trackingCode, coachId: coach.coachId, reason: reason.trim(), amount: byHour ? undefined : Number(amount),
          }))}>
          Take off the ticket
        </Button>
        <Button size="1" variant="soft" color="gray" onClick={() => setAsking(false)}>Keep {coach.name}</Button>
      </Flex>
    </Flex>
  );
}

// "Visa •••• 4242 (US) · 3D Secure ✓" or "Bank account •••• 6789 (ACH)"
export function PaymentMethod({ order }: { order: AdminOrderDto }) {
  if (order.paymentMethodType === "us_bank_account")
    return <Text size="2">Bank account •••• {order.paymentLast4} <Text color="gray">(ACH)</Text></Text>;
  if (order.paymentMethodType === "paypal" || order.paymentMethodType === "venmo")
    return <Text size="2">{order.paymentMethodType === "venmo" ? "Venmo" : "PayPal"}</Text>;
  if (order.paymentMethodType !== "card") return <Text size="2">{order.paymentMethodType}</Text>;
  const secure = order.threeDSecureResult === "authenticated" || order.threeDSecureResult === "attempt_acknowledged";
  return (
    <Flex gap="2" align="center" wrap="wrap">
      <Text size="2" className="capitalize">{order.cardBrand} •••• {order.paymentLast4}</Text>
      {order.cardCountry && <Text size="2" color="gray">({order.cardCountry})</Text>}
      <Badge color={secure ? "green" : "gray"} title="With 3D Secure the bank, not you, carries fraud chargebacks">
        3D Secure: {order.threeDSecureResult?.replace(/_/g, " ") ?? "not used"}
      </Badge>
    </Flex>
  );
}

// a chargeback on the ticket's payment, with its deadline and where to answer it
function DisputeBanner({ order }: { order: AdminOrderDto }) {
  const open = !["won", "lost", "warning_closed"].includes(order.disputeStatus ?? "");
  return (
    <Callout.Root color={open ? "red" : order.disputeStatus === "won" ? "green" : "gray"}>
      <Callout.Text>
        <strong>{order.payPalCaptureId ? "PayPal dispute" : "Chargeback"}: {order.disputeStatus?.replace(/_/g, " ")}</strong> · {formatPrice(order.disputeAmount ?? 0)} ·
        reason {order.disputeReason?.replace(/_/g, " ")}
        {open && order.disputeEvidenceDueBy && <> · evidence due {formatDate(order.disputeEvidenceDueBy)}</>}
        {" "}·{" "}
        <RouterLink className="underline" to={`/admin/tickets/${order.trackingCode}/evidence`} target="_blank">Evidence</RouterLink>
        {order.disputeUrl && <> · <Link href={order.disputeUrl} target="_blank" rel="noopener noreferrer">Open in {order.payPalCaptureId ? "PayPal" : "Stripe"} ↗</Link></>}
      </Callout.Text>
    </Callout.Root>
  );
}

// the Stripe or PayPal payment id, shortened, with copy; Stripe's also links to it in the dashboard
function PaymentId({ id, url }: { id: string; url?: string }) {
  const [copied, setCopied] = useState(false);
  const short = id.length > 18 ? `${id.slice(0, 10)}…${id.slice(-6)}` : id;
  return (
    <Flex align="center" gap="3" wrap="wrap">
      <Code size="2" variant="soft" title={id}>{short}</Code>
      <Button size="1" variant="ghost" color="gray" onClick={async () => {
        await navigator.clipboard.writeText(id);
        setCopied(true);
        setTimeout(() => setCopied(false), 1500);
      }}>
        {copied ? "Copied" : "Copy"}
      </Button>
      {url && <Link href={url} target="_blank" rel="noopener noreferrer" size="2">View in Stripe ↗</Link>}
    </Flex>
  );
}

// what's left to refund on a ticket paid through Stripe or PayPal
const refundable = (o: AdminOrderDto) =>
  o.paidAt && (o.stripePaymentIntentId || o.payPalCaptureId) ? Math.round(((o.quotedPrice ?? 0) - (o.refundedAmount ?? 0)) * 100) / 100 : 0;

// refund all or part of a payment, optionally cancelling the ticket
function RefundPanel({ order, busy, run }: {
  order: AdminOrderDto;
  busy: boolean;
  run: (action: () => Promise<AdminOrderDto>) => Promise<void>;
}) {
  const left = refundable(order);
  const [amount, setAmount] = useState(left.toFixed(2));
  const to = !order.payPalCaptureId ? "card" : order.paymentMethodType === "venmo" ? "Venmo account" : "PayPal account";
  const [cancel, setCancel] = useState(order.status !== "Cancelled");

  const sent = (order.payouts ?? []).filter((p) => p.status !== "Pending").reduce((n, p) => n + (p.amount ?? 0), 0);

  if (left <= 0) {
    return <Text size="2" color="gray">{order.refundedAmount ? "Fully refunded." : "Nothing to refund."}</Text>;
  }

  function submit() {
    const value = Number(amount);
    if (!(value > 0) || value > left) return;
    if (!confirm(`Refund ${formatPrice(value)} to the customer's ${to} through ${order.payPalCaptureId ? "PayPal" : "Stripe"}${cancel ? " and cancel the ticket" : ""}?${sent > 0 ? ` The ${formatPrice(sent)} already paid out isn't taken back.` : ""} This can't be undone.`)) return;
    run(() => adminClient.refundOrder({ trackingCode: order.trackingCode, amount: value, cancel }));
  }

  return (
    <Flex direction="column" gap="2" mt="4" pt="4" className="border-t border-white/10">
      <Text size="2" weight="bold">Refund</Text>
      <Text size="2" color="gray">
        Up to {formatPrice(left)} can go back to the customer's {to}. Refund part of it for unused hours or rating points
        not reached.
      </Text>
      {sent > 0 && (
        <Text size="2" color="amber" className="text-pretty">
          {formatPrice(sent)} was already paid to the coaches or advertiser. A refund doesn't take that back, so it comes out
          of the site's balance. To get it back, reverse the transfers in Stripe.
        </Text>
      )}
      <Flex gap="3" align="center" wrap="wrap">
        <TextField.Root type="number" min={0.01} max={left} step="0.01" value={amount} className="w-32"
          onChange={(e) => setAmount(e.target.value)}>
          <TextField.Slot>$</TextField.Slot>
        </TextField.Root>
        {order.status !== "Cancelled" && (
          <Text as="label" size="2">
            <Flex gap="2" align="center"><Checkbox checked={cancel} onCheckedChange={(v) => setCancel(v === true)} />Also cancel the ticket</Flex>
          </Text>
        )}
        <Button color="amber" disabled={busy || !(Number(amount) > 0) || Number(amount) > left} onClick={submit}>Refund</Button>
      </Flex>
    </Flex>
  );
}

// the customer's refund request: approve it by refunding below, or decline it with a reply they'll see
function RefundRequestPanel({ order, busy, run }: {
  order: AdminOrderDto;
  busy: boolean;
  run: (action: () => Promise<AdminOrderDto>) => Promise<void>;
}) {
  const [declining, setDeclining] = useState(false);
  const [reply, setReply] = useState("");
  const status = order.refundRequestStatus;
  if (!status) return null;

  if (status !== "Pending") {
    return (
      <Text size="2" color="gray">
        Last refund request ({formatDate(order.refundRequestedAt)}):{" "}
        {status === "Refunded" ? "answered with a refund" : <>declined, replied “{order.refundRequestReply}”</>}
        {" "}on {formatDate(order.refundRequestDecidedAt)}.
      </Text>
    );
  }

  return (
    <Callout.Root color="red">
      <Flex direction="column" gap="2" width="100%">
        <Callout.Text>
          <strong>Refund requested</strong> on {formatDate(order.refundRequestedAt)}. The customer wrote:
        </Callout.Text>
        <Text as="p" size="2" className="whitespace-pre-wrap">“{order.refundRequestReason}”</Text>
        <Text size="1" color="gray">
          To approve it, refund all or part of the payment below; that answers the request and emails the buyer. Or:
        </Text>
        {!declining ? (
          <Button size="1" variant="soft" color="gray" className="self-start" onClick={() => setDeclining(true)}>Decline…</Button>
        ) : (
          <Flex direction="column" gap="2">
            <TextArea rows={3} maxLength={1000} value={reply} onChange={(e) => setReply(e.target.value)}
              placeholder="Your reply to the customer: why it isn't refunded, and what happens next." />
            <Flex gap="2">
              <Button size="1" color="red" disabled={busy || !reply.trim()}
                onClick={() => run(() => adminClient.declineRefundRequest({ trackingCode: order.trackingCode, reply }))}>
                Decline and send reply
              </Button>
              <Button size="1" variant="soft" color="gray" onClick={() => setDeclining(false)}>Cancel</Button>
            </Flex>
          </Flex>
        )}
      </Flex>
    </Callout.Root>
  );
}
