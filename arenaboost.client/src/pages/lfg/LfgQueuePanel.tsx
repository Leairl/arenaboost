import { useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Flex, Text } from "@radix-ui/themes";
import type { LfgMeDto, LfgQueueEntryDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { bracketLabel, timeAgo } from "../../lfg";
import { Section } from "../../components/TicketParts";

// what the player is queued for or grouped in, with the way out
export default function LfgQueuePanel({ me, onChange, maxGap }: { me: LfgMeDto; onChange: (me: LfgMeDto) => void; maxGap?: number }) {
  const entries = me.queue ?? [];
  return (
    <Section title="Queue">
      {entries.length === 0 ? (
        <Text as="p" size="2" color="gray">
          You're not queued. Press <strong>Queue</strong> on one of your postings: we'll group you with players whose
          composition fits yours and whose rating is within {maxGap ?? 300} of yours.
        </Text>
      ) : (
        <Flex direction="column" gap="3">
          {entries.map((e) => <EntryRow key={e.id} entry={e} me={me} onChange={onChange} />)}
        </Flex>
      )}
    </Section>
  );
}

function EntryRow({ entry, me, onChange }: { entry: LfgQueueEntryDto; me: LfgMeDto; onChange: (me: LfgMeDto) => void }) {
  const posting = me.postings?.find((p) => p.id === entry.postingId);
  const what = posting ? `${posting.spec} ${posting.character?.className} · ${posting.character?.name}` : "";
  return (
    <Flex justify="between" align="center" gap="3" wrap="wrap" className="rounded-md bg-white/5 px-3 py-2">
      <div className="min-w-0">
        <Flex gap="2" align="center">
          <Badge color="violet">{entry.bracket && bracketLabel[entry.bracket]}</Badge>
          {entry.status === "Queued" ? <Badge color="amber">Searching · {timeAgo(entry.queuedAt)}</Badge>
            : entry.groupStatus === "Proposed" ? <Badge color="blue" variant="solid">Group found: accept it</Badge>
            : <Badge color="green">In a group</Badge>}
        </Flex>
        <Text as="div" size="1" color="gray" mt="1">{what} · matching at {entry.rating || "unrated"}</Text>
      </div>
      <Flex gap="2">
        {entry.groupId && (
          <Button asChild size="1"><RouterLink to={`/lfg/groups/${entry.groupId}`}>Open group</RouterLink></Button>
        )}
        {(entry.status === "Queued" || entry.groupStatus === "Proposed") && <LeaveButton entry={entry} onChange={onChange} />}
      </Flex>
    </Flex>
  );
}

function LeaveButton({ entry, onChange }: { entry: LfgQueueEntryDto; onChange: (me: LfgMeDto) => void }) {
  const [busy, setBusy] = useState(false);
  const proposed = entry.groupStatus === "Proposed";
  return (
    <Button size="1" variant="soft" color="gray" disabled={busy} onClick={async () => {
      if (proposed && !confirm("Decline this group? The other players go back into the queue, and you leave it.")) return;
      setBusy(true);
      try {
        onChange(await lfgClient.leaveQueue({ id: entry.id }));
      } catch (e) {
        alert(errorMessage(e));
        setBusy(false);
      }
    }}>
      {proposed ? "Decline" : "Leave queue"}
    </Button>
  );
}

// the Queue button under a posting; shows where the posting stands instead when it's already in
export function QueueButton({ postingId, me, onChange, onError }: {
  postingId: number;
  me: LfgMeDto;
  onChange: (me: LfgMeDto) => void;
  onError: (message: string | null) => void;
}) {
  const [busy, setBusy] = useState(false);
  const entry = me.queue?.find((e) => e.postingId === postingId);
  if (entry) return <Badge color={entry.status === "Queued" ? "amber" : "green"}>{entry.status === "Queued" ? "In queue" : "Grouped"}</Badge>;
  const sub = me.subscription;
  if (sub?.paywallEnabled && !sub.active && !sub.exempt) return <Badge color="gray" title="Become a member to queue">Members only</Badge>;
  return (
    <Button size="1" disabled={busy} onClick={async () => {
      onError(null);
      setBusy(true);
      try {
        onChange(await lfgClient.queue({ id: postingId }));
      } catch (e) {
        onError(errorMessage(e));
      } finally {
        setBusy(false);
      }
    }}>
      {busy ? "Queueing…" : "Queue"}
    </Button>
  );
}
