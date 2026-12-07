import { useCallback, useEffect, useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Callout, Flex, Link, Table, Tabs, Text } from "@radix-ui/themes";
import type { BoardTicketDto, BoosterJobsDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, ticketBoardClient } from "../api";
import { useAuth } from "../auth/context";
import { statusColor, statusLabel } from "../orderStatus";
import { P } from "../permissions";
import { describeTicket, formatDate, kindLabel } from "../tickets";
import EarningsCards from "./EarningsCards";
import PageHeader from "../components/PageHeader";
import Paginator from "../components/Paginator";
import { usePage } from "../hooks/usePage";

export default function Coach() {
  const { user, can } = useAuth();
  const showBoard = can(P.ticketsViewOpen);
  const showJobs = can(P.ticketsViewAssigned);

  return (
    <Flex direction="column" gap="4">
      <PageHeader eyebrow="Coach" title="Ticket board" subtitle="Pick up paid tickets and track what you earn." />
      {!user?.discordId && (
        <Callout.Root color="amber">
          <Callout.Text>
            Add your Discord ID on your <RouterLink className="underline" to="/profile">profile</RouterLink> before requesting
            tickets. Admins use it to add you to the customer's Discord group.
          </Callout.Text>
        </Callout.Root>
      )}
      <Tabs.Root defaultValue={showBoard ? "open" : "jobs"}>
        <Tabs.List>
          {showBoard && <Tabs.Trigger value="open">Open tickets</Tabs.Trigger>}
          {showJobs && <Tabs.Trigger value="jobs">My jobs</Tabs.Trigger>}
        </Tabs.List>
        {showBoard && <Tabs.Content value="open" className="pt-4"><OpenTickets canRequest={can(P.ticketsRequest)} /></Tabs.Content>}
        {showJobs && <Tabs.Content value="jobs" className="pt-4"><MyJobs /></Tabs.Content>}
      </Tabs.Root>
    </Flex>
  );
}

function OpenTickets({ canRequest }: { canRequest: boolean }) {
  const [tickets, setTickets] = useState<BoardTicketDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const openPager = usePage(tickets);

  const load = useCallback(() => {
    ticketBoardClient.open().then(setTickets).catch((e) => setError(errorMessage(e)));
  }, []);
  useEffect(load, [load]);

  async function request(reference: string) {
    setError(null);
    setBusy(reference);
    try {
      setTickets(await ticketBoardClient.requestTicket({ reference }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  const showEarning = tickets?.some((t) => t.earning != null);

  return (
    <Flex direction="column" gap="3">
      <Text size="2" color="gray">
        Paid tickets waiting for a coach. Request one, and an admin decides who gets it. Once you're approved, admins add you
        to a Discord group with the customer.
      </Text>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!tickets && !error && <Text color="gray">Loading…</Text>}
      {tickets?.length === 0 && <Text color="gray">No open tickets right now.</Text>}
      {!!tickets?.length && (
        <>
        <Table.Root variant="surface">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>Ticket</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Character</Table.ColumnHeaderCell>
              {showEarning && <Table.ColumnHeaderCell>You earn</Table.ColumnHeaderCell>}
              <Table.ColumnHeaderCell />
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {openPager.slice.map((t) => (
              <Table.Row key={t.reference}>
                <Table.Cell>
                  {t.reference}
                  <Text as="div" size="1" color="gray">paid {formatDate(t.paidAt)}</Text>
                </Table.Cell>
                <Table.Cell>
                  <Text as="div">{t.serviceName}, {describeTicket(t)}</Text>
                  {t.serviceKind && <Text as="div" size="1" color="gray">{kindLabel[t.serviceKind]}</Text>}
                  {t.notes && <Text as="div" size="1" color="gray">{t.notes}</Text>}
                </Table.Cell>
                <Table.Cell>
                  <Link href={t.characterUrl} target="_blank" rel="noopener noreferrer" size="2">View character</Link>
                </Table.Cell>
                {showEarning && <Table.Cell><Text weight="bold">{formatPrice(t.earning ?? 0)}</Text></Table.Cell>}
                <Table.Cell>
                  {t.myRequest === "Pending" ? <Badge color="amber">Requested</Badge>
                    : t.myRequest === "Declined" ? <Badge color="gray">Declined</Badge>
                    : canRequest && (
                      <Button size="1" disabled={busy === t.reference} onClick={() => request(t.reference!)}>
                        {busy === t.reference ? "Requesting…" : "Request"}
                      </Button>
                    )}
                </Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
        <Paginator page={openPager.page} pageSize={openPager.pageSize} total={openPager.total} onChange={openPager.setPage} />
        </>
      )}
    </Flex>
  );
}

function MyJobs() {
  const [data, setData] = useState<BoosterJobsDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const jobPager = usePage(data?.jobs);

  async function finish(reference: string) {
    if (!confirm(`Mark ticket ${reference} as finished? An admin will check with the customer and complete it.`)) return;
    setError(null);
    setBusy(reference);
    try {
      setData(await ticketBoardClient.markFinished({ reference }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  useEffect(() => {
    ticketBoardClient.myJobs().then(setData).catch((e) => setError(errorMessage(e)));
  }, []);

  return (
    <Flex direction="column" gap="3">
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!data && !error && <Text color="gray">Loading…</Text>}
      {data?.earnings && <EarningsCards earnings={data.earnings} />}
      {data?.jobs?.length === 0 && <Text color="gray">No jobs yet. Request a ticket from the open tickets.</Text>}
      {!!data?.jobs?.length && (
        <>
        <Table.Root variant="surface">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>Ticket</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Discord group</Table.ColumnHeaderCell>
              {data.earnings && <Table.ColumnHeaderCell>You earn</Table.ColumnHeaderCell>}
              <Table.ColumnHeaderCell>Status</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell />
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {jobPager.slice.map((j) => (
              <Table.Row key={j.reference}>
                <Table.Cell>{j.reference}</Table.Cell>
                <Table.Cell>
                  <Text as="div">{j.serviceName}, {describeTicket(j)}</Text>
                  <Link href={j.characterUrl} target="_blank" rel="noopener noreferrer" size="1">View character</Link>
                </Table.Cell>
                <Table.Cell>
                  {j.discordGroupReadyAt
                    ? <Badge color="green">Set up {formatDate(j.discordGroupReadyAt)}</Badge>
                    : <Badge color="amber">Admins are setting it up</Badge>}
                </Table.Cell>
                {data.earnings && <Table.Cell><Text weight="bold">{formatPrice(j.earning ?? 0)}</Text></Table.Cell>}
                <Table.Cell>{j.status && <Badge color={statusColor[j.status]}>{statusLabel[j.status]}</Badge>}</Table.Cell>
                <Table.Cell>
                  {j.status === "InProgress" && (j.coachFinishedAt
                    ? <Badge color="blue">Finished, waiting for admin</Badge>
                    : <Button size="1" disabled={busy === j.reference} onClick={() => finish(j.reference!)}>Mark finished</Button>)}
                </Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
        <Paginator page={jobPager.page} pageSize={jobPager.pageSize} total={jobPager.total} onChange={jobPager.setPage} />
        </>
      )}
    </Flex>
  );
}
