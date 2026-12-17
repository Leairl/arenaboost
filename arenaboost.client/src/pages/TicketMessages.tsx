import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Card, Flex, Heading, Text, TextArea } from "@radix-ui/themes";
import classNames from "classnames";
import type { TicketMessageDto } from "../clients/ArenaBoost";
import { errorMessage, orderClient } from "../api";
import { formatDate } from "../tickets";

// how often an open ticket checks for new messages
const POLL_MS = 3000;

const roleColor: Record<string, "blue" | "cyan" | "gray"> = { Admin: "blue", Advertiser: "cyan" };

// the conversation on a ticket between the customer, their advertiser and admins
export default function TicketMessages({ trackingCode, closed }: { trackingCode: string; closed: boolean }) {
  const [messages, setMessages] = useState<TicketMessageDto[] | null>(null);
  const [body, setBody] = useState("");
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback((background: boolean) => {
    orderClient.getMessages(trackingCode)
      .then((list) => {
        // keep the same array when nothing changed, so the list doesn't re-render every few seconds
        setMessages((old) => old && old.length === list.length
          && old.every((m, i) => m.createdAt?.toString() === list[i].createdAt?.toString() && m.body === list[i].body) ? old : list);
        if (background) setError(null);
      })
      // a missed background check (network blip) isn't worth an error box; the next one retries
      .catch((e) => { if (!background) setError(errorMessage(e)); });
  }, [trackingCode]);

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
      const m = await orderClient.postMessage({ trackingCode, body });
      setMessages((list) => [...(list ?? []), m]);
      setBody("");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSending(false);
    }
  }

  return (
    <Card size="3">
      <Flex direction="column" gap="3">
        <Heading size="4">Messages</Heading>
        {messages?.length === 0 && <Text color="gray" size="2">No messages yet.</Text>}
        {messages?.map((m, i) => (
          <div key={i} className={classNames("rounded-md p-3 max-w-[85%]", m.mine ? "self-end bg-white/10" : "self-start bg-white/5")}>
            <Flex gap="2" align="center" mb="1">
              <Text size="2" weight="bold">{m.authorName}</Text>
              <Badge size="1" color={roleColor[m.authorRole ?? ""] ?? "gray"}>{m.authorRole}</Badge>
              <Text size="1" color="gray">{formatDate(m.createdAt)}</Text>
            </Flex>
            <Text as="p" size="2" className="whitespace-pre-wrap">{m.body}</Text>
          </div>
        ))}
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {!closed && (
          <form onSubmit={send}>
            <Flex direction="column" gap="2">
              <TextArea maxLength={2000} placeholder="Write a message…" value={body}
                onChange={(e) => setBody(e.target.value)} required />
              <Button type="submit" disabled={sending || !body.trim()} className="self-end">
                {sending ? "Sending…" : "Send"}
              </Button>
            </Flex>
          </form>
        )}
      </Flex>
    </Card>
  );
}
