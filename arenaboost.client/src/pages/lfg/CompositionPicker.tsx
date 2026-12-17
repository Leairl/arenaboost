import { useState } from "react";
import { Button, Flex, IconButton, Select, Text } from "@radix-ui/themes";
import type { LfgBracket, LfgCatalogDto, LfgRole } from "../../clients/ArenaBoost";
import { ANY_DPS, ANY_HEALER, classColor, compLabel, slotsFor, specsOfKind, type SlotKind } from "../../lfg";

const MAX_COMPS = 50;
const kindName = { healer: "healer", dps: "DPS" };

// the compositions a player queues in: fill the empty slots with the players you want beside you, add it, and add
// more to widen your chances. You're grouped once the players beside you match one of them.
export default function CompositionPicker({ catalog, bracket, role, comps, onChange }: {
  catalog: LfgCatalogDto | null;
  bracket: LfgBracket;
  role: LfgRole | undefined;
  comps: string[][];
  onChange: (comps: string[][]) => void;
}) {
  const slots = slotsFor(bracket, role);
  const [draft, setDraft] = useState<string[]>([]);
  // the draft follows the shape: a slot whose kind changed starts empty again
  const filled = slots.map((_, i) => draft[i] ?? "");
  const complete = slots.length > 0 && filled.every(Boolean);
  const key = (c: string[]) => [...c].sort().join("+");
  const duplicate = complete && comps.some((c) => key(c) === key(filled));

  const add = (comp: string[]) => {
    if (comps.length >= MAX_COMPS || comps.some((c) => key(c) === key(comp))) return;
    onChange([...comps, comp]);
    setDraft([]);
  };

  if (slots.length === 0) return null;
  return (
    <Flex direction="column" gap="3">
      {/* the compositions so far */}
      {comps.length === 0 ? (
        <Text size="2" color="gray">No compositions yet. Fill the slots below and add one.</Text>
      ) : (
        <ul className="flex flex-col gap-1.5">
          {comps.map((c, i) => (
            <li key={key(c)} className="flex items-center justify-between gap-2 rounded-md bg-white/5 px-3 py-1.5">
              <Text size="2">
                <Text color="gray">You + </Text>
                {c.map((s, j) => (
                  <span key={j}>{j > 0 && <Text color="gray"> + </Text>}<SlotName catalog={catalog} slot={s} /></span>
                ))}
              </Text>
              <IconButton type="button" size="1" variant="ghost" color="gray" aria-label={`Remove ${compLabel(c)}`}
                onClick={() => onChange(comps.filter((_, j) => j !== i))}>✕</IconButton>
            </li>
          ))}
        </ul>
      )}

      {/* a blank composition to fill */}
      <div className="rounded-md border border-dashed border-white/15 p-3">
        <Text as="div" size="1" color="gray" mb="2">New composition: you +</Text>
        <Flex gap="2" wrap="wrap" align="center">
          {slots.map((kind, i) => (
            <SlotSelect key={`${bracket}-${role}-${i}`} catalog={catalog} kind={kind} value={filled[i]}
              onChange={(v) => setDraft(slots.map((_, j) => (j === i ? v : filled[j])))} />
          ))}
          <Button type="button" variant="soft" disabled={!complete || duplicate || comps.length >= MAX_COMPS} onClick={() => add(filled)}>
            {duplicate ? "Already added" : "Add composition"}
          </Button>
        </Flex>
      </div>
    </Flex>
  );
}

function SlotName({ catalog, slot }: { catalog: LfgCatalogDto | null; slot: string }) {
  if (slot === ANY_HEALER || slot === ANY_DPS) return <Text weight="medium">{slot === ANY_HEALER ? "Any healer" : "Any DPS"}</Text>;
  const [cls, spec] = slot.split(":");
  return <Text weight="medium" style={{ color: classColor(catalog, cls) }}>{spec} {cls}</Text>;
}

function SlotSelect({ catalog, kind, value, onChange }: {
  catalog: LfgCatalogDto | null;
  kind: SlotKind;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <Select.Root value={value || undefined} onValueChange={onChange}>
      <Select.Trigger placeholder={`Pick a ${kindName[kind]}`} className="min-w-44" />
      <Select.Content position="popper">
        <Select.Item value={kind === "healer" ? ANY_HEALER : ANY_DPS}>Any {kindName[kind]}</Select.Item>
        {specsOfKind(catalog, kind).map((c) => (
          <Select.Group key={c.className}>
            <Select.Separator />
            <Select.Label style={{ color: classColor(catalog, c.className) }}>{c.className}</Select.Label>
            {c.specs.map((s) => <Select.Item key={s.key} value={s.key}>{s.spec} {c.className}</Select.Item>)}
          </Select.Group>
        ))}
      </Select.Content>
    </Select.Root>
  );
}
