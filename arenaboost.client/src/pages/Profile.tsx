import { useState, type FormEvent } from "react";
import { Badge, Button, Callout, Card, Flex, Text, TextField } from "@radix-ui/themes";
import { accountClient, errorMessage } from "../api";
import { useAuth } from "../auth/context";
import PageHeader from "../components/PageHeader";

export default function Profile() {
  const { user, setUser } = useAuth();
  const [displayName, setDisplayName] = useState(user?.displayName ?? "");
  const [discordId, setDiscordId] = useState(user?.discordId ?? "");
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaved(false);
    setSaving(true);
    try {
      setUser(await accountClient.updateProfile({ displayName, discordId: discordId || undefined }));
      setSaved(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <>
      <PageHeader eyebrow="Account" title="Profile" />
      <Card size="3" className="max-w-md">
        <form onSubmit={submit}>
          <Flex direction="column" gap="4">
            <Flex gap="2" align="center">
              <Text size="2" color="gray">{user?.email}</Text>
              <Badge>{user?.role}</Badge>
            </Flex>
            {user?.requestedRole && (
              <Callout.Root color="amber">
                <Callout.Text>You asked to be a {user.requestedRole}. An admin will review it.</Callout.Text>
              </Callout.Root>
            )}
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Display name</Text>
              <TextField.Root maxLength={80} value={displayName} onChange={(e) => setDisplayName(e.target.value)} required />
            </label>
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Discord ID</Text>
              <TextField.Root maxLength={64} placeholder="name or name#1234" value={discordId}
                onChange={(e) => setDiscordId(e.target.value)} />
              <Text size="1" color="gray">Boosters need it so admins can add them to customers' Discord groups.</Text>
            </label>
            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            {saved && <Callout.Root color="green"><Callout.Text>Saved.</Callout.Text></Callout.Root>}
            <Button type="submit" disabled={saving} className="self-start">{saving ? "Saving…" : "Save"}</Button>
          </Flex>
        </form>
      </Card>
    </>
  );
}
