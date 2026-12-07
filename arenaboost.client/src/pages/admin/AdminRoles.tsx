import { useEffect, useState } from "react";
import { Badge, Button, Callout, Checkbox, Flex, Table, Text } from "@radix-ui/themes";
import type { RolesDto } from "../../clients/ArenaBoost";
import { adminClient, errorMessage } from "../../api";

// which permissions each role has, like IAM policies; Admin always has all of them
export default function AdminRoles() {
  const [data, setData] = useState<RolesDto | null>(null);
  // edits not saved yet: role -> its permissions
  const [draft, setDraft] = useState<Record<string, Set<string>>>({});
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState<string | null>(null);

  function show(d: RolesDto) {
    setData(d);
    setDraft(Object.fromEntries(d.roles!.map((r) => [r.name!, new Set(r.permissions)])));
  }

  useEffect(() => {
    adminClient.getRoles().then(show).catch((e) => setError(errorMessage(e)));
  }, []);

  function toggle(role: string, permission: string, on: boolean) {
    setDraft((d) => {
      const next = new Set(d[role]);
      if (on) next.add(permission); else next.delete(permission);
      return { ...d, [role]: next };
    });
  }

  const changed = (role: string) => {
    const saved = data?.roles?.find((r) => r.name === role)?.permissions ?? [];
    const now = draft[role] ?? new Set();
    return saved.length !== now.size || saved.some((p) => !now.has(p));
  };

  async function save(role: string) {
    setError(null);
    setSaving(role);
    try {
      show(await adminClient.setRolePermissions({ role, permissions: [...(draft[role] ?? [])] }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setSaving(null);
    }
  }

  if (!data) return error ? <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root> : <Text color="gray">Loading roles…</Text>;

  const groups = [...new Set(data.permissions!.map((p) => p.group!))];

  return (
    <Flex direction="column" gap="3">
      <Text size="2" color="gray">
        Each role is a set of permissions. Tick what a role may do and save it; the change applies right away.
        Granting Admin permissions to another role lets its users manage the site.
      </Text>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      <Table.Root variant="surface">
        <Table.Header>
          <Table.Row>
            <Table.ColumnHeaderCell>Permission</Table.ColumnHeaderCell>
            {data.roles!.map((r) => <Table.ColumnHeaderCell key={r.name} justify="center">{r.name}</Table.ColumnHeaderCell>)}
          </Table.Row>
        </Table.Header>
        <Table.Body>
          {groups.map((g) => [
            <Table.Row key={g}>
              <Table.Cell colSpan={data.roles!.length + 1}><Badge variant="soft">{g}</Badge></Table.Cell>
            </Table.Row>,
            ...data.permissions!.filter((p) => p.group === g).map((p) => (
              <Table.Row key={p.name}>
                <Table.Cell>
                  <Text as="div" size="2">{p.description}</Text>
                  <Text as="div" size="1" color="gray"><code>{p.name}</code></Text>
                </Table.Cell>
                {data.roles!.map((r) => (
                  <Table.Cell key={r.name} justify="center">
                    <Checkbox
                      checked={draft[r.name!]?.has(p.name!) ?? false}
                      disabled={!r.editable}
                      onCheckedChange={(v) => toggle(r.name!, p.name!, v === true)}
                    />
                  </Table.Cell>
                ))}
              </Table.Row>
            )),
          ])}
          <Table.Row>
            <Table.Cell />
            {data.roles!.map((r) => (
              <Table.Cell key={r.name} justify="center">
                {r.editable
                  ? <Button size="1" disabled={!changed(r.name!) || saving !== null} onClick={() => save(r.name!)}>
                      {saving === r.name ? "Saving…" : "Save"}
                    </Button>
                  : <Text size="1" color="gray">always all</Text>}
              </Table.Cell>
            ))}
          </Table.Row>
        </Table.Body>
      </Table.Root>
    </Flex>
  );
}
