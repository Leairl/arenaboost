import { useEffect, useState } from "react";
import { Link } from "react-router";
import { Badge, Button, Callout, Flex, Table, Text } from "@radix-ui/themes";
import type { OrderStatusDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, orderClient } from "../api";
import { statusColor, statusLabel } from "../orderStatus";
import { describeTicket, formatDate } from "../tickets";
import PageHeader from "../components/PageHeader";
import UnreadBadge from "../components/UnreadBadge";
import Paginator from "../components/Paginator";
import { usePage } from "../hooks/usePage";

export default function MyTickets() {
  const [tickets, setTickets] = useState<OrderStatusDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const pager = usePage(tickets);

  useEffect(() => {
    orderClient.mine().then(setTickets).catch((e) => setError(errorMessage(e)));
  }, []);

  return (
    <Flex direction="column" gap="4">
      <PageHeader eyebrow="Buyer" title="My tickets" subtitle="Every ticket you've opened. Open one to pay, see its status or message us."
        actions={<Button asChild size="3"><Link to="/order">Open a ticket</Link></Button>} />
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!tickets && !error && <Text color="gray">Loading…</Text>}
      {tickets?.length === 0 && <Text color="gray">You haven't opened any tickets yet.</Text>}
      {!!tickets?.length && (
        <>
        <Table.Root variant="surface">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>Ticket</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Price</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Status</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Opened</Table.ColumnHeaderCell>
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {pager.slice.map((t) => (
              <Table.Row key={t.trackingCode}>
                <Table.Cell>
                  <Flex gap="2" align="center">
                    <Link className="underline" to={`/track/${t.trackingCode}`}>{t.reference}</Link>
                    {!t.isCustom && <UnreadBadge count={t.unreadMessages} />}
                  </Flex>
                </Table.Cell>
                <Table.Cell>{t.serviceName}, {describeTicket(t)}</Table.Cell>
                <Table.Cell>{formatPrice(t.quotedPrice)}</Table.Cell>
                <Table.Cell>{t.status && <Badge color={statusColor[t.status]}>{statusLabel[t.status]}</Badge>}</Table.Cell>
                <Table.Cell>{formatDate(t.createdAt)}</Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
          <Paginator page={pager.page} pageSize={pager.pageSize} total={pager.total} onChange={pager.setPage} />
        </>
      )}
    </Flex>
  );
}
