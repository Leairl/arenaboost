import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Dialog, Flex, Select, Switch, Table, Text, TextArea, TextField } from "@radix-ui/themes";
import type { BoostService, ServiceInput, ServiceKind } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { kindLabel, retiredKinds } from "../../tickets";
import { ratingPrice } from "../../pricing";
import { KindFilterControl, PriceHeader } from "./listControls";
import { matchesKind, sortByPrice, type KindFilter, type PriceSort } from "./listSort";

// the kinds that can be added and sold; both are paid by the hour
const soldKinds: ServiceKind[] = ["Hourly", "VodReview"];
const sellable = (s: BoostService) => !!s.kind && soldKinds.includes(s.kind);
const retired = (s: BoostService) => !!s.kind && retiredKinds.includes(s.kind);
const fixedPriced = (kind: ServiceKind | undefined) => kind === "Pilot" || kind === "Title";

// guaranteed rating sorts by what the whole range costs
const unitPrice = (s: BoostService) =>
  sellable(s) ? s.pricePerHour : fixedPriced(s.kind) ? s.fixedPrice
  : ratingPrice(s.ratingBrackets, s.minRating ?? 0, s.maxRating ?? 0);

const perPoint = (n: number | undefined) => `$${n ?? 0}`;
const priceText = (s: BoostService) => {
  if (s.kind === "Custom") return "set on each ticket";
  if (sellable(s)) return `${formatPrice(s.pricePerHour)} / hour` + (s.highRating != null ? `, ${formatPrice(s.highRatingPricePerHour)} from ${s.highRating}` : "");
  if (fixedPriced(s.kind)) return s.fixedPrice ? `${formatPrice(s.fixedPrice)} fixed` : "not priced yet";
  const rates = (s.ratingBrackets ?? []).map((b) => b.pricePerPoint ?? 0);
  return `${perPoint(Math.min(...rates))}–${perPoint(Math.max(...rates))} / point, ${formatPrice(unitPrice(s))} for ${s.minRating}–${s.maxRating}`;
};

const blank: ServiceInput = {
  game: "World of Warcraft", name: "", description: "", kind: "Hourly", minRating: 0, maxRating: 2400,
  ratingBrackets: [], pricePerHour: 25, fixedPrice: 0, isActive: true,
};

export default function AdminServices() {
  const [services, setServices] = useState<BoostService[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  // the service being edited: null = dialog closed, "new" = adding one
  const [editing, setEditing] = useState<BoostService | "new" | null>(null);
  const [kind, setKind] = useState<KindFilter>("all");
  const [sort, setSort] = useState<PriceSort>("none");

  const shown = sortByPrice((services ?? []).filter((s) => matchesKind(kind, s.kind)), sort, unitPrice);
  const sections = [
    { title: "On sale", items: shown.filter((s) => s.isActive && sellable(s)) },
    { title: "Hidden", items: shown.filter((s) => !s.isActive && sellable(s)) },
    { title: "Custom tickets", items: shown.filter((s) => s.kind === "Custom"), note: "Opened by admins for a customer, with their own description and price. Not listed on the site." },
    { title: "Retired", items: shown.filter(retired), note: "Can't be ordered or put on sale. Kept for the tickets already sold." },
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
      setError(`${s.name}: ${errorMessage(e)}`);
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
          {sort !== "none" && <Text size="1" color="gray">Sorted by price, {sort === "desc" ? "highest" : "lowest"} first</Text>}
        </Flex>
      )}
      {services && services.length > 0 && shown.length === 0 && <Text color="gray">No services of this kind.</Text>}

      {sections.map((section) => (
        <Flex key={section.title} direction="column" gap="2">
          <Text size="2" weight="bold" className="uppercase tracking-wider text-white/70">
            {section.title} <Text color="gray" weight="regular">({section.items.length})</Text>
          </Text>
          {section.note && <Text size="1" color="gray">{section.note}</Text>}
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
                  <Table.Cell>{s.kind !== "Hourly" && s.kind !== "GuaranteedRating" ? <Text color="gray">—</Text> : `${s.minRating}–${s.maxRating}`}</Table.Cell>
                  <Table.Cell>{priceText(s)}</Table.Cell>
                  <Table.Cell>
                    {!sellable(s) ? <Badge color="gray">{retired(s) ? "retired" : "admins only"}</Badge> : <Text as="label" size="2">
                      <Flex gap="2" align="center">
                        <Switch size="1" checked={!!s.isActive} disabled={toggling === s.id}
                          onCheckedChange={(v) => toggleActive(s, v)} />
                        {s.isActive ? <Badge color="green">on sale</Badge> : <Badge color="gray">hidden</Badge>}
                      </Flex>
                    </Text>}
                  </Table.Cell>
                  <Table.Cell>{sellable(s) && <Button size="1" variant="soft" onClick={() => setEditing(s)}>Edit</Button>}</Table.Cell>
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
  kind: s.kind ?? "Hourly", pricePerHour: s.pricePerHour ?? 0,
  highRating: s.highRating, highRatingPricePerHour: s.highRatingPricePerHour,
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
          <Select.Root value={form.kind} onValueChange={(v) => set({ kind: v as ServiceKind })}>
            <Select.Trigger aria-label="Kind" />
            <Select.Content>
              {soldKinds.map((k) => <Select.Item key={k} value={k}>{kindLabel[k]}</Select.Item>)}
            </Select.Content>
          </Select.Root>
          {form.kind === "Hourly" && (
            <Text size="1" color="gray">The buyer plays their own character with a coach in their group, paid by the hour.</Text>
          )}
          {form.kind === "VodReview" && (
            <Text size="1" color="gray">A one-on-one call with a pro about the buyer's games, paid by the hour.</Text>
          )}
        </div>
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">Description</Text>
          <TextArea maxLength={2000} value={form.description} onChange={(e) => set({ description: e.target.value })} />
          <Text size="1" color="gray">Say what the buyer gets. Don't promise a rating or title.</Text>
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
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">Price per hour (USD)</Text>
          <TextField.Root type="number" min={0} step="0.01" value={form.pricePerHour}
            onChange={(e) => set({ pricePerHour: Number(e.target.value) })} required />
        </label>
        {form.kind === "Hourly" && <div className="flex flex-col gap-1">
          <Flex gap="3">
            <label className="flex flex-col gap-1 flex-1">
              <Text size="2" weight="medium">Higher price from rating</Text>
              <TextField.Root type="number" min={1} max={10000} value={form.highRating ?? ""}
                onChange={(e) => set({ highRating: e.target.value === "" ? undefined : Number(e.target.value) })} />
            </label>
            <label className="flex flex-col gap-1 flex-1">
              <Text size="2" weight="medium">Higher price per hour (USD)</Text>
              <TextField.Root type="number" min={0.01} step="0.01" value={form.highRatingPricePerHour ?? ""}
                onChange={(e) => set({ highRatingPricePerHour: e.target.value === "" ? undefined : Number(e.target.value) })} />
            </label>
          </Flex>
          <Text size="1" color="gray">Customers at this rating or above pay the higher price. Leave both empty for one price.</Text>
        </div>}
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
