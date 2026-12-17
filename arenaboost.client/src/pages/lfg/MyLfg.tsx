import { useState, type FormEvent, type ReactNode } from "react";
import { Button, Callout, Flex, Link, SegmentedControl, Select, Table, Text, TextArea } from "@radix-ui/themes";
import type { LfgBracket, LfgCatalogDto, LfgCharacterDto, LfgMeDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { classColor, fitsShape, regionLabel } from "../../lfg";
import { Section } from "../../components/TicketParts";
import LfgPostingRow from "../../components/LfgPostingRow";
import CompositionPicker from "./CompositionPicker";
import CharacterForm from "./CharacterForm";

// the player's own LFG: their characters, posting a character, and their postings.
// postingActions adds buttons (such as Queue) under each of their postings.
export default function MyLfg({ me, catalog, onChange, postingActions, children }: {
  me: LfgMeDto;
  catalog: LfgCatalogDto | null;
  onChange: (me: LfgMeDto) => void;
  postingActions?: (postingId: number) => ReactNode;
  children?: ReactNode;
}) {
  const characters = me.characters ?? [];

  return (
    <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)] items-start">
      <Flex direction="column" gap="4" className="min-w-0">
        <Characters characters={characters} catalog={catalog} onChange={onChange} />
        {characters.length > 0 && <NewPosting characters={characters} catalog={catalog} me={me} onChange={onChange} />}
      </Flex>
      <Flex direction="column" gap="4" className="min-w-0">
        {children}
        <Section title={`Your postings (${me.postings?.length ?? 0})`}>
          {!me.postings?.length && <Text size="2" color="gray">No postings yet. Post a character to show up on the board.</Text>}
          {!!me.postings?.length && (
            <div className="@container">
              <div className="lfg-list">
                {me.postings.map((p) => (
                  <LfgPostingRow key={p.id} posting={p} catalog={catalog} actions={
                    <Flex gap="2">
                      {postingActions?.(p.id!)}
                      <ClosePosting id={p.id!} onChange={onChange} />
                    </Flex>
                  } />
                ))}
              </div>
            </div>
          )}
        </Section>
      </Flex>
    </div>
  );
}

// the player's characters, with the ratings they entered, and the way to add, edit or remove them
function Characters({ characters, catalog, onChange }: {
  characters: LfgCharacterDto[];
  catalog: LfgCatalogDto | null;
  onChange: (me: LfgMeDto) => void;
}) {
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function remove(c: LfgCharacterDto) {
    if (!confirm(`Remove ${c.name}?`)) return;
    setError(null);
    setBusy(c.id!);
    try {
      onChange(await lfgClient.removeCharacter({ id: c.id }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  const add = <CharacterForm catalog={catalog} onSaved={onChange} trigger={<Button size="1">Add character</Button>} />;
  return (
    <Section title={`Your characters (${characters.length})`} action={characters.length > 0 ? add : undefined}>
      {error && <Callout.Root color="red" mb="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {characters.length === 0 ? (
        <Flex direction="column" gap="3" align="start">
          <Text size="2" color="gray">
            Add the characters you want to play: name, realm, class, and your current rating (CR) and best ever (XP)
            in 2v2 and 3v3. Then post one to show up on the board.
          </Text>
          <CharacterForm catalog={catalog} onSaved={onChange} trigger={<Button>Add your first character</Button>} />
        </Flex>
      ) : (
        <Table.Root size="1">
          <Table.Header>
            <Table.Row>
              <Table.ColumnHeaderCell>Character</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell justify="end">2v2 CR / XP</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell justify="end">3v3 CR / XP</Table.ColumnHeaderCell>
              <Table.ColumnHeaderCell />
            </Table.Row>
          </Table.Header>
          <Table.Body>
            {characters.map((c) => (
              <Table.Row key={c.id} align="center">
                <Table.Cell>
                  <Link href={c.armoryUrl} target="_blank" rel="noopener noreferrer" weight="bold" style={{ color: classColor(catalog, c.className) }}>{c.name}</Link>
                  <Text as="div" size="1" color="gray">{c.className} · {c.realmName} ({regionLabel(c.region)})</Text>
                </Table.Cell>
                <Table.Cell justify="end" className="tabular-nums whitespace-nowrap">{pair(c.rating2v2, c.best2v2)}</Table.Cell>
                <Table.Cell justify="end" className="tabular-nums whitespace-nowrap">{pair(c.rating3v3, c.best3v3)}</Table.Cell>
                <Table.Cell justify="end">
                  <Flex gap="3" justify="end">
                    <CharacterForm catalog={catalog} character={c} onSaved={onChange} trigger={<Button size="1" variant="ghost">Edit</Button>} />
                    <Button size="1" variant="ghost" color="gray" disabled={busy === c.id} onClick={() => remove(c)}>Remove</Button>
                  </Flex>
                </Table.Cell>
              </Table.Row>
            ))}
          </Table.Body>
        </Table.Root>
      )}
    </Section>
  );
}

const pair = (current?: number, best?: number) => (
  <>{current || <Text color="gray">–</Text>} <Text color="gray">/</Text> {best || <Text color="gray">–</Text>}</>
);

function NewPosting({ characters, catalog, me, onChange }: {
  characters: LfgCharacterDto[];
  catalog: LfgCatalogDto | null;
  me: LfgMeDto;
  onChange: (me: LfgMeDto) => void;
}) {
  const [characterId, setCharacterId] = useState(String(characters[0]?.id ?? ""));
  const [bracket, setBracket] = useState<LfgBracket>("ThreeVsThree");
  const character = characters.find((c) => String(c.id) === characterId);
  const specs = catalog?.classes?.find((c) => c.name === character?.className)?.specs ?? [];
  const [specChoice, setSpec] = useState("");
  // the spec follows the character: the one picked when it's the class's, else the class's first that isn't a tank
  const spec = specs.some((s) => s.name === specChoice) ? specChoice
    : (specs.find((s) => s.role !== "Tank") ?? specs[0])?.name ?? "";
  const role = specs.find((s) => s.name === spec)?.role;
  // the compositions added so far; ones that don't fit the chosen spec and bracket are left out
  const [picked, setPicked] = useState<string[][]>([]);
  const comps = picked.filter((c) => fitsShape(catalog, c, bracket, role));
  const [note, setNote] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      const posting = await lfgClient.createPosting({ characterId: Number(characterId), bracket, spec, comps, note: note || undefined });
      onChange({ ...me, postings: [posting, ...(me.postings ?? [])] });
      setNote("");
      setPicked([]);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Section title="Post a character">
      <form onSubmit={submit}>
        <Flex direction="column" gap="3">
          <Flex gap="3" wrap="wrap">
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Character</Text>
              <Select.Root value={characterId} onValueChange={setCharacterId}>
                <Select.Trigger />
                <Select.Content>
                  {characters.map((c) => <Select.Item key={c.id} value={String(c.id)}>{c.name} · {c.className}</Select.Item>)}
                </Select.Content>
              </Select.Root>
            </label>
            <label className="flex flex-col gap-1">
              <Text size="2" weight="medium">Spec</Text>
              <Select.Root value={spec} onValueChange={setSpec}>
                <Select.Trigger />
                <Select.Content>
                  {specs.map((s) => <Select.Item key={s.name} value={s.name!}>{s.name}</Select.Item>)}
                </Select.Content>
              </Select.Root>
            </label>
            <div className="flex flex-col gap-1">
              <Text size="2" weight="medium">Bracket</Text>
              <SegmentedControl.Root value={bracket} onValueChange={(v) => setBracket(v as LfgBracket)}>
                <SegmentedControl.Item value="TwoVsTwo">2v2</SegmentedControl.Item>
                <SegmentedControl.Item value="ThreeVsThree">3v3</SegmentedControl.Item>
              </SegmentedControl.Root>
            </div>
          </Flex>
          <Text size="1" color="gray">The class comes from the character; pick which of its specs you want to play.</Text>

          <div className="flex flex-col gap-2">
            <Text size="2" weight="medium">Compositions you'd play</Text>
            <Text size="1" color="gray">
              Every group has one healer: {bracket === "TwoVsTwo" ? "a healer and a DPS" : "a healer and two DPS"}. List the
              players you want beside you; add more compositions to find partners sooner. You're grouped when the
              players beside you match one of them, and they listed you too.
            </Text>
            <CompositionPicker catalog={catalog} bracket={bracket} role={role} comps={comps} onChange={setPicked} />
          </div>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Note <Text color="gray" weight="regular">(optional)</Text></Text>
            <TextArea maxLength={500} rows={3} value={note} onChange={(e) => setNote(e.target.value)}
              placeholder="When you play, what you want to work on, voice or not…" />
          </label>

          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <Button type="submit" className="self-start" disabled={saving || !spec || comps.length === 0}>
            {saving ? "Posting…" : "Post"}
          </Button>
        </Flex>
      </form>
    </Section>
  );
}

function ClosePosting({ id, onChange }: { id: number; onChange: (me: LfgMeDto) => void }) {
  const [busy, setBusy] = useState(false);
  return (
    <Button size="1" variant="soft" color="gray" disabled={busy} onClick={async () => {
      if (!confirm("Close this posting? It leaves the board and the queue.")) return;
      setBusy(true);
      try {
        onChange(await lfgClient.closePosting({ id }));
      } catch (e) {
        alert(errorMessage(e));
        setBusy(false);
      }
    }}>
      Close
    </Button>
  );
}

