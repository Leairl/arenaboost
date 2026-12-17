import { useEffect, useState } from "react";
import { Link as RouterLink } from "react-router";
import { Badge, Button, Callout, Code, Flex, Table, Text } from "@radix-ui/themes";
import type { LfgGroupDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { bracketLabel, regionLabel, timeAgo } from "../../lfg";
import AdminLfgSettings from "./AdminLfgSettings";
import AdminMatchmaking from "./AdminMatchmaking";

const statusColor = { Proposed: "blue", Formed: "green", Disbanded: "gray" } as const;

// LFG groups for admins: formed groups waiting for a Discord group come first
export default function AdminLfg() {
  const [groups, setGroups] = useState<LfgGroupDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<number | null>(null);

  useEffect(() => {
    lfgClient.adminGroups().then((d) => setGroups(d.groups ?? [])).catch((e) => setError(errorMessage(e)));
  }, []);

  async function act(id: number, action: () => Promise<void>) {
    setError(null);
    setBusy(id);
    try {
      await action();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  const markReady = (g: LfgGroupDto) => act(g.id!, async () => {
    const updated = await lfgClient.setGroupDiscord({ groupId: g.id, inviteUrl: g.discordInviteUrl, ready: true });
    setGroups((list) => list?.map((x) => (x.id === updated.id ? updated : x)) ?? null);
  });
  const close = (g: LfgGroupDto) => act(g.id!, async () => {
    if (!confirm(g.status === "Proposed"
      ? `Close group #${g.id}? Everyone in it goes back into the queue.`
      : `Close group #${g.id}? Its chat and Discord details stop being available to the members.`)) return;
    setGroups((await lfgClient.adminCloseGroup({ id: g.id })).groups ?? []);
  });

  return (
    <Flex direction="column" gap="3">
      <AdminLfgSettings />
      <AdminMatchmaking />
      <Text size="3" weight="bold" mt="3">LFG groups</Text>
      <Text size="2" color="gray">
        Groups the LFG queue matched. Once a group forms, make a Discord group with the members' Discord IDs and mark it set
        up, unless the members already did it themselves.
      </Text>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!groups && !error && <Text color="gray">Loading groups…</Text>}
      {groups?.length === 0 && <Text color="gray">No LFG groups in the last two weeks.</Text>}
      {!!groups?.length && (
        <Table.Root variant="surface">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>Group</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Players</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Discord</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell />
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {groups.map((g) => (
              <Table.Row key={g.id}>
                <Table.Cell>
                  <Flex gap="2" align="center">
                    <span className="font-mono">#{g.id}</span>
                    <Badge color={statusColor[g.status ?? "Proposed"]}>{g.status}</Badge>
                  </Flex>
                  <Text as="div" size="1" color="gray">{g.bracket && bracketLabel[g.bracket]} · {g.compLabel} · {regionLabel(g.region)}</Text>
                  <Text as="div" size="1" color="gray">{timeAgo(g.formedAt ?? g.createdAt)}</Text>
                </Table.Cell>
                <Table.Cell>
                  {g.members?.map((m, i) => (
                    <Text as="div" size="1" key={i}>
                      {m.characterName} <Text color="gray">({m.spec} {m.className}, {m.rating})</Text>{" "}
                      <Code size="1" variant="ghost">{m.discordId ?? "no Discord"}</Code>
                    </Text>
                  ))}
                </Table.Cell>
                <Table.Cell>
                  {g.discordReadyAt ? <Badge color="green">Set up by {g.discordReadyBy}</Badge>
                    : g.status === "Formed" ? <Badge color="amber">Needs setting up</Badge> : <Text color="gray">—</Text>}
                </Table.Cell>
                <Table.Cell>
                  <Flex gap="2" justify="end" wrap="wrap">
                    <Button asChild size="1" variant="soft"><RouterLink to={`/lfg/groups/${g.id}`}>Open</RouterLink></Button>
                    {g.status === "Formed" && !g.discordReadyAt && (
                      <Button size="1" disabled={busy === g.id} onClick={() => markReady(g)}>Discord is set up</Button>
                    )}
                    {g.status !== "Disbanded" && (
                      <Button size="1" variant="soft" color="gray" disabled={busy === g.id} onClick={() => close(g)}>Close</Button>
                    )}
                  </Flex>
                </Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
      )}
    </Flex>
  );
}
