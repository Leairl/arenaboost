import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Link as RouterLink, useParams } from "react-router";
import { Badge, Button, Callout, Checkbox, Code, Flex, Link, Text, TextField } from "@radix-ui/themes";
import type { LfgGroupDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { bracketLabel, classColor, regionLabel, roleColor, roleLabel, timeAgo, useLfgCatalog } from "../../lfg";
import { Field, Section } from "../../components/TicketParts";
import TicketMessages from "../TicketMessages";

const statusBadge = { Proposed: ["blue", "Waiting for everyone to accept"], Formed: ["green", "Formed"], Disbanded: ["gray", "Closed"] } as const;

// one LFG group: who's in it, accepting it, then the members' chat and Discord setup
export default function LfgGroup() {
  const { id } = useParams();
  const groupId = Number(id);
  const catalog = useLfgCatalog();
  const [group, setGroup] = useState<LfgGroupDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(() => {
    lfgClient.group(groupId).then((g) => { setGroup(g); setError(null); }).catch((e) => setError(errorMessage(e)));
  }, [groupId]);
  useEffect(load, [load]);

  // while it's waiting for answers, watch for the others accepting
  useEffect(() => {
    if (group?.status !== "Proposed") return;
    const timer = setInterval(() => { if (!document.hidden) load(); }, 5000);
    return () => clearInterval(timer);
  }, [group?.status, load]);

  async function respond(accept: boolean) {
    if (!accept && !confirm("Decline this group? The others go back into the queue, and you leave it.")) return;
    setBusy(true);
    try {
      setGroup(await lfgClient.respondToGroup({ groupId, accept }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  if (error && !group) return <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>;
  if (!group) return <Text color="gray">Loading group…</Text>;

  const me = group.members?.find((m) => m.isMe);
  const [color, label] = statusBadge[group.status ?? "Proposed"];

  return (
    <Flex direction="column" gap="5">
      <Flex justify="between" align="end" gap="4" wrap="wrap">
        <div>
          <div className="eyebrow font-mono !text-sm mb-2">LFG group #{group.id}</div>
          <h1 className="display text-3xl md:text-4xl text-white">
            {group.bracket && bracketLabel[group.bracket]} · {group.compLabel}
          </h1>
          <Text as="p" size="2" color="gray" mt="2">{regionLabel(group.region)} · matched {timeAgo(group.createdAt)}</Text>
        </div>
        <Badge size="3" variant="soft" color={color}>{label}</Badge>
      </Flex>

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      {group.status === "Proposed" && me && (
        <Callout.Root color="blue">
          <Callout.Text>
            {me.accepted
              ? "You accepted. Waiting for the others; this page updates on its own."
              : <>The queue matched you with these players. Accept by {new Date(group.respondBy!).toLocaleTimeString()}, or the group falls apart.</>}
          </Callout.Text>
          {!me.accepted && (
            <Flex gap="2" mt="2">
              <Button disabled={busy} onClick={() => respond(true)}>Accept</Button>
              <Button disabled={busy} variant="soft" color="gray" onClick={() => respond(false)}>Decline</Button>
            </Flex>
          )}
        </Callout.Root>
      )}
      {group.status === "Disbanded" && (
        <Callout.Root color="gray"><Callout.Text>This group is closed. <RouterLink className="underline" to="/lfg">Back to LFG</RouterLink></Callout.Text></Callout.Root>
      )}

      <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)] items-start">
        <Flex direction="column" gap="4" className="min-w-0">
          <Section title="Players">
            <Flex direction="column" gap="3">
              {group.members?.map((m, i) => (
                <div key={i} className="rounded-md bg-white/5 px-3 py-2">
                  <Flex justify="between" align="center" gap="2" wrap="wrap">
                    <Text weight="bold" style={{ color: classColor(catalog, m.className) }}>
                      {m.characterName}{m.isMe && <Text color="gray" weight="regular"> (you)</Text>}
                    </Text>
                    {group.status === "Proposed" && (m.accepted ? <Badge color="green">Accepted</Badge> : <Badge color="gray">Waiting</Badge>)}
                  </Flex>
                  <Text as="div" size="2">
                    {m.spec} {m.className} · {m.realmName}
                    {m.role && <Badge ml="2" size="1" variant="soft" color={roleColor[m.role]}>{roleLabel[m.role]}</Badge>}
                  </Text>
                  <Text as="div" size="1" color="gray">Rating {m.rating || "unrated"} (from Blizzard)</Text>
                  {(m.discordId || m.battleTag) && (
                    <Flex gap="3" mt="1" wrap="wrap">
                      {m.displayName && <Text size="1">{m.displayName}</Text>}
                      {m.discordId && <Text size="1" color="gray">Discord <Code size="1" variant="ghost">{m.discordId}</Code></Text>}
                      {m.battleTag && <Text size="1" color="gray">BattleTag <Code size="1" variant="ghost">{m.battleTag}</Code></Text>}
                    </Flex>
                  )}
                </div>
              ))}
            </Flex>
          </Section>

          {group.status === "Formed" && <DiscordSection group={group} onChange={setGroup} />}
        </Flex>

        <div className="min-w-0 lg:sticky lg:top-24">
          {group.status === "Formed" ? (
            <TicketMessages groupId={group.id} closed={false}
              hint="Plan your games with your group here. New messages show up on their own." />
          ) : (
            <Section title="Messages">
              <Text size="2" color="gray">The group chat opens once everyone has accepted.</Text>
            </Section>
          )}
        </div>
      </div>
    </Flex>
  );
}

// any member, or an admin, shares the Discord invite and says when the Discord group is ready
function DiscordSection({ group, onChange }: { group: LfgGroupDto; onChange: (g: LfgGroupDto) => void }) {
  const [invite, setInvite] = useState(group.discordInviteUrl ?? "");
  const [ready, setReady] = useState(!!group.discordReadyAt);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      onChange(await lfgClient.setGroupDiscord({ groupId: group.id, inviteUrl: invite || undefined, ready }));
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Section title="Discord">
      <Flex direction="column" gap="3">
        <Field label="Status">
          {group.discordReadyAt
            ? <Badge color="green">Set up by {group.discordReadyBy} · {timeAgo(group.discordReadyAt)}</Badge>
            : <Badge color="amber">Not set up yet</Badge>}
        </Field>
        {group.discordInviteUrl && (
          <Field label="Invite">
            <Link href={group.discordInviteUrl} target="_blank" rel="noopener noreferrer" size="2">{group.discordInviteUrl} ↗</Link>
          </Field>
        )}
        <Text size="2" color="gray">
          Make a Discord group yourselves and paste its invite here, or wait for an admin to add you all. Everyone's Discord
          is listed under Players.
        </Text>
        <form onSubmit={save}>
          <Flex direction="column" gap="2">
            <TextField.Root placeholder="https://discord.gg/…" value={invite} onChange={(e) => setInvite(e.target.value)} maxLength={200} />
            <Text as="label" size="2">
              <Flex gap="2" align="center">
                <Checkbox checked={ready} onCheckedChange={(v) => setReady(v === true)} />
                The Discord group is set up
              </Flex>
            </Text>
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            <Button type="submit" className="self-start" disabled={saving}>{saving ? "Saving…" : "Save"}</Button>
          </Flex>
        </form>
      </Flex>
    </Section>
  );
}
