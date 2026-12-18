import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Dialog, Flex, Select, Switch, Table, Text, TextArea, TextField } from "@radix-ui/themes";
import type { BoostService, RatingBracket, ServiceInput, ServiceKind } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { kindLabel } from "../../tickets";
import { ratingPrice } from "../../pricing";
import { KindFilterControl, PriceHeader } from "./listControls";
import { matchesKind, sortByPrice, type KindFilter, type PriceSort } from "./listSort";

const byTheHour = (kind: ServiceKind | undefined) => kind === "Hourly" || kind === "VodReview";
const fixedPriced = (kind: ServiceKind | undefined) => kind === "Pilot" || kind === "Title";

// guaranteed rating sorts by what the whole range costs
const unitPrice = (s: BoostService) =>
  byTheHour(s.kind) ? s.pricePerHour : fixedPriced(s.kind) ? s.fixedPrice
  : ratingPrice(s.ratingBrackets, s.minRating ?? 0, s.maxRating ?? 0);

const perPoint = (n: number | undefined) => `$${n ?? 0}`;
const priceText = (s: BoostService) => {
  if (byTheHour(s.kind)) return `${formatPrice(s.pricePerHour)} / hour`;
  if (fixedPriced(s.kind)) return s.fixedPrice ? `${formatPrice(s.fixedPrice)} fixed` : "not priced yet";
  const rates = (s.ratingBrackets ?? []).map((b) => b.pricePerPoint ?? 0);
  return `${perPoint(Math.min(...rates))}–${perPoint(Math.max(...rates))} / point, ${formatPrice(unitPrice(s))} for ${s.minRating}–${s.maxRating}`;
};

const blank: ServiceInput = {
  game: "World of Warcraft", name: "", description: "", kind: "Hourly", minRating: 0, maxRating: 2400,
  ratingBrackets: [], pricePerHour: 20, fixedPrice: 0, isActive: true,
};

// what a new guaranteed-rating service starts with
const firstBrackets: RatingBracket[] = [{ from: 0, to: 1400, pricePerPoint: 0.02 }, { from: 1400, to: 1800, pricePerPoint: 0.1 }];

export default function AdminServices() {
  const [services, setServices] = useState<BoostService[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  // the service being edited: null = dialog closed, "new" = adding one
  const [editing, setEditing] = useState<BoostService | "new" | null>(null);
  const [kind, setKind] = useState<KindFilter>("all");
  const [sort, setSort] = useState<PriceSort>("none");

  const shown = sortByPrice((services ?? []).filter((s) => matchesKind(kind, s.kind)), sort, unitPrice);
  const sections = [
    { title: "On sale", items: shown.filter((s) => s.isActive) },
    { title: "Hidden", items: shown.filter((s) => !s.isActive) },
  ].filter((x) => x.items.length > 0);

  useEffect(() => {
    adminClient.getServices().then(setServices).catch((e) => setError(errorMessage(e)));
  }, []);

  // the service whose on-sale switch is saving
  const [toggling, setToggling] = useState<number | null>(null);

  // puts a service on sale or hides it, straight from the table
  async function toggleActive(s: BoostService, isActive: boolean) {
    setError(null);
    setToggling(s.id ?? null);
    try {
      const updated = await adminClient.updateService(s.id, { ...toInput(s), isActive });
      setServices((list) => (list ?? []).map((x) => (x.id === updated.id ? updated : x)));
    } catch (e) {
      setError(`${s.name}: ${errorMessage(e)}${fixedPriced(s.kind) && !s.fixedPrice ? " Click Edit to set its price first." : ""}`);
    } finally {
      setToggling(null);
    }
  }

  function saved(s: BoostService) {
    setServices((list) => {
      const rest = (list ?? []).filter((x) => x.id !== s.id);
      return [...rest, s].sort((a, b) => Number(b.isActive) - Number(a.isActive) || a.name!.localeCompare(b.name!));
    });
    setEditing(null);
  }

  return (
    <Flex direction="column" gap="3">
      <Button className="self-start" onClick={() => setEditing("new")}>Add service</Button>
      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!services && !error && <Text color="gray">Loading services…</Text>}

      {!!services?.length && (
        <Flex gap="3" align="center" wrap="wrap">
          <KindFilterControl value={kind} onChange={setKind} />
          {sort !== "none" && <Text size="1" color="gray">Price per hour, per point or fixed, {sort === "desc" ? "highest" : "lowest"} first</Text>}
        </Flex>
      )}
      {services && services.length > 0 && shown.length === 0 && <Text color="gray">No services of this kind.</Text>}

      {sections.map((section) => (
        <Flex key={section.title} direction="column" gap="2">
          <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">
            {section.title} <Text color="gray" weight="regular">({section.items.length})</Text>
          </Text>
          <Table.Root variant="surface">
            <Table.Header>
              <Table.Row>
                <Table.ColumnHeaderCell>Service</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Kind</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Ratings</Table.ColumnHeaderCell>
                <PriceHeader sort={sort} onChange={setSort} />
                <Table.ColumnHeaderCell>Status</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell />
              </Table.Row>
            </Table.Header>
            <Table.Body>
              {section.items.map((s) => (
                <Table.Row key={s.id}>
                  <Table.Cell>
                    <Text as="div">{s.name}</Text>
                    <Text as="div" size="1" color="gray">{s.game}</Text>
                  </Table.Cell>
                  <Table.Cell>{s.kind && kindLabel[s.kind]}</Table.Cell>
                  <Table.Cell>{fixedPriced(s.kind) || s.kind === "VodReview" ? <Text color="gray">—</Text> : `${s.minRating}–${s.maxRating}`}</Table.Cell>
                  <Table.Cell>{priceText(s)}</Table.Cell>
                  <Table.Cell>
                    <Text as="label" size="2">
                      <Flex gap="2" align="center">
                        <Switch size="1" checked={!!s.isActive} disabled={toggling === s.id}
                          onCheckedChange={(v) => toggleActive(s, v)} />
                        {s.isActive ? <Badge color="green">on sale</Badge> : <Badge color="gray">hidden</Badge>}
                      </Flex>
                    </Text>
                  </Table.Cell>
                  <Table.Cell><Button size="1" variant="soft" onClick={() => setEditing(s)}>Edit</Button></Table.Cell>
                </Table.Row>
              ))}
            </Table.Body>
          </Table.Root>
        </Flex>
      ))}

      <Dialog.Root open={editing !== null} onOpenChange={(open) => { if (!open) setEditing(null); }}>
        <Dialog.Content maxWidth="480px">
          {editing !== null && (
            <ServiceForm key={editing === "new" ? "new" : editing.id} service={editing === "new" ? null : editing} onSaved={saved} />
          )}
        </Dialog.Content>
      </Dialog.Root>
    </Flex>
  );
}

// a saved service as the input the API takes back
const toInput = (s: BoostService): ServiceInput => ({
  game: s.game ?? "", name: s.name ?? "", description: s.description ?? "",
  kind: s.kind ?? "GuaranteedRating", pricePerHour: s.pricePerHour ?? 0,
  minRating: s.minRating ?? 0, maxRating: s.maxRating ?? 0,
  ratingBrackets: (s.ratingBrackets ?? []).map((b) => ({ ...b })), fixedPrice: s.fixedPrice ?? 0, isActive: !!s.isActive,
});

function ServiceForm({ service, onSaved }: { service: BoostService | null; onSaved: (s: BoostService) => void }) {
  const [form, setForm] = useState<ServiceInput>(service ? toInput(service) : blank);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (patch: Partial<ServiceInput>) => setForm((f) => ({ ...f, ...patch }));

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      onSaved(service ? await adminClient.updateService(service.id, form) : await adminClient.createService(form));
    } catch (err) {
      setError(errorMessage(err));
      setSaving(false);
    }
  }

  return (
    <form onSubmit={submit}>
      <Flex direction="column" gap="3">
        <Dialog.Title mb="0">{service ? "Edit service" : "Add service"}</Dialog.Title>
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">Game</Text>
          <TextField.Root maxLength={80} value={form.game} onChange={(e) => set({ game: e.target.value })} required />
        </label>
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">Name</Text>
          <TextField.Root maxLength={120} value={form.name} onChange={(e) => set({ name: e.target.value })} required />
        </label>
        <div className="flex flex-col gap-1">
          <Text size="2" weight="medium">Kind</Text>
          <Select.Root value={form.kind} onValueChange={(v) => set({
            kind: v as ServiceKind,
            ratingBrackets: v === "GuaranteedRating" && !form.ratingBrackets?.length ? firstBrackets : form.ratingBrackets,
          })}>
            <Select.Trigger aria-label="Kind" />
            <Select.Content>
              {Object.entries(kindLabel).map(([k, label]) => <Select.Item key={k} value={k}>{label}</Select.Item>)}
            </Select.Content>
          </Select.Root>
          {form.kind === "Pilot" && (
            <Text size="1" color="gray">A coach plays on the buyer's account for one fixed price. Buyers confirm account sharing when they order.</Text>
          )}
          {form.kind === "Title" && (
            <Text size="1" color="gray">The buyer plays on their own character alongside our coaches until they earn the title, for one fixed price.</Text>
          )}
          {form.kind === "VodReview" && (
            <Text size="1" color="gray">A one-on-one call with a pro about the buyer's games, paid by the hour.</Text>
          )}
        </div>
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">Description</Text>
          <TextArea maxLength={2000} value={form.description} onChange={(e) => set({ description: e.target.value })} />
        </label>
        {form.kind === "Hourly" && <Flex gap="3">
          <label className="flex flex-col gap-1 flex-1">
            <Text size="2" weight="medium">Recommended from</Text>
            <TextField.Root type="number" min={0} value={form.minRating}
              onChange={(e) => set({ minRating: Number(e.target.value) })} required />
          </label>
          <label className="flex flex-col gap-1 flex-1">
            <Text size="2" weight="medium">Recommended to</Text>
            <TextField.Root type="number" min={0} value={form.maxRating}
              onChange={(e) => set({ maxRating: Number(e.target.value) })} required />
          </label>
        </Flex>}
        {fixedPriced(form.kind) ? (
          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Price (USD)</Text>
            <TextField.Root type="number" min={1} step="0.01" value={form.fixedPrice}
              onChange={(e) => set({ fixedPrice: Number(e.target.value) })} required />
          </label>
        ) : byTheHour(form.kind) ? (
          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Price per hour (USD)</Text>
            <TextField.Root type="number" min={0} step="0.01" value={form.pricePerHour}
              onChange={(e) => set({ pricePerHour: Number(e.target.value) })} required />
          </label>
        ) : (
          <BracketEditor brackets={form.ratingBrackets ?? []} onChange={(ratingBrackets) => set({ ratingBrackets })} />
        )}
        <Text as="label" size="2">
          <Flex gap="2" align="center">
            <Switch checked={form.isActive} onCheckedChange={(v) => set({ isActive: v })} />
            On sale
          </Flex>
        </Text>
        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        <Flex gap="3" justify="end">
          <Dialog.Close><Button type="button" variant="soft" color="gray">Cancel</Button></Dialog.Close>
          <Button type="submit" disabled={saving}>{saving ? "Saving…" : "Save"}</Button>
        </Flex>
      </Flex>
    </form>
  );
}

// guaranteed-rating price brackets: each starts where the one before ends, so only the first start is typed
function BracketEditor({ brackets, onChange }: { brackets: RatingBracket[]; onChange: (b: RatingBracket[]) => void }) {
  const update = (i: number, patch: Partial<RatingBracket>) => onChange(brackets.map((b, j) => {
    if (j === i) return { ...b, ...patch };
    // moving an end moves the next bracket's start with it
    if (j === i + 1 && patch.to !== undefined) return { ...b, from: patch.to };
    return b;
  }));
  const last = brackets[brackets.length - 1];
  const add = () => onChange([...brackets, {
    from: last?.to ?? 0, to: (last?.to ?? 0) + 100, pricePerPoint: last?.pricePerPoint ?? 0.1,
  }]);
  const min = brackets[0]?.from ?? 0;
  const max = last?.to ?? 0;
  return (
    <div className="flex flex-col gap-2">
      <Text size="2" weight="medium">Price brackets</Text>
      <Text size="1" color="gray">
        Each point gained costs the rate of the bracket it falls in. The brackets set the ratings the service covers.
        Guarantee: the most hours of play to get from the bottom of the service to that rating, or a full refund. Leave
        it empty for no promise.
      </Text>
      <div className="grid grid-cols-[1fr_1fr_1fr_1fr_auto] gap-2 items-center">
        <Text size="1" color="gray">From</Text><Text size="1" color="gray">To</Text>
        <Text size="1" color="gray">USD per point</Text>
        <Text size="1" color="gray">Guarantee (h)</Text><span />
        {brackets.map((b, i) => (
          <div key={i} className="contents">
            <TextField.Root type="number" min={0} value={b.from ?? 0} disabled={i > 0} aria-label={`Bracket ${i + 1} from`}
              onChange={(e) => update(i, { from: Number(e.target.value) })} required />
            <TextField.Root type="number" min={(b.from ?? 0) + 1} value={b.to ?? 0} aria-label={`Bracket ${i + 1} to`}
              onChange={(e) => update(i, { to: Number(e.target.value) })} required />
            <TextField.Root type="number" min={0.0001} step="0.0001" value={b.pricePerPoint ?? 0} aria-label={`Bracket ${i + 1} price per point`}
              onChange={(e) => update(i, { pricePerPoint: Number(e.target.value) })} required />
            <TextField.Root type="number" min={0.5} max={1000} step="0.5" placeholder="none" value={b.guaranteedHours ?? ""}
              aria-label={`Bracket ${i + 1} time guarantee in hours`}
              onChange={(e) => update(i, { guaranteedHours: e.target.value === "" ? undefined : Number(e.target.value) })} />
            {i === brackets.length - 1 && brackets.length > 1
              ? <Button type="button" variant="ghost" color="red" onClick={() => onChange(brackets.slice(0, -1))}>Remove</Button>
              : <span />}
          </div>
        ))}
      </div>
      <Flex justify="between" align="center">
        <Button type="button" variant="soft" size="1" onClick={add}>Add bracket</Button>
        {brackets.length > 0 && (
          <Text size="1" color="gray">{min}–{max} costs {formatPrice(ratingPrice(brackets, min, max))}</Text>
        )}
      </Flex>
    </div>
  );
}
