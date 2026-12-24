import { useEffect, useState, type FormEvent } from "react";
import { Button, Callout, Flex, Switch, Text, TextField } from "@radix-ui/themes";
import type { MatchmakingSettingsDto } from "../../clients/ArenaBoost";
import { errorMessage, matchmakingClient } from "../../api";
import { Section } from "../../components/TicketParts";

// what the Matchmaking subscription costs, and whether it is on sale
export default function AdminMatchmakingSettings() {
  const [settings, setSettings] = useState<MatchmakingSettingsDto | null>(null);
  const [price, setPrice] = useState("");
  const [on, setOn] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    matchmakingClient.adminSettings().then((s) => {
      setSettings(s);
      setPrice(String(s.monthlyPrice ?? 0));
      setOn(!!s.onSale);
    }).catch((e) => setError(errorMessage(e)));
  }, []);

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaved(false);
    setSaving(true);
    try {
      const s = await matchmakingClient.adminUpdateSettings({ onSale: on, monthlyPrice: Number(price) });
      setSettings(s);
      setSaved(true);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Section title="Matchmaking subscription" action={settings && <Text size="1" color="gray">{settings.activeSubscribers} active subscriber{settings.activeSubscribers === 1 ? "" : "s"}</Text>}>
      {!settings && !error && <Text size="2" color="gray">Loading…</Text>}
      {settings && (
        <form onSubmit={save}>
          <Flex gap="4" align="end" wrap="wrap">
            <Text as="label" size="2">
              <Flex gap="2" align="center">
                <Switch checked={on} onCheckedChange={setOn} />
                On sale in the services list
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
            Subscribers get partners you find for them, sessions you set up, and one live VOD review call a month. A new price applies to new subscribers; current subscribers keep theirs until they cancel. Taking it off sale hides it from the services list and stops new subscriptions; current subscribers keep theirs.
          </Text>
        </form>
      )}
      {error && <Callout.Root color="red" mt="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
    </Section>
  );
}
