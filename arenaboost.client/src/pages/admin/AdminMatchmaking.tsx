import { useCallback, useEffect, useState } from "react";
import { Badge, Button, Callout, Checkbox, Code, Flex, Select, Text, TextArea } from "@radix-ui/themes";
import type { AdminMatchmakingRequestDto, MatchmakingStatus } from "../../clients/ArenaBoost";
import { errorMessage, matchmakingClient } from "../../api";
import { matchmakingStatusColor, matchmakingStatusLabel, requestTitle } from "../../matchmaking";
import { timeAgo } from "../../timeAgo";

const statuses: MatchmakingStatus[] = ["Open", "InProgress", "Done", "Cancelled"];

// Matchmaking subscribers' requests: find them partners from the directory and set up the session, or a live call
// where a pro goes through their VOD, then reply. Waiting requests come first, oldest first.
export default function AdminMatchmaking() {
  const [items, setItems] = useState<AdminMatchmakingRequestDto[] | null>(null);
  const [showFinished, setShowFinished] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    matchmakingClient.adminRequests(showFinished).then(setItems).catch((e) => setError(errorMessage(e)));
  }, [showFinished]);
  useEffect(load, [load]);

  const waiting = items?.filter((i) => i.request?.status === "Open" || i.request?.status === "InProgress").length ?? 0;

  return (
    <Flex direction="column" gap="3">
      <Flex justify="between" align="center" gap="3" wrap="wrap">
        <Text size="3" weight="bold">Matchmaking requests {items && <Badge color={waiting ? "amber" : "gray"}>{waiting} waiting</Badge>}</Text>
        <Text as="label" size="2" color="gray">
          <Flex gap="2" align="center">
            <Checkbox checked={showFinished} onCheckedChange={(v) => setShowFinished(v === true)} />
            Show finished
          </Flex>
        </Text>
      </Flex>
      <Text size="2" color="gray">
        For partners, pick players from the directory at the member's skill level, set up the session on Discord, and reply
        with the time and who's playing. For a VOD review, a pro goes through it with the member on a live Discord
        call: reply with the call's time and set it to In progress, then add its date, length and what it covered and set it to
        Done. The member sees your reply on their Matchmaking page and gets it by email.
      </Text>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!items && !error && <Text color="gray">Loading requests…</Text>}
      {items?.length === 0 && <Text color="gray">No requests waiting.</Text>}
      {items?.map((i) => <RequestEditor key={i.request!.id} item={i} onSaved={setItems} />)}
    </Flex>
  );
}

function RequestEditor({ item, onSaved }: { item: AdminMatchmakingRequestDto; onSaved: (items: AdminMatchmakingRequestDto[]) => void }) {
  const r = item.request!;
  const [status, setStatus] = useState<MatchmakingStatus>(r.status!);
  const [reply, setReply] = useState(r.staffReply ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const changed = status !== r.status || reply !== (r.staffReply ?? "");

  async function save() {
    setError(null);
    setBusy(true);
    try {
      onSaved(await matchmakingClient.adminUpdateRequest({ id: r.id, status, staffReply: reply || undefined }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="panel p-4">
      <Flex justify="between" align="start" gap="3" wrap="wrap">
        <Flex direction="column" gap="1">
          <Flex align="center" gap="2" wrap="wrap">
            <Badge color={matchmakingStatusColor[r.status!]}>{matchmakingStatusLabel[r.status!]}</Badge>
            <Text weight="bold">#{r.id} {requestTitle(r)}</Text>
            <Text size="2" color="gray">{timeAgo(r.createdAt)}</Text>
          </Flex>
          <Text size="2">
            {item.memberName}
            {item.memberDiscord && <> · Discord <Code>{item.memberDiscord}</Code></>}
            {r.character && <Text color="gray"> · {r.character}</Text>}
          </Text>
        </Flex>
        {item.handledBy && <Text size="1" color="gray">Last handled by {item.handledBy}</Text>}
      </Flex>
      <Text as="p" size="2" mt="2" className="whitespace-pre-line">{r.details}</Text>
      {r.vodUrl && <Text as="p" size="2" mt="1"><a className="underline" href={r.vodUrl} target="_blank" rel="noopener noreferrer">{r.vodUrl}</a></Text>}

      <Flex direction="column" gap="2" mt="3">
        <TextArea rows={3} maxLength={4000} value={reply} onChange={(e) => setReply(e.target.value)}
          placeholder={r.kind === "VodReview" ? "The call's time; afterwards, its date, length and what it covered…" : "Session time, who's playing, the Discord invite…"} />
        <Flex gap="2" align="center" wrap="wrap">
          <Select.Root value={status} onValueChange={(v) => setStatus(v as MatchmakingStatus)}>
            <Select.Trigger aria-label="Status" />
            <Select.Content>
              {statuses.map((s) => <Select.Item key={s} value={s}>{matchmakingStatusLabel[s]}</Select.Item>)}
            </Select.Content>
          </Select.Root>
          <Button disabled={busy || !changed} onClick={save}>{busy ? "Saving…" : "Save and notify the member"}</Button>
        </Flex>
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </div>
  );
}
