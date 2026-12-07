import { useCallback, useEffect, useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Callout, Card, Code, DataList, Dialog, Flex, Link, Select, Table, Text } from "@radix-ui/themes";
import type { AdminOrderDto, OrderStatus } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { orderStatuses, statusColor, statusLabel } from "../../orderStatus";
import { describeTicket, formatDate } from "../../tickets";

export default function AdminOrders() {
  const [filter, setFilter] = useState<OrderStatus | "all">("all");
  const [orders, setOrders] = useState<AdminOrderDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<string | null>(null);

  const load = useCallback(() => {
    adminClient.getOrders(filter === "all" ? null : filter)
      .then((o) => { setOrders(o); setError(null); })
      .catch((e) => setError(errorMessage(e)));
  }, [filter]);

  useEffect(load, [load]);

  const replace = (updated: AdminOrderDto) =>
    setOrders((list) => list?.map((o) => (o.trackingCode === updated.trackingCode ? updated : o)) ?? null);
  const current = orders?.find((o) => o.trackingCode === open) ?? null;

  // totals over the paid tickets in the list; cancelled ones are left out
  const paid = orders?.filter((o) => o.paidAt && o.status !== "Cancelled") ?? [];
  const sum = (f: (o: AdminOrderDto) => number | undefined) => paid.reduce((n, o) => n + (f(o) ?? 0), 0);
  const totals = [
    { label: "Paid revenue", value: sum((o) => o.quotedPrice) },
    { label: "Coach earnings", value: sum((o) => o.boosterEarning) },
    { label: "Advertiser earnings", value: sum((o) => o.advertiserEarning) },
  ];

  return (
    <Flex direction="column" gap="3">
      <Flex gap="3" align="center">
        <Text size="2">Show</Text>
        <Select.Root value={filter} onValueChange={(v) => setFilter(v as OrderStatus | "all")}>
          <Select.Trigger />
          <Select.Content>
            <Select.Item value="all">All tickets</Select.Item>
            {orderStatuses.map((s) => <Select.Item key={s} value={s}>{statusLabel[s]}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <Button variant="soft" size="1" onClick={load}>Refresh</Button>
      </Flex>

      {!!orders?.length && (
        <Flex gap="3" wrap="wrap">
          {totals.map((t) => (
            <Card key={t.label} size="1" className="min-w-44">
              <Text as="div" size="1" color="gray">{t.label}</Text>
              <Text as="div" size="5" weight="bold">{formatPrice(t.value)}</Text>
            </Card>
          ))}
          <Text size="1" color="gray" className="self-end">Paid, not cancelled tickets in this list.</Text>
        </Flex>
      )}

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!orders && !error && <Text color="gray">Loading tickets…</Text>}
      {orders?.length === 0 && <Text color="gray">No tickets.</Text>}

      {!!orders?.length && (
        <Table.Root variant="surface">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>Ticket</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Customer</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Price</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Earnings</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Coach</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Status</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell />
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {orders.map((o) => {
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
                  </Table.Cell>
                  <Table.Cell>
                    <Text as="div" size="1">Coach {formatPrice(o.boosterEarning)}</Text>
                    <Text as="div" size="1" color="gray">
                      {o.advertiserName ? `${o.advertiserName} ${formatPrice(o.advertiserEarning)}` : "No advertiser"}
                    </Text>
                  </Table.Cell>
                  <Table.Cell>
                    {o.boosterName ?? (pending > 0
                      ? <Badge color="amber">{pending} request{pending === 1 ? "" : "s"}</Badge>
                      : <Text color="gray">—</Text>)}
                  </Table.Cell>
                  <Table.Cell>{o.status && <Badge color={statusColor[o.status]}>{statusLabel[o.status]}</Badge>}</Table.Cell>
                  <Table.Cell><Button size="1" variant="soft" onClick={() => setOpen(o.trackingCode!)}>Manage</Button></Table.Cell>
                </Table.Row>
              );
            })}
          </Table.Body>
        </Table.Root>
      )}

      <Dialog.Root open={current !== null} onOpenChange={(v) => { if (!v) setOpen(null); }}>
        <Dialog.Content maxWidth="640px">
          {current && <ManageTicket order={current} onChange={replace} />}
        </Dialog.Content>
      </Dialog.Root>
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
                  Make a Discord group with {order.discordId} and {order.boosterDiscordId ?? order.boosterName}, then:
                </Text>
                <Button size="1" disabled={busy}
                  onClick={() => run(() => adminClient.markDiscordGroupReady({ trackingCode: order.trackingCode }))}>
                  Discord group is set up
                </Button>
              </Flex>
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
