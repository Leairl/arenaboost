import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Flex, Link, Text, TextArea, TextField } from "@radix-ui/themes";
import type { TicketSessionDto } from "../clients/ArenaBoost";
import { errorMessage, orderClient, ticketBoardClient } from "../api";
import { formatDate, formatMinutes } from "../tickets";
import { Section } from "./TicketParts";

// the sessions the coach logged on a ticket. The customer confirms each one (or says it didn't happen);
// the coach logs new ones. Kept as a record in case the payment is ever disputed.
export default function TicketSessions(props:
  | { mode: "customer"; trackingCode: string }
  // onCount hears how many sessions are logged, once loaded and after each new one
  | { mode: "coach"; reference: string; canLog: boolean; onCount?: (n: number) => void }
) {
  const [sessions, setSessions] = useState<TicketSessionDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const key = props.mode === "customer" ? props.trackingCode : props.reference;

  useEffect(() => {
    const load = props.mode === "customer" ? orderClient.sessions(key) : ticketBoardClient.jobSessions(key);
    load.then((r) => setSessions(r.sessions ?? [])).catch((e) => setError(errorMessage(e)));
  }, [props.mode, key]);

  const onCount = props.mode === "coach" ? props.onCount : undefined;
  useEffect(() => { if (sessions) onCount?.(sessions.length); }, [sessions, onCount]);

  if (!sessions) return error ? <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root> : null;
  // customers only see the section once there's something to confirm
  if (props.mode === "customer" && sessions.length === 0) return null;

  const total = sessions.reduce((n, s) => n + (s.minutes ?? 0), 0);

  return (
    <Section title="Sessions" action={sessions.length > 0 &&
      <Text size="1" color="gray">{sessions.length} session{sessions.length === 1 ? "" : "s"} · {formatMinutes(total)}</Text>}>
      <Flex direction="column" gap="2">
        {sessions.length === 0 && <Text size="2" color="gray">No sessions logged yet.</Text>}
        {sessions.map((s) => (
          <SessionRow key={s.id} session={s}
            answer={props.mode === "customer"
              ? async (confirm, note) => {
                  const r = await orderClient.answerSession({ trackingCode: props.trackingCode, sessionId: s.id, confirm, note });
                  setSessions(r.sessions ?? []);
                }
              : undefined} />
        ))}
        {props.mode === "coach" && props.canLog && (
          <LogSession reference={props.reference} onLogged={setSessions} />
        )}
      </Flex>
    </Section>
  );
}

// where the session can be checked: its recording, the Discord message or call, and the pasted Discord log
export function SessionProof({ s, printable }: { s: TicketSessionDto; printable?: boolean }) {
  if (!s.vodUrl && !s.discordUrl && !s.discordLog) return null;
  // on paper a link needs its address written out
  const link = (label: string, url: string) => (
    <Text as="div" size="1">
      <Link href={url} target="_blank" rel="noopener noreferrer" size="1" className="break-all">
        {printable ? `${label}: ${url}` : `${label} ↗`}
      </Link>
    </Text>
  );
  const log = <pre className="mt-1 whitespace-pre-wrap break-words font-sans text-xs leading-relaxed">{s.discordLog}</pre>;
  return (
    <div className="mt-2 flex flex-col gap-1">
      {s.vodUrl && link("Recording", s.vodUrl)}
      {s.discordUrl && link("Discord", s.discordUrl)}
      {s.discordLog && (printable
        ? <div><Text as="div" size="1" weight="bold">Discord log</Text>{log}</div>
        : (
          <details className="text-xs text-white/70">
            <summary className="cursor-pointer">Discord log</summary>
            <div className="max-h-60 overflow-auto">{log}</div>
          </details>
        ))}
    </div>
  );
}

// `mine`: the customer themselves is looking
export function SessionStatus({ s, mine }: { s: TicketSessionDto; mine?: boolean }) {
  if (s.confirmedAt) return <Badge color="green">{mine ? "Confirmed" : "Confirmed by customer"}</Badge>;
  if (s.questionedAt) return <Badge color="red">{mine ? "Reported" : "Questioned by customer"}</Badge>;
  return <Badge color={mine ? "amber" : "gray"}>{mine ? "Please confirm" : "Waiting for customer"}</Badge>;
}

// one session with its proof; without `answer` it's only shown
export function SessionRow({ session: s, answer }: {
  session: TicketSessionDto;
  answer?: (confirm: boolean, note?: string) => Promise<void>;
}) {
  const [questioning, setQuestioning] = useState(false);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const open = !s.confirmedAt && !s.questionedAt;

  async function run(confirm: boolean) {
    if (!answer) return;
    setBusy(true);
    setError(null);
    try {
      await answer(confirm, confirm ? undefined : note);
    } catch (e) {
      setError(errorMessage(e));
      setBusy(false);
    }
  }

  return (
    <div className="rounded-lg border border-white/10 bg-white/[0.02] p-3">
      <Flex justify="between" align="start" gap="3" wrap="wrap">
        <div>
          <Text as="div" size="2" weight="bold">{formatDate(s.heldAt)} · {formatMinutes(s.minutes ?? 0)}</Text>
          <Text as="div" size="1" color="gray">with {s.coachName}</Text>
        </div>
        <SessionStatus s={s} mine={!!answer} />
      </Flex>
      <Text as="p" size="2" mt="2" className="whitespace-pre-wrap">{s.summary}</Text>
      <SessionProof s={s} />
      {s.questionNote && <Text as="p" size="1" color="red" mt="1">“{s.questionNote}”</Text>}
      {answer && open && !questioning && (
        <Flex gap="2" mt="3">
          <Button size="1" disabled={busy} onClick={() => run(true)}>Confirm this session</Button>
          <Button size="1" variant="soft" color="gray" disabled={busy} onClick={() => setQuestioning(true)}>It didn’t happen like this</Button>
        </Flex>
      )}
      {answer && open && questioning && (
        <Flex direction="column" gap="2" mt="3">
          <TextArea size="2" value={note} onChange={(e) => setNote(e.target.value)} maxLength={1000}
            placeholder="What's wrong with it? Our admins will look into it." />
          <Flex gap="2">
            <Button size="1" color="red" disabled={busy || !note.trim()} onClick={() => run(false)}>Send</Button>
            <Button size="1" variant="soft" color="gray" disabled={busy} onClick={() => setQuestioning(false)}>Back</Button>
          </Flex>
        </Flex>
      )}
      {error && <Text as="p" size="1" color="red" mt="2">{error}</Text>}
    </div>
  );
}

// "2026-12-16T21:30" for a datetime-local input, in the coach's own time zone
function localNow() {
  const d = new Date();
  d.setMinutes(d.getMinutes() - d.getTimezoneOffset());
  return d.toISOString().slice(0, 16);
}

function LogSession({ reference, onLogged }: { reference: string; onLogged: (s: TicketSessionDto[]) => void }) {
  const [heldAt, setHeldAt] = useState(localNow);
  const [minutes, setMinutes] = useState("60");
  const [summary, setSummary] = useState("");
  const [vodUrl, setVodUrl] = useState("");
  const [discordUrl, setDiscordUrl] = useState("");
  const [discordLog, setDiscordLog] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    const proof = {
      vodUrl: vodUrl.trim() || undefined, discordUrl: discordUrl.trim() || undefined, discordLog: discordLog.trim() || undefined,
    };
    if (!proof.vodUrl && !proof.discordUrl && !proof.discordLog) {
      setError("Add a Discord link or the Discord log. A VOD link works too, but isn't required.");
      return;
    }
    setBusy(true);
    try {
      const r = await ticketBoardClient.logSession({
        reference, heldAt: new Date(heldAt).toISOString(), minutes: Number(minutes), summary, ...proof,
      });
      onLogged(r.sessions ?? []);
      setSummary("");
      setVodUrl("");
      setDiscordUrl("");
      setDiscordLog("");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={submit} className="mt-2 border-t border-white/10 pt-3">
      <Text as="div" size="2" weight="bold" mb="2">Log a session</Text>
      <Flex direction="column" gap="2">
        <Flex gap="2" wrap="wrap">
          <label className="flex-1 min-w-48">
            <Text as="div" size="1" color="gray" mb="1">When</Text>
            <TextField.Root type="datetime-local" value={heldAt} onChange={(e) => setHeldAt(e.target.value)} required />
          </label>
          <label className="w-32">
            <Text as="div" size="1" color="gray" mb="1">Minutes</Text>
            <TextField.Root type="number" min={5} max={600} value={minutes} onChange={(e) => setMinutes(e.target.value)} required />
          </label>
        </Flex>
        <TextArea value={summary} onChange={(e) => setSummary(e.target.value)} required minLength={10} maxLength={1000}
          aria-label="What the session covered" placeholder="What you covered with the customer" />
        <Text as="div" size="1" color="gray" mt="1">Proof the session took place: a Discord link or log is enough.</Text>
        <label>
          <Text as="div" size="1" color="gray" mb="1">Discord link</Text>
          <TextField.Root type="url" maxLength={500} value={discordUrl} onChange={(e) => setDiscordUrl(e.target.value)}
            placeholder="https://discord.com/channels/…" />
        </label>
        <label>
          <Text as="div" size="1" color="gray" mb="1">Discord log</Text>
          <TextArea maxLength={8000} rows={3} value={discordLog} onChange={(e) => setDiscordLog(e.target.value)}
            placeholder="Paste the messages with the customer around the session, with names and times" />
        </label>
        <label>
          <Text as="div" size="1" color="gray" mb="1">VOD link (not required)</Text>
          <TextField.Root type="url" maxLength={500} value={vodUrl} onChange={(e) => setVodUrl(e.target.value)}
            placeholder="https://… (recording or stream)" />
        </label>
        {error && <Text size="1" color="red">{error}</Text>}
        <Button type="submit" size="2" className="self-start" disabled={busy}>{busy ? "Logging…" : "Log session"}</Button>
        <Text size="1" color="gray">The customer sees all of this and is asked to confirm each session. These records protect you if the payment is disputed.</Text>
      </Flex>
    </form>
  );
}
