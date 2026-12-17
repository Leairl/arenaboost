import { useEffect, useState } from "react";
import { Callout, Flex, Select, Table, Text } from "@radix-ui/themes";
import type { UserDto } from "../../clients/ArenaBoost";
import { adminClient, errorMessage } from "../../api";
import { useAuth } from "../../auth/context";
import { formatDate } from "../../tickets";

const roles = ["Buyer", "Coach", "Advertiser", "Admin"];

export default function AdminUsers() {
  const { user: me } = useAuth();
  const [users, setUsers] = useState<UserDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    adminClient.getUsers().then(setUsers).catch((e) => setError(errorMessage(e)));
  }, []);

  async function run(action: () => Promise<UserDto>) {
    setError(null);
    try {
      const updated = await action();
      setUsers((list) => list?.map((u) => (u.id === updated.id ? updated : u)) ?? null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  function setRole(u: UserDto, role: string) {
    if (role === u.role) return;
    if (role === "Admin" && !confirm(`Make ${u.displayName} an admin? Admins can do everything.`)) return;
    run(() => adminClient.setUserRole({ userId: u.id, role }));
  }

  const sorted = users;

  return (
    <Flex direction="column" gap="3">
      <Text size="2" color="gray">
        Everyone has one role. What a role can do is set on the Roles tab. Role changes reach the user within a minute.
        People who want to coach or advertise apply first; decide those on the Applications tab.
      </Text>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!users && !error && <Text color="gray">Loading users…</Text>}
      {!!sorted?.length && (
        <Table.Root variant="surface">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>ID</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>User</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Discord</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Joined</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell>Role</Table.ColumnHeaderCell>
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {sorted.map((u) => (
              <Table.Row key={u.id}>
                <Table.Cell><Text color="gray">#{u.id}</Text></Table.Cell>
                <Table.Cell>
                  <Text as="div">{u.displayName}</Text>
                  <Text as="div" size="1" color="gray">{u.email}</Text>
                  {u.referredBy && <Text as="div" size="1" color="gray">referred by {u.referredBy}</Text>}
                </Table.Cell>
                <Table.Cell>{u.discordId ?? <Text color="gray">—</Text>}</Table.Cell>
                <Table.Cell>{formatDate(u.createdAt)}</Table.Cell>
                <Table.Cell>
                  <Select.Root size="1" value={u.role} onValueChange={(r) => setRole(u, r)} disabled={u.email === me?.email}>
                    <Select.Trigger variant="soft" />
                    <Select.Content>
                      {roles.map((r) => <Select.Item key={r} value={r}>{r}</Select.Item>)}
                    </Select.Content>
                  </Select.Root>
                </Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
      )}
    </Flex>
  );
}
