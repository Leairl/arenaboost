import { useState, type FormEvent, type ReactNode } from "react";
import { Button, Callout, Checkbox, Flex, Link, SegmentedControl, Select, Table, Text, TextArea } from "@radix-ui/themes";
import type { LfgBracket, LfgCatalogDto, LfgCharacterDto, LfgMeDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { classColor, regionLabel, timeAgo } from "../../lfg";
import { Section } from "../../components/TicketParts";
import LfgPostingCard from "../../components/LfgPostingCard";

// the player's own LFG: their Battle.net link and verified characters, posting a character, and their postings.
// postingActions adds buttons (such as Queue) under each of their postings.
export default function MyLfg({ me, catalog, onChange, postingActions, children }: {
  me: LfgMeDto;
  catalog: LfgCatalogDto | null;
  onChange: (me: LfgMeDto) => void;
  postingActions?: (postingId: number) => ReactNode;
  children?: ReactNode;
}) {
  const characters = me.characters?.filter((c) => c.onAccount) ?? [];

  return (
    <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)] items-start">
      <Flex direction="column" gap="4" className="min-w-0">
        <BattleNetCard me={me} />
        {characters.length > 0 && <Characters characters={characters} catalog={catalog} me={me} onChange={onChange} />}
        {characters.length > 0 && <NewPosting characters={characters} catalog={catalog} me={me} onChange={onChange} />}
      </Flex>
      <Flex direction="column" gap="4" className="min-w-0">
        {children}
        <Section title={`Your postings (${me.postings?.length ?? 0})`}>
          {!me.postings?.length && <Text size="2" color="gray">No postings yet. Post a character to show up on the board.</Text>}
          <Flex direction="column" gap="3">
            {me.postings?.map((p) => (
              <LfgPostingCard key={p.id} posting={p} catalog={catalog} actions={
                <Flex gap="2">
                  {postingActions?.(p.id!)}
                  <ClosePosting id={p.id!} onChange={onChange} />
                </Flex>
              } />
            ))}
          </Flex>
        </Section>
      </Flex>
    </div>
  );
}

// linking Battle.net is how a posting is proven: the site only lists characters on the signed-in account
function BattleNetCard({ me }: { me: LfgMeDto }) {
  const [region, setRegion] = useState(me.region ?? "us");
  const connect = () => window.location.assign(`/api/Lfg/ConnectBattleNet?region=${region}`);

  return (
    <Section title="Battle.net">
      {!me.blizzardEnabled ? (
        <Callout.Root color="amber"><Callout.Text>Battle.net verification isn't set up on this site yet. An admin has to add the Blizzard client first.</Callout.Text></Callout.Root>
      ) : (
        <Flex direction="column" gap="3">
          {me.battleTag ? (
            <Text size="2">
              Linked to <strong>{me.battleTag}</strong> ({regionLabel(me.region)}) · {timeAgo(me.linkedAt)}
            </Text>
          ) : (
            <Text size="2" color="gray">
              Sign in with Battle.net to prove which characters are yours. We read your characters, their class and spec, and
              their PvP ratings and achievements from Blizzard, so every posting is real. We never see your password.
            </Text>
          )}
          <Flex gap="2" align="center" wrap="wrap">
            <Select.Root value={region} onValueChange={setRegion}>
              <Select.Trigger aria-label="Region" />
              <Select.Content>
                {["us", "eu", "kr", "tw"].map((r) => <Select.Item key={r} value={r}>{regionLabel(r)}</Select.Item>)}
              </Select.Content>
            </Select.Root>
            <Button onClick={connect} variant={me.battleTag ? "soft" : "solid"}>
              {me.battleTag ? "Link again to refresh characters" : "Connect Battle.net"}
            </Button>
          </Flex>
        </Flex>
      )}
    </Section>
  );
}

function Characters({ characters, catalog, me, onChange }: {
  characters: LfgCharacterDto[];
  catalog: LfgCatalogDto | null;
  me: LfgMeDto;
  onChange: (me: LfgMeDto) => void;
}) {
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function refresh(id: number) {
    setError(null);
    setBusy(id);
    try {
      const updated = await lfgClient.refreshCharacter({ id });
      onChange({ ...me, characters: me.characters?.map((c) => (c.id === id ? updated : c)) });
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  return (
    <Section title={`Your characters (${characters.length})`}>
      {error && <Callout.Root color="red" mb="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      <Table.Root size="1">
        <Table.Header>
          <Table.Row>
            <Table.ColumnHeaderCell>Character</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell>2v2 / 3v3</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell>Checked</Table.ColumnHeaderCell>
            <Table.ColumnHeaderCell />
          </Table.Row>
        </Table.Header>
        <Table.Body>
          {characters.map((c) => (
            <Table.Row key={c.id} align="center">
              <Table.Cell>
                <Link href={c.armoryUrl} target="_blank" rel="noopener noreferrer" weight="bold" style={{ color: classColor(catalog, c.className) }}>{c.name}</Link>
                <Text as="div" size="1" color="gray">{c.level} {c.className} · {c.realmName}</Text>
              </Table.Cell>
              <Table.Cell className="tabular-nums">{c.pvpCheckedAt ? `${c.rating2v2 || "—"} / ${c.rating3v3 || "—"}` : <Text color="gray">not read yet</Text>}</Table.Cell>
              <Table.Cell><Text size="1" color="gray">{timeAgo(c.pvpCheckedAt)}</Text></Table.Cell>
              <Table.Cell justify="end">
                <Button size="1" variant="ghost" disabled={busy === c.id} onClick={() => refresh(c.id!)}>
                  {busy === c.id ? "Checking…" : "Refresh"}
                </Button>
              </Table.Cell>
            </Table.Row>
          ))}
        </Table.Body>
      </Table.Root>
    </Section>
  );
}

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
  // the spec follows the character: their active spec when it's theirs, else the class's first
  const spec = specs.some((s) => s.name === specChoice) ? specChoice
    : specs.find((s) => s.name === character?.activeSpec)?.name ?? specs[0]?.name ?? "";
  const role = specs.find((s) => s.name === spec)?.role;
  const comps = (catalog?.comps ?? []).filter((c) => c.bracket === bracket && c.slots?.some((slot) =>
    slot === "Healer" ? role === "Healer" : slot === "Melee" ? role === "Melee" || role === "Tank"
      : slot === "Ranged" ? role === "Ranged" : role !== "Healer"));
  const [picked, setPicked] = useState<string[]>([]);
  const chosen = picked.filter((k) => comps.some((c) => c.key === k));
  const [note, setNote] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      const posting = await lfgClient.createPosting({ characterId: Number(characterId), bracket, spec, comps: chosen, note: note || undefined });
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
          <Text size="1" color="gray">Class comes from Blizzard; you pick which of its specs you want to play.</Text>

          <div className="flex flex-col gap-1">
            <Text size="2" weight="medium">Compositions you'd play</Text>
            {comps.length === 0 && <Text size="2" color="gray">No compositions have a place for this spec in {bracket === "TwoVsTwo" ? "2v2" : "3v3"}.</Text>}
            {comps.map((c) => (
              <Text as="label" size="2" key={c.key}>
                <Flex gap="2" align="center">
                  <Checkbox checked={chosen.includes(c.key!)}
                    onCheckedChange={(v) => setPicked((list) => v ? [...list, c.key!] : list.filter((k) => k !== c.key))} />
                  {c.label}
                </Flex>
              </Text>
            ))}
          </div>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Note <Text color="gray" weight="regular">(optional)</Text></Text>
            <TextArea maxLength={500} rows={3} value={note} onChange={(e) => setNote(e.target.value)}
              placeholder="When you play, what you want to work on, voice or not…" />
          </label>

          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <Button type="submit" className="self-start" disabled={saving || !spec || chosen.length === 0}>
            {saving ? "Checking with Blizzard…" : "Post"}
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

