import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Flex, Text, TextArea } from "@radix-ui/themes";
import classNames from "classnames";
import type { TicketMessageDto } from "../clients/ArenaBoost";
import { errorMessage, lfgClient, orderClient, ticketBoardClient } from "../api";
import { formatDate } from "../tickets";
import { Section } from "../components/TicketParts";

// how often an open ticket checks for new messages
const POLL_MS = 3000;

const roleColor: Record<string, "blue" | "cyan" | "violet" | "green" | "gray"> = { Admin: "blue", Advertiser: "cyan", Coach: "violet", Member: "green" };

// the conversation on a ticket between the customer, their advertiser, their coach and admins. The customer's side
// opens it with the tracking code; the assigned coach with the reference. An LFG group's chat uses the same thread.
export default function TicketMessages({ trackingCode, reference, groupId, closed, hint }: {
  trackingCode?: string;
  reference?: string;
  groupId?: number;
  closed: boolean;
  hint?: string;
}) {
  const [messages, setMessages] = useState<TicketMessageDto[] | null>(null);
  const [body, setBody] = useState("");
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback((background: boolean) => {
    (groupId ? lfgClient.groupMessages(groupId) : reference ? ticketBoardClient.jobMessages(reference) : orderClient.getMessages(trackingCode))
      .then((list) => {
        // keep the same array when nothing changed, so the list doesn't re-render every few seconds
        setMessages((old) => old && old.length === list.length
          && old.every((m, i) => m.createdAt?.toString() === list[i].createdAt?.toString() && m.body === list[i].body) ? old : list);
        if (background) setError(null);
      })
      // a missed background check (network blip) isn't worth an error box; the next one retries
      .catch((e) => { if (!background) setError(errorMessage(e)); });
  }, [trackingCode, reference, groupId]);

  // new messages show up on their own: check every few seconds while the tab is visible,
  // pause while it's hidden, and check straight away when it's shown again
  useEffect(() => {
    load(false);
    let timer: ReturnType<typeof setInterval> | undefined;
    const start = () => { if (!timer) timer = setInterval(() => load(true), POLL_MS); };
    const stop = () => { clearInterval(timer); timer = undefined; };
    const onVisibility = () => {
      if (document.hidden) stop();
      else { load(true); start(); }
    };
    if (!document.hidden) start();
    document.addEventListener("visibilitychange", onVisibility);
    return () => { stop(); document.removeEventListener("visibilitychange", onVisibility); };
  }, [load]);

  async function send(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSending(true);
    try {
      const m = groupId
        ? await lfgClient.postGroupMessage({ groupId, body })
        : reference
        ? await ticketBoardClient.postJobMessage({ reference, body })
        : await orderClient.postMessage({ trackingCode, body });
      setMessages((list) => [...(list ?? []), m]);
      setBody("");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSending(false);
    }
  }

  // keep the newest message in view when one arrives
  const thread = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const el = thread.current;
    if (el) el.scrollTop = el.scrollHeight;
  }, [messages]);

  return (
    <Section title="Messages" className="flex flex-col"
      action={!closed && <Flex align="center" gap="1"><span className="size-1.5 rounded-full bg-green-500" /><Text size="1" color="gray">Live</Text></Flex>}>
      <Text as="p" size="1" color="gray" mb="3">
        {hint ?? "Talk with your coach and our admins here. New messages show up on their own."}
      </Text>
      <div ref={thread} className="flex flex-col gap-2 overflow-y-auto min-h-48 max-h-[min(60vh,560px)] -mx-1 px-1 py-1">
        {messages === null && !error && <Text color="gray" size="2">Loading messages…</Text>}
        {messages?.length === 0 && (
          <Flex direction="column" align="center" justify="center" className="flex-1 py-10 text-center">
            <Text size="2" color="gray">No messages yet.</Text>
            {!closed && <Text size="1" color="gray">Questions about your ticket? Start the conversation below.</Text>}
          </Flex>
        )}
        {messages?.map((m, i) => (
          <div key={i} className={classNames("rounded-lg px-3 py-2 max-w-[85%] border",
            m.mine ? "self-end bg-[var(--accent-a3)] border-[var(--accent-a5)]" : "self-start bg-white/5 border-white/10")}>
            <Flex gap="2" align="center" mb="1" wrap="wrap">
              <Text size="2" weight="bold">{m.mine ? "You" : m.authorName}</Text>
              {!m.mine && <Badge size="1" color={roleColor[m.authorRole ?? ""] ?? "gray"}>{m.authorRole}</Badge>}
              <Text size="1" color="gray">{formatDate(m.createdAt)}</Text>
            </Flex>
            <Text as="p" size="2" className="whitespace-pre-wrap break-words">{m.body}</Text>
          </div>
        ))}
      </div>
      {error && <Callout.Root color="red" mt="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {closed ? (
        <Text as="p" size="1" color="gray" mt="3" className="border-t border-white/10 pt-3">This ticket is closed, so no new messages can be sent.</Text>
      ) : (
        <form onSubmit={send} className="border-t border-white/10 mt-3 pt-3">
          <Flex direction="column" gap="2">
            <TextArea maxLength={2000} rows={3} placeholder="Write a message…" value={body} aria-label="Message"
              onChange={(e) => setBody(e.target.value)} required
              onKeyDown={(e) => {
                // Enter sends, Shift+Enter starts a new line
                if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing) {
                  e.preventDefault();
                  if (body.trim() && !sending) e.currentTarget.form?.requestSubmit();
                }
              }} />
            <Flex justify="between" align="center">
              <Text size="1" color="gray">Enter to send · Shift+Enter for a new line</Text>
              <Button type="submit" disabled={sending || !body.trim()}>{sending ? "Sending…" : "Send"}</Button>
            </Flex>
          </Flex>
        </form>
      )}
    </Section>
  );
}
