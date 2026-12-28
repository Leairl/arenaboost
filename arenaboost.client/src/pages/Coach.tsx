import { useCallback, useEffect, useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Callout, Dialog, Flex, Link, Table, Tabs, Text } from "@radix-ui/themes";
import type { BoardTicketDto, BoosterJobDto, BoosterJobsDto } from "../clients/ArenaBoost";
import { errorMessage, formatPrice, ticketBoardClient } from "../api";
import { useAuth } from "../auth/context";
import { statusColor, statusLabel } from "../orderStatus";
import { P } from "../permissions";
import { describeLabel, describeTicket, formatDate, formatMinutes, kindLabel, timeGuarantee } from "../tickets";
import EarningsCards from "./EarningsCards";
import PageHeader from "../components/PageHeader";
import UnreadBadge from "../components/UnreadBadge";
import { Field, Section } from "../components/TicketParts";
import TicketMessages from "./TicketMessages";
import TicketSessions from "../components/TicketSessions";
import Paginator from "../components/Paginator";
import { usePage } from "../hooks/usePage";
import { useMyPayouts } from "../hooks/useMyPayouts";
import PayoutSetupCard from "../components/PayoutSetupCard";

export default function Coach() {
  const { user, can } = useAuth();
  const showBoard = can(P.ticketsViewOpen);
  const showJobs = can(P.ticketsViewAssigned);
  const payouts = useMyPayouts(can(P.earningsView));
  const needsPayouts = !!payouts?.enabled && !!payouts.requiredToClaim && payouts.setup !== "Ready";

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
      <PayoutSetupCard payouts={payouts} />
      <Tabs.Root defaultValue={showBoard ? "open" : "jobs"}>
        <Tabs.List>
          {showBoard && <Tabs.Trigger value="open">Open tickets</Tabs.Trigger>}
          {showJobs && <Tabs.Trigger value="jobs">My jobs</Tabs.Trigger>}
        </Tabs.List>
        {showBoard && <Tabs.Content value="open" className="pt-4"><OpenTickets canRequest={can(P.ticketsRequest)} needsPayouts={needsPayouts} /></Tabs.Content>}
        {showJobs && <Tabs.Content value="jobs" className="pt-4"><MyJobs /></Tabs.Content>}
      </Tabs.Root>
    </Flex>
  );
}

// needsPayouts: they have to finish Stripe setup before asking for tickets
function OpenTickets({ canRequest, needsPayouts }: { canRequest: boolean; needsPayouts: boolean }) {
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
        to a Discord group with the customer.{showEarning && " What you earn is an estimate before Stripe's fee."}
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
                  {t.coachCount === 2 && <Text as="div" size="1" color="gray">Two coaches, half of the coaches' share each</Text>}
                  {!!t.minutesHeld && <Text as="div" size="1" color="amber">{formatMinutes(t.minutesHeld)} already held with another coach</Text>}
                  {!!t.guaranteedHours && <Text as="div" size="1" color="amber">Time guarantee: {t.guaranteedHours} hours of play</Text>}
                  {t.notes && <Text as="div" size="1" color="gray">{t.notes}</Text>}
                </Table.Cell>
                <Table.Cell>
                  {t.characterUrl && <Link href={t.characterUrl} target="_blank" rel="noopener noreferrer" size="2">View character</Link>}
                </Table.Cell>
                {showEarning && <Table.Cell><Text weight="bold">{formatPrice(t.earning ?? 0)}</Text></Table.Cell>}
                <Table.Cell>
                  {t.myRequest === "Pending" ? <Badge color="amber">Requested</Badge>
                    : t.myRequest === "Declined" ? <Badge color="gray">Declined</Badge>
                    : canRequest && (
                      <>
                        <Button size="1" disabled={needsPayouts || busy === t.reference} onClick={() => request(t.reference!)}>
                          {busy === t.reference ? "Requesting…" : "Request"}
                        </Button>
                        {needsPayouts && <Text as="div" size="1" color="gray" mt="1">Set up payouts first</Text>}
                      </>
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
  // the job that is open, with its conversation (custom ones have none)
  const [chat, setChat] = useState<BoosterJobDto | null>(null);
  const jobPager = usePage(data?.jobs);

  // opening a conversation reads it, so its badge goes away
  function openChat(job: BoosterJobDto) {
    setError(null);
    setChat(job);
    setData((d) => d && { ...d, jobs: d.jobs?.map((j) => (j.reference === job.reference ? { ...j, unreadMessages: 0 } : j)) } as BoosterJobsDto);
  }

  async function finish(reference: string) {
    if (!confirm(`Mark ticket ${reference} as finished? You need at least one session logged. An admin will check with the customer and complete it.`)) return;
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
              <Table.Row key={j.reference} className="cursor-pointer transition-colors hover:bg-white/[0.04]"
                onClick={() => openChat(j)}>
                <Table.Cell>
                  <Flex gap="2" align="center">
                    <span className="font-mono">{j.reference}</span>
                    {!j.isCustom && <UnreadBadge count={j.unreadMessages} />}
                  </Flex>
                </Table.Cell>
                <Table.Cell>
                  <Text as="div">{j.serviceName}, {describeTicket(j)}</Text>
                  {j.characterUrl && <Link href={j.characterUrl} target="_blank" rel="noopener noreferrer" size="1"
                    onClick={(e) => e.stopPropagation()}>View character</Link>}
                </Table.Cell>
                <Table.Cell>
                  {j.status === "Open" ? <Badge color="gray">Waiting for a second coach</Badge> : j.discordGroupReadyAt
                    ? <Badge color="green">Set up {formatDate(j.discordGroupReadyAt)}</Badge>
                    : <Badge color="amber">Admins are setting it up</Badge>}
                </Table.Cell>
                {data.earnings && <Table.Cell><Text weight="bold">{formatPrice(j.earning ?? 0)}</Text></Table.Cell>}
                <Table.Cell>{j.status && <Badge color={statusColor[j.status]}>{statusLabel[j.status]}</Badge>}</Table.Cell>
                <Table.Cell>
                  <Flex gap="2" align="center" wrap="wrap">
                    {/* the whole row opens the job; this button is the keyboard way in */}
                    <Button size="1" variant="soft" onClick={(e) => { e.stopPropagation(); openChat(j); }}>Open</Button>
                    {j.status === "InProgress" && (j.coachFinishedAt
                      ? <Badge color="blue">Finished, waiting for admin</Badge>
                      : <Button size="1" disabled={busy === j.reference}
                          onClick={(e) => { e.stopPropagation(); finish(j.reference!); }}>Mark finished</Button>)}
                  </Flex>
                </Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
        <Paginator page={jobPager.page} pageSize={jobPager.pageSize} total={jobPager.total} onChange={jobPager.setPage} />
        </>
      )}

      {!!data?.pastJobs?.length && (
        <Section title="Tickets you left partway">
          <Flex direction="column" gap="1">
            {data.pastJobs.map((p) => (
              <Text key={p.reference} as="div" size="2">
                <span className="font-mono">{p.reference}</span> · {p.serviceName} ·{" "}
                {!!p.minutes && <>{formatMinutes(p.minutes)} held · </>}<strong>{formatPrice(p.amount ?? 0)}</strong> earned
              </Text>
            ))}
          </Flex>
        </Section>
      )}

      <Dialog.Root open={chat !== null} onOpenChange={(open) => { if (!open) setChat(null); }}>
        <Dialog.Content maxWidth={chat?.isCustom ? "640px" : "1040px"}>
          {chat && <JobTicket job={data?.jobs?.find((j) => j.reference === chat.reference) ?? chat}
            showEarning={!!data?.earnings} error={error} busy={busy === chat.reference} onFinish={() => finish(chat.reference!)} />}
        </Dialog.Content>
      </Dialog.Root>
    </Flex>
  );
}

// one job opened from the list: what the coach needs to know on the left, the conversation on the right.
// Custom tickets have no messages, so theirs is a single column
function JobTicket({ job, showEarning, error, busy, onFinish }: {
  job: BoosterJobDto;
  showEarning: boolean;
  error: string | null;
  busy: boolean;
  onFinish: () => void;
}) {
  // null until the sessions have loaded
  const [logged, setLogged] = useState<number | null>(null);
  return (
    <Flex direction="column" gap="4">
      <Flex justify="between" align="start" gap="4" wrap="wrap" pr="1">
        <div>
          <Dialog.Title mb="1" className="font-mono tracking-wide">Ticket {job.reference}</Dialog.Title>
          <Dialog.Description size="2" color="gray">
            {job.serviceName} · {describeTicket(job)}{job.paidAt && ` · paid ${formatDate(job.paidAt)}`}
          </Dialog.Description>
        </div>
        <Flex direction="column" gap="1" align="end">
          <Text size="1" color="gray" className="uppercase tracking-wider">Status</Text>
          {job.status && <Badge size="2" variant="soft" color={statusColor[job.status]}>{statusLabel[job.status]}</Badge>}
        </Flex>
      </Flex>

      <div className={`grid gap-4 items-start ${job.isCustom ? "" : "md:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]"}`}>
        <Flex direction="column" gap="4" className="min-w-0">
          <Section title="Job">
            <Field label="Service">{job.serviceName}{job.serviceKind && <Text color="gray"> ({kindLabel[job.serviceKind]})</Text>}</Field>
            <Field label={describeLabel(job)}>{describeTicket(job)}</Field>
            {!!job.guaranteedHours && <Field label="Time guarantee">{timeGuarantee(job.guaranteedHours)}</Field>}
            {job.customDescription && (
              <Field label="What was sold"><span className="whitespace-pre-wrap">{job.customDescription}</span></Field>
            )}
            {job.characterUrl && (
              <Field label="Character">
                <Link href={job.characterUrl} target="_blank" rel="noopener noreferrer" size="2" className="break-all">{job.characterUrl}</Link>
              </Field>
            )}
            {job.notes && <Field label="Notes"><span className="whitespace-pre-wrap">{job.notes}</span></Field>}
            {showEarning && (
              <Field label="You earn">
                <Text weight="bold">{formatPrice(job.earning ?? 0)}</Text>
                {job.status !== "Completed" && <Text size="1" color="gray"> estimate, before Stripe's fee</Text>}
              </Field>
            )}
          </Section>

          <Section title="Progress">
            <Field label="Discord group">
              {job.status === "Open" ? <Badge color="gray">Waiting for a second coach</Badge> : job.discordGroupReadyAt
                ? <Badge color="green">Set up {formatDate(job.discordGroupReadyAt)}</Badge>
                : <Badge color="amber">Admins are setting it up</Badge>}
            </Field>
            {job.status === "InProgress" && (
              <Field label="Finished">
                {job.coachFinishedAt
                  ? <Badge color="blue" className="!whitespace-normal">Marked {formatDate(job.coachFinishedAt)}, waiting for admin</Badge>
                  : (
                    <Flex direction="column" gap="1" align="start">
                      <Button size="1" disabled={busy || !logged} onClick={onFinish}>Mark finished</Button>
                      {logged === 0 && <Text size="1" color="gray">Log at least one session below first.</Text>}
                    </Flex>
                  )}
              </Field>
            )}
            {error && <Text as="p" size="1" color="red" mt="2">{error}</Text>}
          </Section>

          <TicketSessions mode="coach" reference={job.reference!} gameOptional={job.isCustom || job.serviceKind === "VodReview"}
            canLog={job.status === "Open" || job.status === "InProgress" || job.status === "Completed"} onCount={setLogged} />
        </Flex>

        {!job.isCustom && (
          <div className="min-w-0 md:sticky md:top-0">
            <TicketMessages reference={job.reference} closed={job.status === "Cancelled"}
              hint="Talk with the customer and our admins here. New messages show up on their own." />
          </div>
        )}
      </div>

      <Flex justify="end"><Dialog.Close><Button variant="soft" color="gray">Close</Button></Dialog.Close></Flex>
    </Flex>
  );
}
