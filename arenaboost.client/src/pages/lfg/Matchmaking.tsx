import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Flex, SegmentedControl, Select, Text, TextArea, TextField } from "@radix-ui/themes";
import type { LfgBracket, LfgCharacterDto, MatchmakingDto, MatchmakingKind, MatchmakingRequestDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { bracketLabel, matchmakingKindLabel, matchmakingStatusColor, matchmakingStatusLabel, timeAgo } from "../../lfg";
import { Section } from "../../components/TicketParts";

const NONE = "none";

// a member asks us for partners (we set up the session) or sends a VOD for a pro to review; their requests and our replies
export default function Matchmaking({ characters, refreshKey }: { characters: LfgCharacterDto[]; refreshKey: unknown }) {
  const [data, setData] = useState<MatchmakingDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    lfgClient.matchmaking().then(setData).catch((e) => setError(errorMessage(e)));
  }, [refreshKey]);

  if (error) return <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>;
  if (!data?.member) return null;

  return (
    <Section title="Matchmaking">
      <Flex direction="column" gap="4">
        <RequestForm characters={characters} data={data} onChange={setData} />
        {!!data.requests?.length && (
          <div className="flex flex-col gap-2">
            <Text size="2" weight="medium">Your requests</Text>
            {data.requests.map((r) => <RequestCard key={r.id} request={r} onChange={setData} />)}
          </div>
        )}
      </Flex>
    </Section>
  );
}

function RequestForm({ characters, data, onChange }: {
  characters: LfgCharacterDto[];
  data: MatchmakingDto;
  onChange: (d: MatchmakingDto) => void;
}) {
  const [kind, setKind] = useState<MatchmakingKind>("Session");
  const [bracket, setBracket] = useState<LfgBracket>("ThreeVsThree");
  const [characterId, setCharacterId] = useState(NONE);
  const [details, setDetails] = useState("");
  const [vodUrl, setVodUrl] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [sent, setSent] = useState(false);
  const vod = kind === "VodReview";
  const noReviewsLeft = vod && !data.vodReviewsLeft;
  const resets = data.resetsAt ? new Date(data.resetsAt).toLocaleDateString() : null;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      onChange(await lfgClient.requestMatchmaking({
        kind,
        bracket,
        characterId: characterId === NONE ? undefined : Number(characterId),
        details,
        vodUrl: vod ? vodUrl : undefined,
      }));
      setDetails("");
      setVodUrl("");
      setSent(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <form onSubmit={submit}>
      <Flex direction="column" gap="3">
        <SegmentedControl.Root value={kind} onValueChange={(v) => { setKind(v as MatchmakingKind); setSent(false); setError(null); }}>
          <SegmentedControl.Item value="Session">Find me partners</SegmentedControl.Item>
          <SegmentedControl.Item value="VodReview">VOD review ({data.vodReviewsLeft} left)</SegmentedControl.Item>
        </SegmentedControl.Root>
        <Text size="1" color="gray">
          {vod
            ? <>Send a recording of your games and one of our pros reviews it. One review each month{resets ? <>; your next one comes on {resets}</> : null}.</>
            : "Tell us when you can play and what you're after. We pick partners from our player directory and set up the session with you on Discord."}
        </Text>

        <Flex gap="3" wrap="wrap">
          <div className="flex flex-col gap-1">
            <Text size="2" weight="medium">Bracket</Text>
            <SegmentedControl.Root value={bracket} onValueChange={(v) => setBracket(v as LfgBracket)}>
              <SegmentedControl.Item value="TwoVsTwo">2v2</SegmentedControl.Item>
              <SegmentedControl.Item value="ThreeVsThree">3v3</SegmentedControl.Item>
            </SegmentedControl.Root>
          </div>
          {characters.length > 0 && (
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Character <Text color="gray" weight="regular">(optional)</Text></Text>
              <Select.Root value={characterId} onValueChange={setCharacterId}>
                <Select.Trigger />
                <Select.Content>
                  <Select.Item value={NONE}>Any of mine</Select.Item>
                  {characters.map((c) => <Select.Item key={c.id} value={String(c.id)}>{c.name} · {c.className}</Select.Item>)}
                </Select.Content>
              </Select.Root>
            </label>
          )}
        </Flex>

        {vod && (
          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Link to your VOD</Text>
            <TextField.Root type="url" required maxLength={300} value={vodUrl} onChange={(e) => setVodUrl(e.target.value)}
              placeholder="https://youtube.com/…, Twitch or Google Drive" />
          </label>
        )}
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">{vod ? "What should the pro look at?" : "When you play and what you're looking for"}</Text>
          <TextArea required minLength={5} maxLength={1000} rows={3} value={details} onChange={(e) => setDetails(e.target.value)}
            placeholder={vod
              ? "Which games, what went wrong, what you want to improve…"
              : "Weeknights after 8pm EST, pushing 2100, looking for a resto druid and a fury warrior…"} />
        </label>

        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {sent && <Callout.Root color="green"><Callout.Text>Sent. We'll reply here and by email.</Callout.Text></Callout.Root>}
        <Button type="submit" className="self-start" disabled={saving || noReviewsLeft}>
          {saving ? "Sending…" : vod ? "Send for review" : "Ask for partners"}
        </Button>
      </Flex>
    </form>
  );
}

function RequestCard({ request: r, onChange }: { request: MatchmakingRequestDto; onChange: (d: MatchmakingDto) => void }) {
  const [busy, setBusy] = useState(false);
  async function cancel() {
    if (!confirm("Cancel this request?")) return;
    setBusy(true);
    try {
      onChange(await lfgClient.cancelMatchmaking({ id: r.id }));
    } catch (e) {
      alert(errorMessage(e));
      setBusy(false);
    }
  }
  return (
    <div className="rounded-md bg-white/5 px-3 py-2.5">
      <Flex justify="between" align="center" gap="2" wrap="wrap">
        <Flex align="center" gap="2" wrap="wrap">
          <Badge color={matchmakingStatusColor[r.status!]}>{matchmakingStatusLabel[r.status!]}</Badge>
          <Text size="2" weight="medium">{matchmakingKindLabel[r.kind!]} · {bracketLabel[r.bracket!]}</Text>
          {r.character && <Text size="1" color="gray">{r.character.name}</Text>}
        </Flex>
        <Flex align="center" gap="3">
          <Text size="1" color="gray">{timeAgo(r.createdAt)}</Text>
          {r.status === "Open" && <Button size="1" variant="ghost" color="gray" disabled={busy} onClick={cancel}>Cancel</Button>}
        </Flex>
      </Flex>
      <Text as="p" size="2" color="gray" mt="1" className="whitespace-pre-line">{r.details}</Text>
      {r.vodUrl && <Text as="p" size="1" mt="1"><a className="underline" href={r.vodUrl} target="_blank" rel="noopener noreferrer">{r.vodUrl}</a></Text>}
      {r.staffReply && (
        <div className="mt-2 rounded-md border border-emerald-400/25 bg-emerald-400/5 px-3 py-2">
          <Text as="div" size="1" weight="bold" color="green" mb="1">Our reply</Text>
          <Text as="p" size="2" className="whitespace-pre-line">{r.staffReply}</Text>
        </div>
      )}
    </div>
  );
}
