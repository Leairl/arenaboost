import { useEffect, useState, type FormEvent } from "react";
import { Badge, Button, Callout, Dialog, Flex, SegmentedControl, Switch, Table, Text, TextArea, TextField } from "@radix-ui/themes";
import type { BoostService, ServiceInput, ServiceKind } from "../../clients/ArenaBoost";
import { adminClient, errorMessage, formatPrice } from "../../api";
import { kindLabel } from "../../tickets";
import { KindFilterControl, PriceHeader } from "./listControls";
import { matchesKind, sortByPrice, type KindFilter, type PriceSort } from "./listSort";

const unitPrice = (s: BoostService) => (s.kind === "Hourly" ? s.pricePerHour : s.pricePerPoint);

const blank: ServiceInput = {
  game: "World of Warcraft", name: "", description: "", kind: "Hourly", minRating: 0, maxRating: 2400,
  pricePerPoint: 0, pricePerHour: 20, isActive: true,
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
    { title: "On sale", items: shown.filter((s) => s.isActive) },
    { title: "Hidden", items: shown.filter((s) => !s.isActive) },
  ].filter((x) => x.items.length > 0);

  useEffect(() => {
    adminClient.getServices().then(setServices).catch((e) => setError(errorMessage(e)));
  }, []);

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
          {sort !== "none" && <Text size="1" color="gray">Price per hour or per point, {sort === "desc" ? "highest" : "lowest"} first</Text>}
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
                  <Table.Cell>{s.minRating}–{s.maxRating}</Table.Cell>
                  <Table.Cell>
                    {s.kind === "Hourly" ? `${formatPrice(s.pricePerHour)} / hour` : `${formatPrice(s.pricePerPoint)} / point`}
                  </Table.Cell>
                  <Table.Cell>{s.isActive ? <Badge color="green">on sale</Badge> : <Badge color="gray">hidden</Badge>}</Table.Cell>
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

function ServiceForm({ service, onSaved }: { service: BoostService | null; onSaved: (s: BoostService) => void }) {
  const [form, setForm] = useState<ServiceInput>(service ? {
    game: service.game ?? "", name: service.name ?? "", description: service.description ?? "",
    kind: service.kind ?? "GuaranteedRating", pricePerHour: service.pricePerHour ?? 0,
    minRating: service.minRating ?? 0, maxRating: service.maxRating ?? 0,
    pricePerPoint: service.pricePerPoint ?? 0, isActive: !!service.isActive,
  } : blank);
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
          <SegmentedControl.Root value={form.kind} onValueChange={(v) => set({ kind: v as ServiceKind })}>
            <SegmentedControl.Item value="Hourly">Hourly</SegmentedControl.Item>
            <SegmentedControl.Item value="GuaranteedRating">Guaranteed rating</SegmentedControl.Item>
          </SegmentedControl.Root>
        </div>
        <label className="flex flex-col gap-1">
          <Text size="2" weight="medium">Description</Text>
          <TextArea maxLength={2000} value={form.description} onChange={(e) => set({ description: e.target.value })} />
        </label>
        <Flex gap="3">
          <label className="flex flex-col gap-1 flex-1">
            <Text size="2" weight="medium">{form.kind === "Hourly" ? "Recommended from" : "Min rating"}</Text>
            <TextField.Root type="number" min={0} value={form.minRating}
              onChange={(e) => set({ minRating: Number(e.target.value) })} required />
          </label>
          <label className="flex flex-col gap-1 flex-1">
            <Text size="2" weight="medium">{form.kind === "Hourly" ? "Recommended to" : "Max rating"}</Text>
            <TextField.Root type="number" min={0} value={form.maxRating}
              onChange={(e) => set({ maxRating: Number(e.target.value) })} required />
          </label>
        </Flex>
        {form.kind === "Hourly" ? (
          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Price per hour (USD)</Text>
            <TextField.Root type="number" min={0} step="0.01" value={form.pricePerHour}
              onChange={(e) => set({ pricePerHour: Number(e.target.value) })} required />
          </label>
        ) : (
          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Price per rating point (USD)</Text>
            <TextField.Root type="number" min={0} step="0.0001" value={form.pricePerPoint}
              onChange={(e) => set({ pricePerPoint: Number(e.target.value) })} required />
          </label>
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
