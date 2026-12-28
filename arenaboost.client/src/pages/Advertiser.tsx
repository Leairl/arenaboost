import { useEffect, useState } from "react";
import { Link } from "react-router";
import { Badge, Button, Callout, Card, Code, Flex, Heading, Table, Text } from "@radix-ui/themes";
import type { AdvertiserDashboardDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, ticketBoardClient } from "../api";
import { useAuth } from "../auth/context";
import { statusColor, statusLabel } from "../orderStatus";
import { P } from "../permissions";
import { describeTicket, formatDate } from "../tickets";
import EarningsCards from "./EarningsCards";
import PageHeader from "../components/PageHeader";
import Paginator from "../components/Paginator";
import { usePage } from "../hooks/usePage";
import { useMyPayouts } from "../hooks/useMyPayouts";
import PayoutSetupCard from "../components/PayoutSetupCard";

export default function Advertiser() {
  const { can } = useAuth();
  const [data, setData] = useState<AdvertiserDashboardDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const pager = usePage(data?.tickets);
  const payouts = useMyPayouts(can(P.earningsView));

  useEffect(() => {
    ticketBoardClient.advertiser().then(setData).catch((e) => setError(errorMessage(e)));
  }, []);

  const referralLink = data?.referralCode ? `${window.location.origin}/signup?ref=${data.referralCode}` : "";

  return (
    <Flex direction="column" gap="4">
      <PageHeader eyebrow="Advertiser" title="Your customers" subtitle="Tickets you opened or referred, and what you earn on each."
        actions={can(P.ticketsCreateForCustomer) && (
          <Button asChild size="3"><Link to="/order?for=customer">Open a ticket for a customer</Link></Button>
        )} />
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!data && !error && <Text color="gray">Loading…</Text>}

      <PayoutSetupCard payouts={payouts} />
      {data && (
        <>
          {data.earnings && <EarningsCards earnings={data.earnings} />}

          <Card size="2">
            <Flex direction="column" gap="2">
              <Text weight="bold">Your referral link</Text>
              <Text size="2" color="gray">Buyers who sign up through it are credited to you on every ticket they open.</Text>
              <Flex gap="2" align="center" wrap="wrap">
                <Code className="break-all">{referralLink}</Code>
                <Button size="1" variant="soft" onClick={() => navigator.clipboard.writeText(referralLink)}>Copy</Button>
              </Flex>
            </Flex>
          </Card>

          <Heading as="h2" size="4">Your tickets</Heading>
          {data.tickets?.length === 0 && <Text color="gray">No tickets yet.</Text>}
          {!!data.tickets?.length && (
            <>
            <Table.Root variant="surface">
              <Table.Header>
                <Table.Row>
                  <Table.ColumnHeaderCell>Ticket</Table.ColumnHeaderCell>
                  <Table.ColumnHeaderCell>Customer</Table.ColumnHeaderCell>
                  <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
                  <Table.ColumnHeaderCell>Price</Table.ColumnHeaderCell>
                  {data.earnings && <Table.ColumnHeaderCell>You earn</Table.ColumnHeaderCell>}
                  <Table.ColumnHeaderCell>Status</Table.ColumnHeaderCell>
                </Table.Row>
              </Table.Header>
              <Table.Body>
                {pager.slice.map((t) => (
                  <Table.Row key={t.trackingCode}>
                    <Table.Cell>
                      <Link className="underline" to={`/track/${t.trackingCode}`}>{t.reference}</Link>
                      <Text as="div" size="1" color="gray">{formatDate(t.createdAt)}</Text>
                    </Table.Cell>
                    <Table.Cell>
                      <Text as="div">{t.customerName}</Text>
                      <Text as="div" size="1" color="gray">{t.discordId}</Text>
                      <Badge size="1" color="gray">{t.openedByAdvertiser ? "opened by you" : "referred"}</Badge>
                    </Table.Cell>
                    <Table.Cell>{t.serviceName}, {describeTicket(t)}</Table.Cell>
                    <Table.Cell>{formatPrice(t.quotedPrice)}</Table.Cell>
                    {data.earnings && <Table.Cell><Text weight="bold">{formatPrice(t.earning ?? 0)}</Text></Table.Cell>}
                    <Table.Cell>{t.status && <Badge color={statusColor[t.status]}>{statusLabel[t.status]}</Badge>}</Table.Cell>
                  </Table.Row>
                ))}
              </Table.Body>
            </Table.Root>
            <Paginator page={pager.page} pageSize={pager.pageSize} total={pager.total} onChange={pager.setPage} />
            </>
          )}
          <Text size="1" color="gray">Open a ticket to message its customer.{data.earnings && " Until a ticket is completed, what you earn is an estimate before the card or PayPal fee."}</Text>
        </>
      )}
    </Flex>
  );
}
