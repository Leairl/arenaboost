import { SegmentedControl, Table } from "@radix-ui/themes";
import { nextSort, type KindFilter, type PriceSort } from "./listSort";

// shared controls for the admin tables: filter by service kind, sort by price

export function KindFilterControl({ value, onChange }: { value: KindFilter; onChange: (v: KindFilter) => void }) {
  return (
    <div className="max-w-full overflow-x-auto">
    <SegmentedControl.Root size="1" value={value} onValueChange={(v) => onChange(v as KindFilter)}>
      <SegmentedControl.Item value="all">All</SegmentedControl.Item>
      <SegmentedControl.Item value="Hourly">Hourly</SegmentedControl.Item>
      <SegmentedControl.Item value="VodReview">VOD review</SegmentedControl.Item>
      <SegmentedControl.Item value="Custom">Custom</SegmentedControl.Item>
      {/* retired kinds: only old tickets and services have them */}
      <SegmentedControl.Item value="GuaranteedRating">Guaranteed (old)</SegmentedControl.Item>
      <SegmentedControl.Item value="Pilot">Pilot (old)</SegmentedControl.Item>
      <SegmentedControl.Item value="Title">Title (old)</SegmentedControl.Item>
    </SegmentedControl.Root>
    </div>
  );
}

export function PriceHeader({ sort, onChange, label = "Price" }: {
  sort: PriceSort;
  onChange: (s: PriceSort) => void;
  label?: string;
}) {
  const arrow = sort === "desc" ? "↓" : sort === "asc" ? "↑" : "↕";
  const title = sort === "desc" ? "Highest first" : sort === "asc" ? "Lowest first" : "Default order";
  return (
    <Table.ColumnHeaderCell aria-sort={sort === "desc" ? "descending" : sort === "asc" ? "ascending" : "none"}>
      <button type="button" onClick={() => onChange(nextSort(sort))} title={`${title} (click to change)`}
        className="inline-flex items-center gap-1 cursor-pointer hover:text-white">
        {label} <span className={sort === "none" ? "text-white/40" : ""} style={sort === "none" ? undefined : { color: "var(--accent-11)" }}>{arrow}</span>
      </button>
    </Table.ColumnHeaderCell>
  );
}
