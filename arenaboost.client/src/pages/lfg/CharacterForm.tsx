import { useState, type FormEvent, type ReactNode } from "react";
import { Button, Callout, Dialog, Flex, Select, Text, TextField } from "@radix-ui/themes";
import type { LfgCatalogDto, LfgCharacterDto, LfgMeDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { regionLabel } from "../../lfg";

// adds a character, or edits one of the player's own: name, realm, region, class and the ratings they enter
// (CR: current rating this season; XP: the highest they ever reached)
export default function CharacterForm({ catalog, character, onSaved, trigger }: {
  catalog: LfgCatalogDto | null;
  character?: LfgCharacterDto;
  onSaved: (me: LfgMeDto) => void;
  trigger: ReactNode;
}) {
  const [open, setOpen] = useState(false);
  const blank = () => ({
    name: character?.name ?? "",
    realm: character?.realmName ?? "",
    region: character?.region ?? "us",
    className: character?.className ?? "",
    battleTag: character?.battleTag ?? "",
    rating2v2: String(character?.rating2v2 || ""),
    best2v2: String(character?.best2v2 || ""),
    rating3v3: String(character?.rating3v3 || ""),
    best3v3: String(character?.best3v3 || ""),
  });
  const [form, setForm] = useState(blank);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (key: keyof ReturnType<typeof blank>) => (value: string) => setForm((f) => ({ ...f, [key]: value }));

  function openChange(next: boolean) {
    if (next) { setForm(blank()); setError(null); }
    setOpen(next);
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      onSaved(await lfgClient.saveCharacter({
        id: character?.id,
        name: form.name,
        realm: form.realm,
        region: form.region,
        className: form.className,
        battleTag: form.battleTag || undefined,
        rating2v2: Number(form.rating2v2) || 0,
        best2v2: Number(form.best2v2) || 0,
        rating3v3: Number(form.rating3v3) || 0,
        best3v3: Number(form.best3v3) || 0,
      }));
      setOpen(false);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Dialog.Root open={open} onOpenChange={openChange}>
      <Dialog.Trigger>{trigger}</Dialog.Trigger>
      <Dialog.Content maxWidth="480px">
        <Dialog.Title>{character ? `Edit ${character.name}` : "Add a character"}</Dialog.Title>
        <Dialog.Description size="2" color="gray" mb="4">
          Enter your current rating (CR) and the highest you've ever reached (XP). Players see them on the board and
          you're matched on your CR, or your XP when you have no CR in that bracket.
        </Dialog.Description>
        <form onSubmit={submit}>
          <Flex direction="column" gap="3">
            <div className="grid grid-cols-2 gap-3">
              <Field label="Character name">
                <TextField.Root required maxLength={12} value={form.name} onChange={(e) => set("name")(e.target.value)} placeholder="Name" />
              </Field>
              <Field label="Class">
                <Select.Root required value={form.className} onValueChange={set("className")}>
                  <Select.Trigger placeholder="Pick a class" />
                  <Select.Content>
                    {catalog?.classes?.map((c) => <Select.Item key={c.name} value={c.name!}>{c.name}</Select.Item>)}
                  </Select.Content>
                </Select.Root>
              </Field>
              <Field label="Realm">
                <TextField.Root required maxLength={40} value={form.realm} onChange={(e) => set("realm")(e.target.value)} placeholder="Area 52" />
              </Field>
              <Field label="Region">
                <Select.Root value={form.region} onValueChange={set("region")}>
                  <Select.Trigger />
                  <Select.Content>
                    {(catalog?.regions ?? ["us", "eu", "kr", "tw"]).map((r) => <Select.Item key={r} value={r}>{regionLabel(r)}</Select.Item>)}
                  </Select.Content>
                </Select.Root>
              </Field>
            </div>

            <div className="grid grid-cols-[3rem_1fr_1fr] gap-x-3 gap-y-2 items-center">
              <span />
              <Text size="1" weight="medium" color="gray">CR (current)</Text>
              <Text size="1" weight="medium" color="gray">XP (best ever)</Text>
              <Text size="2" weight="medium">2v2</Text>
              <Rating label="2v2 current rating" value={form.rating2v2} onChange={set("rating2v2")} />
              <Rating label="2v2 best rating" value={form.best2v2} onChange={set("best2v2")} />
              <Text size="2" weight="medium">3v3</Text>
              <Rating label="3v3 current rating" value={form.rating3v3} onChange={set("rating3v3")} />
              <Rating label="3v3 best rating" value={form.best3v3} onChange={set("best3v3")} />
            </div>

            <Field label="BattleTag (optional)">
              <TextField.Root maxLength={64} value={form.battleTag} onChange={(e) => set("battleTag")(e.target.value)} placeholder="Name#1234" />
              <Text size="1" color="gray">Shown to the players in a group with you, so you can add each other.</Text>
            </Field>

            {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
            <Flex gap="3" justify="end" mt="2">
              <Dialog.Close><Button type="button" variant="soft" color="gray">Cancel</Button></Dialog.Close>
              <Button type="submit" disabled={saving || !form.className}>{saving ? "Saving…" : character ? "Save" : "Add character"}</Button>
            </Flex>
          </Flex>
        </form>
      </Dialog.Content>
    </Dialog.Root>
  );
}

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="flex flex-col gap-1 min-w-0">
      <Text size="2" weight="medium">{label}</Text>
      {children}
    </label>
  );
}

function Rating({ label, value, onChange }: { label: string; value: string; onChange: (v: string) => void }) {
  return (
    <TextField.Root aria-label={label} type="number" inputMode="numeric" min={0} max={4000} step={1} placeholder="0"
      value={value} onChange={(e) => onChange(e.target.value)} />
  );
}
