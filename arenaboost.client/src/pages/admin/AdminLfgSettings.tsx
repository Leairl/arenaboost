import { useEffect, useState, type FormEvent } from "react";
import { Button, Callout, Flex, Switch, Text, TextField } from "@radix-ui/themes";
import type { LfgSettingsDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { Section } from "../../components/TicketParts";

// what the Matchmaking membership costs, and whether it is on sale (the queue then needs it)
export default function AdminLfgSettings() {
  const [settings, setSettings] = useState<LfgSettingsDto | null>(null);
  const [price, setPrice] = useState("");
  const [on, setOn] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    lfgClient.adminSettings().then((s) => {
      setSettings(s);
      setPrice(String(s.monthlyPrice ?? 0));
      setOn(!!s.paywallEnabled);
    }).catch((e) => setError(errorMessage(e)));
  }, []);

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaved(false);
    setSaving(true);
    try {
      const s = await lfgClient.adminUpdateSettings({ paywallEnabled: on, monthlyPrice: Number(price) });
      setSettings(s);
      setSaved(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Section title="Matchmaking membership" action={settings && <Text size="1" color="gray">{settings.activeSubscribers} active member{settings.activeSubscribers === 1 ? "" : "s"}</Text>}>
      {!settings && !error && <Text size="2" color="gray">Loading…</Text>}
      {settings && (
        <form onSubmit={save}>
          <Flex gap="4" align="end" wrap="wrap">
            <Text as="label" size="2">
              <Flex gap="2" align="center">
                <Switch checked={on} onCheckedChange={setOn} />
                Sell the membership (the queue needs it)
              </Flex>
            </Text>
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Price per month (USD)</Text>
              <TextField.Root type="number" min={0} step="0.01" className="w-36" value={price} onChange={(e) => setPrice(e.target.value)} required>
                <TextField.Slot>$</TextField.Slot>
              </TextField.Root>
            </label>
            <Button type="submit" disabled={saving}>{saving ? "Saving…" : "Save"}</Button>
            {saved && <Text size="2" color="green">Saved</Text>}
          </Flex>
          <Text as="p" size="1" color="gray" mt="2">
            Members get the queue, sessions you set up for them, and one VOD review a month. A new price applies to new members; current members keep theirs until they cancel. Browsing and posting are always free. Turning it off stops new memberships and opens the queue to everyone.
          </Text>
        </form>
      )}
      {error && <Callout.Root color="red" mt="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
    </Section>
  );
}
