import { useEffect, useState } from "react";
import { Callout, Flex, SegmentedControl, Select, Text, TextField } from "@radix-ui/themes";
import type { LfgBoardDto, LfgBracket, LfgCatalogDto, LfgRole } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { regionLabel, roleLabel } from "../../lfg";
import LfgPostingCard from "../../components/LfgPostingCard";
import Paginator from "../../components/Paginator";

const PAGE_SIZE = 24;
const ANY = "any";

// every active, verified posting; anyone can browse it
export default function LfgBoard({ catalog }: { catalog: LfgCatalogDto | null }) {
  const [bracket, setBracket] = useState<LfgBracket | typeof ANY>(ANY);
  const [role, setRole] = useState<LfgRole | typeof ANY>(ANY);
  const [region, setRegion] = useState(ANY);
  const [className, setClassName] = useState(ANY);
  const [minRating, setMinRating] = useState("");
  const [page, setPage] = useState(1);
  const [board, setBoard] = useState<LfgBoardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const filterKey = `${bracket}|${role}|${region}|${className}|${minRating}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setPage(1);
  }

  useEffect(() => {
    let live = true;
    const min = Number(minRating);
    lfgClient.board(bracket === ANY ? null : bracket, role === ANY ? null : role, region === ANY ? null : region,
      className === ANY ? null : className, minRating && min > 0 ? min : null, null, page, PAGE_SIZE)
      .then((b) => { if (live) { setBoard(b); setError(null); } })
      .catch((e) => { if (live) setError(errorMessage(e)); });
    return () => { live = false; };
  }, [bracket, role, region, className, minRating, page]);

  return (
    <Flex direction="column" gap="4">
      <Flex gap="3" align="end" wrap="wrap">
        <SegmentedControl.Root value={bracket} onValueChange={(v) => setBracket(v as LfgBracket | typeof ANY)}>
          <SegmentedControl.Item value={ANY}>All</SegmentedControl.Item>
          <SegmentedControl.Item value="TwoVsTwo">2v2</SegmentedControl.Item>
          <SegmentedControl.Item value="ThreeVsThree">3v3</SegmentedControl.Item>
        </SegmentedControl.Root>
        <Select.Root value={role} onValueChange={(v) => setRole(v as LfgRole | typeof ANY)}>
          <Select.Trigger aria-label="Role" />
          <Select.Content>
            <Select.Item value={ANY}>Any role</Select.Item>
            {(["Healer", "Melee", "Ranged", "Tank"] as LfgRole[]).map((r) => <Select.Item key={r} value={r}>{roleLabel[r]}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <Select.Root value={className} onValueChange={setClassName}>
          <Select.Trigger aria-label="Class" />
          <Select.Content>
            <Select.Item value={ANY}>Any class</Select.Item>
            {catalog?.classes?.map((c) => <Select.Item key={c.name} value={c.name!}>{c.name}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <Select.Root value={region} onValueChange={setRegion}>
          <Select.Trigger aria-label="Region" />
          <Select.Content>
            <Select.Item value={ANY}>Any region</Select.Item>
            {catalog?.regions?.map((r) => <Select.Item key={r} value={r}>{regionLabel(r)}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <TextField.Root type="number" min={0} step={100} placeholder="Min rating" className="w-32" value={minRating}
          onChange={(e) => setMinRating(e.target.value)} aria-label="Minimum rating" />
      </Flex>

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!board && !error && <Text color="gray">Loading postings…</Text>}
      {board?.items?.length === 0 && <Text color="gray">No postings match. Try fewer filters, or post your own.</Text>}

      <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        {board?.items?.map((p) => <LfgPostingCard key={p.id} posting={p} catalog={catalog} />)}
      </div>
      {!!board?.total && board.total > PAGE_SIZE && (
        <Paginator page={page} pageSize={PAGE_SIZE} total={board.total} onChange={setPage} />
      )}
    </Flex>
  );
}
