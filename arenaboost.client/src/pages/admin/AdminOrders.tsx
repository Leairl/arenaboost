import { useCallback, useEffect, useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Callout, Card, Checkbox, Code, DataList, Dialog, Flex, Link, Select, Table, Text, TextField } from "@radix-ui/themes";
import type { AdminOrderDto, AdminOrderPageDto, AdminOrderSummaryDto, OrderStatus, TicketSort } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { orderStatuses, statusColor, statusLabel } from "../../orderStatus";
import { describeTicket, formatDate } from "../../tickets";
import Paginator from "../../components/Paginator";
import { KindFilterControl, PriceHeader } from "./listControls";
import type { KindFilter, PriceSort } from "./listSort";

const PAGE_SIZE = 50;
const serverSort: Record<PriceSort, TicketSort> = { none: "Newest", desc: "PriceHighest", asc: "PriceLowest" };

// every ticket, in one section per status; each section pages through its tickets 50 at a time on the server
export default function AdminOrders() {
  const [filter, setFilter] = useState<OrderStatus | "all">("all");
  const [kind, setKind] = useState<KindFilter>("all");
  const [sort, setSort] = useState<PriceSort>("none");
  const [summary, setSummary] = useState<AdminOrderSummaryDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<AdminOrderDto | null>(null);
  // bumped after a change or Refresh, so the summary and every section load again
  const [version, setVersion] = useState(0);

  useEffect(() => {
    adminClient.getOrderSummary(kind === "all" ? null : kind)
      .then((s) => { setSummary(s); setError(null); })
      .catch((e) => setError(errorMessage(e)));
  }, [kind, version]);

  const refresh = () => setVersion((v) => v + 1);
  const changed = (updated: AdminOrderDto) => {
    setOpen(updated);
    refresh();
  };

  const count = (s: OrderStatus) => summary?.counts?.[s] ?? 0;
  const sections = orderStatuses.filter((s) => (filter === "all" || filter === s) && count(s) > 0);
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
        <Select.Root value={filter} onValueChange={(v) => setFilter(v as OrderStatus | "all")}>
          <Select.Trigger />
          <Select.Content>
            <Select.Item value="all">All tickets</Select.Item>
            {orderStatuses.map((s) => <Select.Item key={s} value={s}>{statusLabel[s]} ({count(s)})</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <KindFilterControl value={kind} onChange={setKind} />
        <Button variant="soft" size="1" onClick={refresh}>Refresh</Button>
      </Flex>

      {total > 0 && (
        <Flex gap="3" wrap="wrap">
          {totals.map((t) => (
            <Card key={t.label} size="1" className="min-w-40">
              <Text as="div" size="1" color="gray">{t.label}</Text>
              <Text as="div" size="5" weight="bold">{formatPrice(t.value ?? 0)}</Text>
            </Card>
          ))}
          <Text size="1" color="gray" className="self-end">
            Paid, not cancelled tickets{kind === "all" ? "" : ` (${kind === "Hourly" ? "hourly" : "guaranteed"} only)`}.
          </Text>
        </Flex>
      )}

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!summary && !error && <Text color="gray">Loading tickets…</Text>}
      {summary && sections.length === 0 && <Text color="gray">No tickets{kind === "all" && filter === "all" ? "" : " match"}.</Text>}

      {sections.map((s) => (
        <StatusSection key={s} status={s} total={count(s)} kind={kind} sort={sort} onSort={setSort}
          version={version} onManage={setOpen} />
      ))}

      <Dialog.Root open={open !== null} onOpenChange={(v) => { if (!v) setOpen(null); }}>
        <Dialog.Content maxWidth="640px">
          {open && <ManageTicket order={open} onChange={changed} />}
        </Dialog.Content>
      </Dialog.Root>
    </Flex>
  );
}

// one status's tickets, a page at a time
function StatusSection({ status, total, kind, sort, onSort, version, onManage }: {
  status: OrderStatus;
  total: number;
  kind: KindFilter;
  sort: PriceSort;
  onSort: (s: PriceSort) => void;
  version: number;
  onManage: (o: AdminOrderDto) => void;
}) {
  const [page, setPage] = useState(1);
  const [data, setData] = useState<AdminOrderPageDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  // a new filter or sort starts again from the first page
  const [shownFor, setShownFor] = useState(`${kind}|${sort}`);
  if (shownFor !== `${kind}|${sort}`) {
    setShownFor(`${kind}|${sort}`);
    setPage(1);
  }
  // a change can shrink the section below the current page
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const current = Math.min(page, lastPage);

  const load = useCallback(() => {
    adminClient.getOrders(status, kind === "all" ? null : kind, serverSort[sort], current, PAGE_SIZE)
      .then((d) => { setData(d); setError(null); })
      .catch((e) => setError(errorMessage(e)));
  }, [status, kind, sort, current]);

  useEffect(load, [load, version]);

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
              <Table.Row key={o.trackingCode}>
                <Table.Cell>
                  {o.reference}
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
                </Table.Cell>
                <Table.Cell>
                  <Text as="div" size="1">Coach {formatPrice(o.boosterEarning)}</Text>
                  <Text as="div" size="1" color="gray">
                    {o.advertiserName ? `${o.advertiserName} ${formatPrice(o.advertiserEarning)}` : "No advertiser"}
                  </Text>
                </Table.Cell>
                <Table.Cell>
                  {o.coachFinishedAt && o.status === "InProgress" && <Badge color="blue" mb="1">Coach finished</Badge>}
                  {o.boosterName ?? (pending > 0
                    ? <Badge color="amber">{pending} request{pending === 1 ? "" : "s"}</Badge>
                    : <Text color="gray">—</Text>)}
                </Table.Cell>
                <Table.Cell><Button size="1" variant="soft" onClick={() => onManage(o)}>Manage</Button></Table.Cell>
              </Table.Row>
            );
          })}
        </Table.Body>
      </Table.Root>
      <Paginator page={current} pageSize={PAGE_SIZE} total={data?.total ?? total} onChange={setPage} />
    </Flex>
  );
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
        && !confirm("This ticket hasn't been paid through Stripe. Mark it as paid outside the site?")) return;
    if (status === "Cancelled" && refundable(order) > 0
        && !confirm("This ticket was paid through Stripe. Use Refund below to give the money back. Cancel it without a refund?")) return;
    run(() => adminClient.setOrderStatus({ trackingCode: order.trackingCode, status }));
  }

  return (
    <Flex direction="column" gap="4">
      <Dialog.Title mb="0">Ticket {order.reference}</Dialog.Title>

      <DataList.Root size="2">
        <DataList.Item>
          <DataList.Label>Service</DataList.Label>
          <DataList.Value>{order.serviceName}, {describeTicket(order)}</DataList.Value>
        </DataList.Item>
        <DataList.Item>
          <DataList.Label>Customer</DataList.Label>
          <DataList.Value>
            {order.customerName}, Discord <strong className="ml-1">{order.discordId}</strong>
            {order.buyerName ? "" : " (no account)"}
          </DataList.Value>
        </DataList.Item>
        <DataList.Item>
          <DataList.Label>Character</DataList.Label>
          <DataList.Value>
            <Link href={order.characterUrl} target="_blank" rel="noopener noreferrer" className="break-all">{order.characterUrl}</Link>
          </DataList.Value>
        </DataList.Item>
        {order.notes && (
          <DataList.Item>
            <DataList.Label>Notes</DataList.Label>
            <DataList.Value>{order.notes}</DataList.Value>
          </DataList.Item>
        )}
        <DataList.Item>
          <DataList.Label>Price</DataList.Label>
          <DataList.Value>
            {formatPrice(order.quotedPrice)}
            {!!order.discountPercent && <Text color="green"> ({order.discountPercent}% off {formatPrice(order.listPrice)})</Text>}
            : coach {formatPrice(order.boosterEarning)}
            {order.advertiserName
              ? <>, advertiser {order.advertiserName} {formatPrice(order.advertiserEarning)}</>
              : <Text color="gray">, no advertiser (customer came directly)</Text>}
            {!!order.siteEarning && <>, site {formatPrice(order.siteEarning)}</>}
          </DataList.Value>
        </DataList.Item>
        <DataList.Item>
          <DataList.Label>Paid</DataList.Label>
          <DataList.Value>{order.paidAt ? formatDate(order.paidAt) : "Not yet"}</DataList.Value>
        </DataList.Item>
        {order.stripePaymentIntentId && (
          <DataList.Item>
            <DataList.Label>Stripe payment</DataList.Label>
            <DataList.Value><StripePayment id={order.stripePaymentIntentId} url={order.stripePaymentUrl} /></DataList.Value>
          </DataList.Item>
        )}
        {!!order.refundedAmount && (
          <DataList.Item>
            <DataList.Label>Refunded</DataList.Label>
            <DataList.Value>
              <Text color="amber">{formatPrice(order.refundedAmount)}</Text>
              <Text color="gray" className="ml-2">{formatDate(order.refundedAt)}</Text>
            </DataList.Value>
          </DataList.Item>
        )}
        <DataList.Item>
          <DataList.Label>Policy accepted</DataList.Label>
          <DataList.Value>
            {order.policyAcceptedAt ? `${formatDate(order.policyAcceptedAt)} (version ${order.policyVersion})` : "Not yet"}
          </DataList.Value>
        </DataList.Item>
        <DataList.Item>
          <DataList.Label>Ticket page</DataList.Label>
          <DataList.Value>
            <RouterLink className="underline" to={`/track/${order.trackingCode}`}>Open (messages)</RouterLink>
          </DataList.Value>
        </DataList.Item>
      </DataList.Root>

      <Flex direction="column" gap="2">
        <Text weight="bold">Coach</Text>
        {order.boosterName ? (
          <Flex direction="column" gap="2">
            <Text>
              {order.boosterName}, Discord <strong>{order.boosterDiscordId ?? "not set"}</strong>
            </Text>
            {order.discordGroupReadyAt ? (
              <Badge color="green" className="self-start">Discord group set up {formatDate(order.discordGroupReadyAt)}</Badge>
            ) : (
              <Flex gap="2" align="center" wrap="wrap">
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
            {order.discordChannelUrl && (
              <Link href={order.discordChannelUrl} target="_blank" rel="noopener noreferrer" size="2">Open the ticket's Discord channel ↗</Link>
            )}
          </Flex>
        ) : order.requests?.length ? (
          <Table.Root size="1">
            <Table.Body>
              {order.requests.map((r) => (
                <Table.Row key={r.id}>
                  <Table.Cell>{r.boosterName}</Table.Cell>
                  <Table.Cell>{r.boosterDiscordId}</Table.Cell>
                  <Table.Cell>{formatDate(r.createdAt)}</Table.Cell>
                  <Table.Cell>
                    {r.status === "Pending" ? (
                      <Flex gap="2">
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
            {order.status === "Open" ? "No coach has asked for it yet." : "Coaches can ask for it once it's paid."}
          </Text>
        )}
      </Flex>

      {order.coachFinishedAt && order.status === "InProgress" && (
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

      {order.stripePaymentIntentId && <RefundPanel order={order} busy={busy} run={run} />}

      <Flex gap="3" align="center">
        <Text weight="bold">Status</Text>
        <Select.Root value={order.status} onValueChange={(v) => changeStatus(v as OrderStatus)} disabled={busy}>
          <Select.Trigger color={order.status ? statusColor[order.status] : undefined} variant="soft" />
          <Select.Content>
            {orderStatuses.map((s) => <Select.Item key={s} value={s}>{statusLabel[s]}</Select.Item>)}
          </Select.Content>
        </Select.Root>
      </Flex>

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      <Flex justify="end"><Dialog.Close><Button variant="soft" color="gray">Close</Button></Dialog.Close></Flex>
    </Flex>
  );
}

// the Stripe payment id, shortened, with copy and a link to it in the Stripe dashboard
function StripePayment({ id, url }: { id: string; url?: string }) {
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

// what's left to refund on a Stripe-paid ticket
const refundable = (o: AdminOrderDto) =>
  o.paidAt && o.stripePaymentIntentId ? Math.round(((o.quotedPrice ?? 0) - (o.refundedAmount ?? 0)) * 100) / 100 : 0;

// refund all or part of a Stripe payment, optionally cancelling the ticket
function RefundPanel({ order, busy, run }: {
  order: AdminOrderDto;
  busy: boolean;
  run: (action: () => Promise<AdminOrderDto>) => Promise<void>;
}) {
  const left = refundable(order);
  const [amount, setAmount] = useState(left.toFixed(2));
  const [cancel, setCancel] = useState(order.status !== "Cancelled");

  if (left <= 0) {
    return <Text size="2" color="gray">{order.refundedAmount ? "Fully refunded." : "Nothing to refund."}</Text>;
  }

  function submit() {
    const value = Number(amount);
    if (!(value > 0) || value > left) return;
    if (!confirm(`Refund ${formatPrice(value)} to the customer's card through Stripe${cancel ? " and cancel the ticket" : ""}? This can't be undone.`)) return;
    run(() => adminClient.refundOrder({ trackingCode: order.trackingCode, amount: value, cancel }));
  }

  return (
    <Flex direction="column" gap="2" className="panel p-4">
      <Text weight="bold">Refund</Text>
      <Text size="2" color="gray">
        Up to {formatPrice(left)} can go back to the customer's card. Refund part of it for unused hours or rating points
        not reached.
      </Text>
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
