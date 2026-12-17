import { useEffect, useState } from "react";
import { Button, Callout, Flex, SegmentedControl, Select, Text, TextField } from "@radix-ui/themes";
import type { LfgBoardDto, LfgBoardSort, LfgBracket, LfgCatalogDto, LfgRole } from "../../clients/ArenaBoost";
import { errorMessage, lfgClient } from "../../api";
import { regionLabel, roleLabel } from "../../lfg";
import LfgPostingRow, { LfgListHeader } from "../../components/LfgPostingRow";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import Paginator from "../../components/Paginator";

const PAGE_SIZE = 25;
const ANY = "any";

// every active, verified posting; anyone can browse it
export default function LfgBoard({ catalog }: { catalog: LfgCatalogDto | null }) {
  const [bracket, setBracket] = useState<LfgBracket | typeof ANY>(ANY);
  const [role, setRole] = useState<LfgRole | typeof ANY>(ANY);
  const [region, setRegion] = useState(ANY);
  const [className, setClassName] = useState(ANY);
  const [minRating, setMinRating] = useState("");
  const [sort, setSort] = useState<LfgBoardSort>("Newest");
  const [page, setPage] = useState(1);
  const [board, setBoard] = useState<LfgBoardDto | null>(null);
  // which request the shown board answers, so a new filter dims the old rows until its answer arrives
  const [loadedFor, setLoadedFor] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const { can } = useAuth();
  const moderator = can(P.adminLfg);

  // an admin taking down a profile picture that doesn't belong on the board; it goes from all the player's postings
  async function removePicture(postingId: number, url: string) {
    if (!confirm("Remove this player's profile picture?")) return;
    try {
      await lfgClient.adminRemovePostingPicture({ id: postingId });
      setBoard((b) => b && { ...b, items: b.items?.map((p) => (p.pictureUrl === url ? { ...p, pictureUrl: undefined } : p)) });
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  const filterKey = `${bracket}|${role}|${region}|${className}|${minRating}|${sort}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setPage(1);
  }
  const requestKey = `${filterKey}|${page}`;
  const filtered = bracket !== ANY || role !== ANY || region !== ANY || className !== ANY || minRating !== "";
  const clear = () => { setBracket(ANY); setRole(ANY); setRegion(ANY); setClassName(ANY); setMinRating(""); };

  useEffect(() => {
    let live = true;
    const min = Number(minRating);
    lfgClient.board(bracket === ANY ? null : bracket, role === ANY ? null : role, region === ANY ? null : region,
      className === ANY ? null : className, minRating && min > 0 ? min : null, null, page, PAGE_SIZE, sort)
      .then((b) => { if (live) { setBoard(b); setError(null); setLoadedFor(requestKey); } })
      .catch((e) => { if (live) setError(errorMessage(e)); });
    return () => { live = false; };
  }, [bracket, role, region, className, minRating, page, sort, requestKey]);
  const loading = loadedFor !== requestKey;

  const queued = (board?.queued2v2 ?? 0) + (board?.queued3v3 ?? 0);

  return (
    <Flex direction="column" gap="4">
      {/* filters */}
      <div className="lfg-toolbar p-3 flex flex-wrap items-center gap-2">
        <SegmentedControl.Root value={bracket} onValueChange={(v) => setBracket(v as LfgBracket | typeof ANY)}>
          <SegmentedControl.Item value={ANY}>All brackets</SegmentedControl.Item>
          <SegmentedControl.Item value="TwoVsTwo">2v2</SegmentedControl.Item>
          <SegmentedControl.Item value="ThreeVsThree">3v3</SegmentedControl.Item>
        </SegmentedControl.Root>
        <Select.Root value={role} onValueChange={(v) => setRole(v as LfgRole | typeof ANY)}>
          <Select.Trigger aria-label="Role" variant="soft" color="gray" />
          <Select.Content>
            <Select.Item value={ANY}>Any role</Select.Item>
            {(["Healer", "Melee", "Ranged", "Tank"] as LfgRole[]).map((r) => <Select.Item key={r} value={r}>{roleLabel[r]}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <Select.Root value={className} onValueChange={setClassName}>
          <Select.Trigger aria-label="Class" variant="soft" color="gray" />
          <Select.Content>
            <Select.Item value={ANY}>Any class</Select.Item>
            {catalog?.classes?.map((c) => <Select.Item key={c.name} value={c.name!}>{c.name}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <Select.Root value={region} onValueChange={setRegion}>
          <Select.Trigger aria-label="Region" variant="soft" color="gray" />
          <Select.Content>
            <Select.Item value={ANY}>Any region</Select.Item>
            {catalog?.regions?.map((r) => <Select.Item key={r} value={r}>{regionLabel(r)}</Select.Item>)}
          </Select.Content>
        </Select.Root>
        <TextField.Root type="number" min={0} step={100} placeholder="Min rating" className="w-32" value={minRating}
          onChange={(e) => setMinRating(e.target.value)} aria-label="Minimum rating" />
        {filtered && <Button variant="ghost" color="gray" size="2" onClick={clear}>Clear</Button>}
      </div>

      {/* what's showing, who's queued, sort */}
      <Flex justify="between" align="center" gap="3" wrap="wrap">
        <Flex align="center" gap="3" wrap="wrap">
          <Text size="2" weight="medium">
            {board ? `${board.total} ${board.total === 1 ? "player" : "players"}` : "Players"}
            {filtered && <Text color="gray" weight="regular"> match your filters</Text>}
          </Text>
          {board && (
            <span className="inline-flex items-center gap-2 text-xs text-white/60">
              <span className={`inline-block size-2 rounded-full ${queued ? "bg-emerald-400 animate-pulse" : "bg-white/25"}`} aria-hidden="true" />
              {queued} in queue now · 2v2 {board.queued2v2} · 3v3 {board.queued3v3}
            </span>
          )}
        </Flex>
        <Flex align="center" gap="2">
          <Text size="1" color="gray">Sort</Text>
          <Select.Root value={sort} onValueChange={(v) => setSort(v as LfgBoardSort)} size="1">
            <Select.Trigger variant="ghost" aria-label="Sort" />
            <Select.Content>
              <Select.Item value="Newest">Newest first</Select.Item>
              <Select.Item value="Rating">Highest rating</Select.Item>
            </Select.Content>
          </Select.Root>
        </Flex>
      </Flex>

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      <div className="@container">
        <LfgListHeader />
        <div className={`lfg-list transition-opacity ${loading && board ? "opacity-60" : ""}`}>
          {!board && !error && <div className="px-4 py-10 text-center text-sm text-white/50">Loading players…</div>}
          {board?.items?.length === 0 && (
            <div className="px-4 py-12 text-center">
              <Text as="p" size="3" weight="medium">No players match</Text>
              <Text as="p" size="2" color="gray" mt="1">
                {filtered ? "Try fewer filters, or post your own character under My LFG." : "Be the first: post your character under My LFG."}
              </Text>
              {filtered && <Button mt="3" variant="soft" onClick={clear}>Clear filters</Button>}
            </div>
          )}
          {board?.items?.map((p) => (
            <LfgPostingRow key={p.id} posting={p} catalog={catalog} actions={moderator && p.pictureUrl && (
              <Button size="1" variant="ghost" color="red" onClick={() => removePicture(p.id!, p.pictureUrl!)}>Remove picture</Button>
            )} />
          ))}
        </div>
      </div>

      {!!board?.total && board.total > PAGE_SIZE && (
        <Paginator page={page} pageSize={PAGE_SIZE} total={board.total} onChange={setPage} />
      )}
    </Flex>
  );
}
