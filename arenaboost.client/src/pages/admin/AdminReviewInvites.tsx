import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Code, Flex, Table, Text, TextField } from "@radix-ui/themes";
import type { ReviewInviteDto, ReviewInviteStatus } from "../../clients/ArenaBoost";
import { adminClient, errorMessage } from "../../api";
import { Section } from "../../components/TicketParts";
import { formatDate } from "../../tickets";

const statusColor: Record<ReviewInviteStatus, "amber" | "green" | "gray"> = { Waiting: "amber", Reviewed: "green", Expired: "gray" };
const statusLabel: Record<ReviewInviteStatus, string> = { Waiting: "Waiting", Reviewed: "Reviewed", Expired: "Expired" };

// one-time links for customers we served off the site, so they can review us. The link is shown once, when it's made.
export default function AdminReviewInvites() {
  const [invites, setInvites] = useState<ReviewInviteDto[] | null>(null);
  const [customer, setCustomer] = useState("");
  const [service, setService] = useState("");
  const [coach, setCoach] = useState("");
  const [made, setMade] = useState<{ name: string; link: string } | null>(null);
  const [copied, setCopied] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = () => adminClient.getReviewInvites().then(setInvites).catch((e) => setError(errorMessage(e)));
  useEffect(() => { load(); }, []);

  async function create(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const invite = await adminClient.createReviewInvite({ customerName: customer, serviceName: service, coachName: coach || undefined });
      setMade({ name: invite.customerName ?? "", link: `${window.location.origin}/review/${invite.token}` });
      setCopied(false);
      setCustomer("");
      setService("");
      setCoach("");
      await load();
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  async function remove(i: ReviewInviteDto) {
    if (!confirm(`Take back ${i.customerName}'s link? It stops working.`)) return;
    setError(null);
    try {
      await adminClient.deleteReviewInvite({ id: i.id });
      await load();
    } catch (err) {
      setError(errorMessage(err));
    }
  }

  return (
    <Section title="Invite a past customer to review">
      <Flex direction="column" gap="3">
        <Text size="2" color="gray">
          For customers we worked with off the site. Make a link, send it to them on Discord, and they write the review
          themselves. Each link works once and expires after 60 days. Their review shows on the site like any other.
        </Text>
        <form onSubmit={create}>
          <Flex gap="3" align="end" wrap="wrap">
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Customer's name</Text>
              <TextField.Root required maxLength={80} value={customer} onChange={(e) => setCustomer(e.target.value)} placeholder="Kaz" />
            </label>
            <label className="flex flex-col gap-1 flex-1 min-w-48">
              <Text size="2" weight="medium">What we did</Text>
              <TextField.Root required minLength={2} maxLength={120} value={service} onChange={(e) => setService(e.target.value)} placeholder="3v3 coaching, Gladiator pilot…" />
            </label>
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Coach <Text color="gray" weight="regular">(optional)</Text></Text>
              <TextField.Root maxLength={80} value={coach} onChange={(e) => setCoach(e.target.value)} placeholder="Awaken" />
            </label>
            <Button type="submit" disabled={busy}>{busy ? "Making…" : "Make link"}</Button>
          </Flex>
        </form>

        {made && (
          <Callout.Root color="green">
            <Callout.Text>
              <Text as="div" mb="1">Send this to {made.name}. It's shown only now, so copy it before you leave the page.</Text>
              <Flex gap="2" align="center" wrap="wrap">
                <Code className="break-all">{made.link}</Code>
                <Button size="1" variant="soft" onClick={async () => { await navigator.clipboard.writeText(made.link); setCopied(true); }}>
                  {copied ? "Copied" : "Copy"}
                </Button>
              </Flex>
            </Callout.Text>
          </Callout.Root>
        )}
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

        {!!invites?.length && (
          <Table.Root variant="surface" size="1">
            <Table.Header>
              <Table.Row>
                <Table.ColumnHeaderCell>Customer</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>What we did</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Made</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Status</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell />
              </Table.Row>
            </Table.Header>
            <Table.Body>
              {invites.map((i) => (
                <Table.Row key={i.id}>
                  <Table.Cell>{i.customerName}</Table.Cell>
                  <Table.Cell>{i.serviceName}{i.coachName && <Text color="gray">, coach {i.coachName}</Text>}</Table.Cell>
                  <Table.Cell>{formatDate(i.createdAt)}</Table.Cell>
                  <Table.Cell><Badge color={statusColor[i.status!]}>{statusLabel[i.status!]}</Badge></Table.Cell>
                  <Table.Cell>
                    {i.status !== "Reviewed" && <Button size="1" variant="ghost" color="red" onClick={() => remove(i)}>Take back</Button>}
                  </Table.Cell>
                </Table.Row>
              ))}
            </Table.Body>
          </Table.Root>
        )}
      </Flex>
    </Section>
  );
}
