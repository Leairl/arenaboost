import { useState, type FormEvent } from "react";
import { Badge, Button, Callout, Flex, SegmentedControl, Text, TextArea, TextField } from "@radix-ui/themes";
import type { ArenaBracket, MatchmakingDto, MatchmakingKind, MatchmakingRequestDto } from "../../clients/ArenaBoost";
import { errorMessage, matchmakingClient } from "../../api";
import { bracketLabel, matchmakingKindLabel, matchmakingStatusColor, matchmakingStatusLabel } from "../../matchmaking";
import { timeAgo } from "../../timeAgo";

// a subscriber asks us for partners (we set up the session) or sends a VOD for a pro to review
export function RequestForm({ data, onChange }: { data: MatchmakingDto; onChange: (d: MatchmakingDto) => void }) {
  const [kind, setKind] = useState<MatchmakingKind>("Session");
  const [bracket, setBracket] = useState<ArenaBracket>("ThreeVsThree");
  const [character, setCharacter] = useState("");
  const [details, setDetails] = useState("");
  const [vodUrl, setVodUrl] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [sent, setSent] = useState(false);
  const vod = kind === "VodReview";
  const noReviewsLeft = vod && !data.vodReviewsLeft;
  const renews = data.currentPeriodEnd ? new Date(data.currentPeriodEnd).toLocaleDateString() : null;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      onChange(await matchmakingClient.sendRequest({ kind, bracket, character, details, vodUrl: vod ? vodUrl : undefined }));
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
      <Flex direction="column" gap="4">
        <SegmentedControl.Root value={kind} onValueChange={(v) => { setKind(v as MatchmakingKind); setSent(false); setError(null); }}>
          <SegmentedControl.Item value="Session">Find me partners</SegmentedControl.Item>
          <SegmentedControl.Item value="VodReview">VOD review ({data.vodReviewsLeft} left)</SegmentedControl.Item>
        </SegmentedControl.Root>
        <Text size="2" color="gray">
          {vod
            ? <>Send a recording of your games and one of our pros reviews it. One review each month{renews && !data.exempt ? <>; your next one comes on {renews}</> : null}.</>
            : "Tell us when you can play and what you're after. We pick partners from our player directory at your skill level and set up the session with you on Discord."}
        </Text>

        <Flex gap="3" wrap="wrap" align="end">
          <div className="flex flex-col gap-1">
            <Text size="2" weight="medium">Bracket</Text>
            <SegmentedControl.Root value={bracket} onValueChange={(v) => setBracket(v as ArenaBracket)}>
              <SegmentedControl.Item value="TwoVsTwo">2v2</SegmentedControl.Item>
              <SegmentedControl.Item value="ThreeVsThree">3v3</SegmentedControl.Item>
            </SegmentedControl.Root>
          </div>
          <label className="flex flex-col gap-1 flex-1 min-w-64">
            <Text size="2" weight="medium">Your character</Text>
            <TextField.Root required minLength={3} maxLength={120} value={character} onChange={(e) => setCharacter(e.target.value)}
              placeholder="Name-Realm, spec and class, current rating" />
          </label>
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
        <Button type="submit" size="3" className="self-start" disabled={saving || noReviewsLeft}>
          {saving ? "Sending…" : vod ? "Send for review" : "Ask for partners"}
        </Button>
      </Flex>
    </form>
  );
}

export function RequestList({ requests, onChange }: { requests: MatchmakingRequestDto[]; onChange: (d: MatchmakingDto) => void }) {
  if (!requests.length) return <Text size="2" color="gray">No requests yet. Your requests and our replies show here.</Text>;
  return <Flex direction="column" gap="2">{requests.map((r) => <RequestCard key={r.id} request={r} onChange={onChange} />)}</Flex>;
}

function RequestCard({ request: r, onChange }: { request: MatchmakingRequestDto; onChange: (d: MatchmakingDto) => void }) {
  const [busy, setBusy] = useState(false);
  async function cancel() {
    if (!confirm("Cancel this request?")) return;
    setBusy(true);
    try {
      onChange(await matchmakingClient.cancelRequest({ id: r.id }));
    } catch (e) {
      alert(errorMessage(e));
      setBusy(false);
    }
  }
  return (
    <div className="rounded-md bg-white/5 px-4 py-3">
      <Flex justify="between" align="center" gap="2" wrap="wrap">
        <Flex align="center" gap="2" wrap="wrap">
          <Badge color={matchmakingStatusColor[r.status!]}>{matchmakingStatusLabel[r.status!]}</Badge>
          <Text size="2" weight="medium">{matchmakingKindLabel[r.kind!]} · {bracketLabel[r.bracket!]}</Text>
          {r.character && <Text size="1" color="gray">{r.character}</Text>}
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
