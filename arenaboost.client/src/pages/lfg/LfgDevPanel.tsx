import { useEffect, useState, type ReactNode } from "react";
import { Badge, Button, Callout, Flex, Text, Tooltip } from "@radix-ui/themes";
import type { LfgCatalogDto, LfgDevPlayerDto, LfgDevStatusDto } from "../../clients/ArenaBoost";
import { errorMessage, lfgDevClient } from "../../api";
import { classColor } from "../../lfg";
import { Section } from "../../components/TicketParts";


// what to list on a posting to be grouped with test players, by bracket and what you play
const GUIDE: { bracket: string; you: string; comps: string[] }[] = [
  { bracket: "2v2", you: "Healer", comps: ["Fury Warrior"] },
  { bracket: "2v2", you: "DPS", comps: ["Restoration Druid"] },
  { bracket: "3v3", you: "Healer", comps: ["Havoc Demon Hunter + Marksmanship Hunter"] },
  { bracket: "3v3", you: "DPS", comps: ["Holy Paladin + Windwalker Monk", "Restoration Druid + Fury Warrior"] },
];

type State = "searching" | "waiting" | "grouped" | "idle";
const STATE: Record<State, { label: string; dot: string }> = {
  searching: { label: "Searching", dot: "bg-emerald-400" },
  waiting: { label: "Group waiting for answers", dot: "bg-amber-400" },
  grouped: { label: "In a group", dot: "bg-sky-400" },
  idle: { label: "Not queued", dot: "bg-white/20" },
};
const stateOf = (p: LfgDevPlayerDto): State =>
  p.state === "Searching" ? "searching" : p.state?.startsWith("In a group waiting") ? "waiting" : p.state === "In a group" ? "grouped" : "idle";

// development only (Blizzard__Fake=true): the made-up characters every account gets, and test players to queue
// against. Hidden everywhere else.
export default function LfgDevPanel({ catalog, onReload }: { catalog: LfgCatalogDto | null; onReload: () => void }) {
  const [status, setStatus] = useState<LfgDevStatusDto | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let live = true;
    const load = () => lfgDevClient.status().then((s) => { if (live) setStatus(s); }).catch(() => {});
    load();
    // test players accept groups on their own, so keep their state current
    const timer = setInterval(() => { if (!document.hidden) load(); }, 5000);
    return () => { live = false; clearInterval(timer); };
  }, []);

  if (!status?.enabled) return null;

  async function run(action: () => Promise<LfgDevStatusDto>) {
    setError(null);
    setBusy(true);
    try {
      setStatus(await action());
      onReload();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  const players = status.players ?? [];
  const count = (s: State) => players.filter((p) => stateOf(p) === s).length;

  return (
    <Section title="Test mode" action={<Badge color="orange" variant="soft">Development only</Badge>}>
      <Text as="p" size="2" color="gray" mb="4">
        Battle.net is simulated. Your account has the characters below, from unrated to three-time Gladiator.
        Post one, queue it, and see which rating band it's grouped with.
      </Text>

      <div className="grid gap-4 mb-4 xl:grid-cols-[minmax(0,1.15fr)_minmax(0,1fr)] items-start">
        {/* your made-up characters */}
        <Panel title="Your test characters">
          <table className="dev-table">
            <thead>
              <tr>
                <th>Character</th>
                <th>Experience</th>
                <th className="num">2v2</th>
                <th className="num">3v3</th>
                <th className="num">Shuffle</th>
                <th className="num">Best</th>
              </tr>
            </thead>
            <tbody>
              {(status.personas ?? []).map((p) => (
                <tr key={p.name}>
                  <td>
                    <span className="font-semibold" style={{ color: classColor(catalog, p.className) }}>{p.name}</span>
                    <span className="block text-xs text-white/45">{p.spec} {p.className}</span>
                  </td>
                  <td className="text-white/70">{p.experience}</td>
                  <td className="num">{rating(p.rating2v2)}</td>
                  <td className="num">{rating(p.rating3v3)}</td>
                  <td className="num">{rating(p.shuffle)}</td>
                  <td className="num whitespace-nowrap">{rating(Math.max(p.best2v2 ?? 0, p.best3v3 ?? 0))}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Panel>

        <Flex direction="column" gap="4">
          {/* who to list */}
          <Panel title="Get matched with test players">
            <table className="dev-table">
              <thead>
                <tr><th>Bracket</th><th>You play</th><th>List this composition</th></tr>
              </thead>
              <tbody>
                {GUIDE.map((g) => (
                  <tr key={`${g.bracket}-${g.you}`}>
                    <td><span className="lfg-bracket">{g.bracket}</span></td>
                    <td className="text-white/70">{g.you}</td>
                    <td>{g.comps.map((c, i) => (
                      <span key={c} className="block">{i > 0 && <span className="text-white/40">or </span>}{c}</span>
                    ))}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            <Text as="p" size="1" color="gray" mt="2">"Any healer" and "Any DPS" slots match them too.</Text>
          </Panel>

        </Flex>
      </div>

      {/* the test players */}
      <Panel
        title="Test players"
        action={
          <Flex gap="2">
            <Button size="1" disabled={busy} onClick={() => run(() => lfgDevClient.seedPlayers())}>
              {players.length ? "Reset" : "Add test players"}
            </Button>
            {players.length > 0 && (
              <Button size="1" variant="soft" color="gray" disabled={busy} onClick={() => run(() => lfgDevClient.clearPlayers())}>
                Remove
              </Button>
            )}
          </Flex>
        }
      >
        {error && <Callout.Root color="red" size="1" mb="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {players.length === 0 ? (
          <Text as="p" size="2" color="gray">
            No test players yet. Add them to queue {status.bands?.length ?? 0} rating bands of partners who accept every group within seconds.
          </Text>
        ) : (
          <>
            <Flex gap="4" mb="3" wrap="wrap">
              <Stat label="Players" value={players.length} />
              <Stat label="Searching" value={count("searching")} dot={STATE.searching.dot} />
              <Stat label="Waiting" value={count("waiting")} dot={STATE.waiting.dot} />
              <Stat label="In a group" value={count("grouped")} dot={STATE.grouped.dot} />
            </Flex>
            <BandGrid players={players} bands={status.bands ?? []} catalog={catalog} />
            <Text as="p" size="1" color="gray" mt="3">
              Reset closes every group a test player is in and queues them again; if you were in one, you're matched again.
            </Text>
          </>
        )}
      </Panel>
    </Section>
  );
}

const rating = (n?: number) => (n ? n : <span className="text-white/25">–</span>);

function Panel({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <div className="rounded-lg border border-white/10 bg-white/[0.02]">
      <Flex justify="between" align="center" gap="3" className="px-3 py-2 border-b border-white/10">
        <Text size="2" weight="medium">{title}</Text>
        {action}
      </Flex>
      <div className="p-3">{children}</div>
    </div>
  );
}

function Stat({ label, value, dot }: { label: string; value: number; dot?: string }) {
  return (
    <div>
      <div className="text-lg font-semibold tabular-nums leading-tight">{value}</div>
      <div className="flex items-center gap-1.5 text-xs text-white/50">
        {dot && <span className={`w-2 h-2 rounded-full ${dot}`} />}{label}
      </div>
    </div>
  );
}

// one row per kind of test player, one column per rating band; each dot is one test player's state
function BandGrid({ players, bands, catalog }: { players: LfgDevPlayerDto[]; bands: number[]; catalog: LfgCatalogDto | null }) {
  const rows = new Map<string, LfgDevPlayerDto[]>();
  for (const p of [...players].sort((a, b) => (a.bracket ?? "").localeCompare(b.bracket ?? "") || (a.role ?? "").localeCompare(b.role ?? ""))) {
    const key = `${p.bracket}|${p.spec}|${p.className}`;
    rows.set(key, [...(rows.get(key) ?? []), p]);
  }
  return (
    <div className="overflow-x-auto">
    <table className="dev-table">
      <thead>
        <tr>
          <th>Player</th>
          {bands.map((b) => <th key={b} className="text-center">{b}</th>)}
        </tr>
      </thead>
      <tbody>
        {[...rows.values()].map((row) => {
          const first = row[0];
          return (
            <tr key={`${first.bracket}-${first.spec}-${first.className}`}>
              <td>
                <Flex align="center" gap="2">
                  <span className="lfg-bracket !text-[11px] !px-1.5">{first.bracket === "TwoVsTwo" ? "2v2" : "3v3"}</span>
                  <span className="truncate" style={{ color: classColor(catalog, first.className) }}>{first.spec} {first.className}</span>
                </Flex>
              </td>
              {bands.map((band) => {
                const p = row.find((x) => (x.rating ?? 0) >= band && (x.rating ?? 0) < band + 50);
                const s = p ? STATE[stateOf(p)] : null;
                return (
                  <td key={band} className="text-center">
                    {p && s ? (
                      <Tooltip content={`${p.character} · ${p.rating} · ${s.label}`}>
                        <span className={`inline-block w-2.5 h-2.5 rounded-full ${s.dot}`} aria-label={`${p.character}: ${s.label}`} />
                      </Tooltip>
                    ) : <span className="text-white/20">·</span>}
                  </td>
                );
              })}
            </tr>
          );
        })}
      </tbody>
    </table>
    </div>
  );
}
