import type { ReactNode } from "react";
import { Badge, Flex, Link, Text } from "@radix-ui/themes";
import type { LfgCatalogDto, LfgPostingDto } from "../clients/ArenaBoost";
import { bracketLabel, classColor, compLabel, regionLabel, roleColor, roleLabel, timeAgo } from "../lfg";

// one posting on the LFG board: the verified character, its PvP record and what the player is looking for
export default function LfgPostingCard({ posting, catalog, actions }: {
  posting: LfgPostingDto;
  catalog: LfgCatalogDto | null;
  actions?: ReactNode;
}) {
  const c = posting.character!;
  const two = posting.bracket === "TwoVsTwo";
  const current = two ? c.rating2v2 : c.rating3v3;
  const best = two ? c.best2v2 : c.best3v3;
  const shuffle = c.shuffleRatings?.[posting.spec ?? ""];

  return (
    <article className="panel p-4 flex flex-col gap-3">
      <Flex justify="between" align="start" gap="3" wrap="wrap">
        <div className="min-w-0">
          <Flex align="center" gap="2" wrap="wrap">
            <Text size="4" weight="bold" style={{ color: classColor(catalog, c.className) }}>{c.name}</Text>
            <Text size="2" color="gray">{c.realmName} · {regionLabel(c.region)}</Text>
          </Flex>
          <Text as="div" size="2">
            {posting.spec} {c.className}
            {posting.role && <Badge ml="2" size="1" variant="soft" color={roleColor[posting.role]}>{roleLabel[posting.role]}</Badge>}
          </Text>
        </div>
        <Flex direction="column" align="end" gap="1">
          <Badge size="2" color="violet" variant="solid">{posting.bracket && bracketLabel[posting.bracket]}</Badge>
          <Text size="1" color="green" title={`Checked with Blizzard ${timeAgo(c.pvpCheckedAt)}`}>✓ Verified via Battle.net</Text>
        </Flex>
      </Flex>

      {/* the numbers come from Blizzard's API, not from the player */}
      <div className="grid grid-cols-3 gap-2 text-center">
        <Stat label={`${posting.bracket && bracketLabel[posting.bracket]} this season`} value={current || "—"} />
        <Stat label="Highest reached" value={best ? `${best}+` : "—"} />
        <Stat label={`Shuffle (${posting.spec})`} value={shuffle || "—"} />
      </div>

      {(!!c.gladiatorCount || !!c.rankOneTitles?.length) && (
        <Flex gap="2" wrap="wrap">
          {!!c.gladiatorCount && <Badge color="amber">Gladiator ×{c.gladiatorCount}</Badge>}
          {c.rankOneTitles?.map((t) => <Badge key={t} color="orange" variant="solid">R1 · {t}</Badge>)}
        </Flex>
      )}

      <div>
        <Text as="div" size="1" color="gray" className="uppercase tracking-wider mb-1">Looking for</Text>
        <Flex gap="2" wrap="wrap">
          {posting.comps?.map((k) => <Badge key={k} variant="outline" color="gray">{compLabel(catalog, k)}</Badge>)}
        </Flex>
      </div>

      {posting.note && <Text as="p" size="2" color="gray" className="whitespace-pre-wrap">{posting.note}</Text>}

      <Flex justify="between" align="center" gap="3" wrap="wrap" className="border-t border-white/10 pt-3">
        <Text size="1" color="gray">
          Matches at {posting.matchRating || "unrated"} · posted {timeAgo(posting.createdAt)} ·{" "}
          <Link href={c.armoryUrl} target="_blank" rel="noopener noreferrer" size="1">Armory ↗</Link>
        </Text>
        {actions}
      </Flex>
    </article>
  );
}

function Stat({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div className="rounded-md bg-white/5 px-2 py-2">
      <Text as="div" size="4" weight="bold" className="tabular-nums">{value}</Text>
      <Text as="div" size="1" color="gray">{label}</Text>
    </div>
  );
}
