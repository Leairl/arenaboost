import { useState, type FormEvent } from "react";
import { Badge, Button, Callout, Text, TextArea, TextField } from "@radix-ui/themes";
import type { MatchmakingDto, MatchmakingKind, MatchmakingRequestDto } from "../../clients/ArenaBoost";
import { errorMessage, matchmakingClient } from "../../api";
import { matchmakingStatusColor, matchmakingStatusLabel, requestTitle } from "../../matchmaking";
import { SOFT } from "../../components/bookingPanel";
import { Row } from "../../components/bookingForm";
import { timeAgo } from "../../timeAgo";

// a subscription covers both, so both are here at once: partners (we set up the session) and a live VOD review with a pro
export function RequestForms({ data, onChange }: { data: MatchmakingDto; onChange: (d: MatchmakingDto) => void }) {
  // the same character for both, typed once
  const [character, setCharacter] = useState("");
  const shared = { data, onChange, character, setCharacter };
  return (
    <>
      <RequestForm kind="Session" {...shared} />
      <div className="mt-8"><RequestForm kind="VodReview" {...shared} /></div>
    </>
  );
}

function RequestForm({ kind, data, onChange, character, setCharacter }: {
  kind: MatchmakingKind;
  data: MatchmakingDto;
  onChange: (d: MatchmakingDto) => void;
  character: string;
  setCharacter: (v: string) => void;
}) {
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
      onChange(await matchmakingClient.sendRequest({ kind, character, details, vodUrl: vod ? vodUrl : undefined }));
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
      <div className="pb-4">
        <div className="flex items-center justify-between gap-3">
          <h2 className="text-base font-semibold text-white">{vod ? "VOD review" : "Find partners"}</h2>
          {vod && <span className="text-[13px] text-white/60">{data.vodReviewsLeft} left this month</span>}
        </div>
        <p className="mt-1 text-sm leading-6 text-white/65 text-pretty">
          {vod
            ? <>Go through a recording of your games with one of our pros on a live Discord call. One call each month{renews && !data.exempt ? <>; your next one comes on {renews}</> : null}.</>
            : "We pick partners at your skill level and set up the session with you on Discord."}
        </p>
      </div>
      <Row label="Character">
        <TextField.Root {...SOFT} required minLength={3} maxLength={120} value={character} onChange={(e) => setCharacter(e.target.value)}
          placeholder="Name-Realm, class, and rating" />
      </Row>
      {vod && (
        <Row label="Recording link">
          <TextField.Root {...SOFT} type="url" required maxLength={300} value={vodUrl} onChange={(e) => setVodUrl(e.target.value)}
            placeholder="YouTube, Twitch, or Google Drive URL" />
        </Row>
      )}
      <Row label={vod ? "Focus and availability" : "Details"}>
        <TextArea {...SOFT} required minLength={5} maxLength={1000} rows={3} value={details} onChange={(e) => setDetails(e.target.value)}
          placeholder={vod ? "What you want to improve, and when you're free for the call" : "Bracket, availability, goals, and preferred partner classes"} />
      </Row>

      <div className="flex flex-col gap-4 border-t border-white/10 pt-5">
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {sent && <Callout.Root color="green"><Callout.Text>Sent. We'll reply here and by email.</Callout.Text></Callout.Root>}
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:gap-4">
          <Button type="submit" size="3" disabled={saving || noReviewsLeft}>
            {saving ? "Sending…" : vod ? "Request review call" : "Send request"}
          </Button>
          {!sent && <p className="text-[13px] leading-5 text-white/60">We reply here and by email.</p>}
        </div>
      </div>
    </form>
  );
}

export function RequestList({ requests, onChange }: { requests: MatchmakingRequestDto[]; onChange: (d: MatchmakingDto) => void }) {
  if (!requests.length) return <Text as="p" size="2" color="gray" className="border-t border-white/10 pt-4">No requests yet. Your requests and our replies show here.</Text>;
  return <div>{requests.map((r) => <RequestCard key={r.id} request={r} onChange={onChange} />)}</div>;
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
    <article className="min-w-0 border-t border-white/10 py-4 last:pb-0">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <h3 className="text-sm font-medium text-white">{requestTitle(r)}</h3>
        <Badge color={matchmakingStatusColor[r.status!]}>{matchmakingStatusLabel[r.status!]}</Badge>
        <span className="ml-auto text-xs text-white/55">{timeAgo(r.createdAt)}</span>
      </div>
      {r.character && <p className="mt-1 text-[13px] leading-5 text-white/55 break-words">{r.character}</p>}
      <p className="mt-2 whitespace-pre-line text-sm leading-6 text-white/80 break-words">{r.details}</p>
      {r.vodUrl && <p className="mt-1 text-[13px] leading-5 break-all text-white/70"><a className="underline" href={r.vodUrl} target="_blank" rel="noopener noreferrer">{r.vodUrl}</a></p>}
      {r.staffReply && (
        <div className="mt-3 border-l-2 pl-3" style={{ borderColor: "var(--accent-8)" }}>
          <p className="text-[13px] font-medium leading-5" style={{ color: "var(--accent-11)" }}>Our reply</p>
          <p className="mt-0.5 whitespace-pre-line text-sm leading-6 text-white/90 break-words">{r.staffReply}</p>
        </div>
      )}
      {r.status === "Open" && (
        <Button mt="3" size="1" variant="soft" color="gray" disabled={busy} onClick={cancel}>Cancel request</Button>
      )}
    </article>
  );
}
