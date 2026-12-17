import type { ReactNode } from "react";
import { Badge, Flex, Tooltip } from "@radix-ui/themes";
import type { LfgCatalogDto, LfgPostingDto } from "../clients/ArenaBoost";
import { bracketLabel, classColor, compLabel, regionLabel, roleColor, roleLabel, timeAgo } from "../lfg";

// the column layout shared by the rows and the header above them; used only when the list is wide enough
// (the list is a container: narrow places such as My LFG get the stacked layout)
export const ROW_COLUMNS = "@3xl:grid-cols-[minmax(0,2.3fr)_4.5rem_7rem_minmax(0,1.6fr)_7rem]";

export function LfgListHeader() {
  return (
    <div className={`hidden @3xl:grid ${ROW_COLUMNS} gap-4 px-4 pb-2 text-[11px] font-semibold uppercase tracking-wider text-white/45`}>
      <span>Player</span>
      <span>Bracket</span>
      <span className="text-right">Rating</span>
      <span>Queues with</span>
      <span className="text-right">Posted</span>
    </div>
  );
}

// one posting on the LFG board: the verified character, the rating it's matched on, who it queues with
export default function LfgPostingRow({ posting, catalog, actions }: {
  posting: LfgPostingDto;
  catalog: LfgCatalogDto | null;
  actions?: ReactNode;
}) {
  const c = posting.character!;
  const two = posting.bracket === "TwoVsTwo";
  const color = classColor(catalog, c.className);
  const best = two ? c.best2v2 : c.best3v3;
  const source = ratingSource(posting);
  const titles = c.rankOneTitles ?? [];

  return (
    <article
      className={`lfg-row grid gap-x-4 gap-y-2 items-center px-4 py-3 ${ROW_COLUMNS}`}
      style={{ "--class-color": color } as React.CSSProperties}
    >
      {/* player */}
      <div className="min-w-0 flex items-center gap-3">
        {posting.pictureUrl && <img className="lfg-avatar" src={posting.pictureUrl} alt="" loading="lazy" decoding="async" />}
        <div className="min-w-0">
          <Flex align="center" gap="2" wrap="wrap">
            <a href={c.armoryUrl} target="_blank" rel="noopener noreferrer"
              className="font-semibold truncate hover:underline" style={{ color }} title="Open the armory page">
              {c.name}
            </a>
            <Tooltip content={`Checked with Blizzard through Battle.net ${timeAgo(c.pvpCheckedAt)}`}>
              <span className="lfg-verified" aria-label="Verified with Battle.net">✓</span>
            </Tooltip>
            {!!c.gladiatorCount && <Badge size="1" color="amber" variant="soft">Gladiator{c.gladiatorCount > 1 ? ` ×${c.gladiatorCount}` : ""}</Badge>}
            {titles.length > 0 && (
              <Tooltip content={titles.join(", ")}>
                <Badge size="1" color="orange" variant="solid">R1{titles.length > 1 ? ` ×${titles.length}` : ""}</Badge>
              </Tooltip>
            )}
          </Flex>
          <Flex align="center" gap="2" mt="1" className="text-[13px] text-white/60 min-w-0">
            <span className="truncate">{posting.spec} {c.className}</span>
            {posting.role && <Badge size="1" variant="soft" color={roleColor[posting.role]}>{roleLabel[posting.role]}</Badge>}
            <span className="hidden sm:inline truncate text-white/40">{c.realmName}</span>
          </Flex>
          {posting.note && <p className="mt-1 text-[13px] text-white/45 italic line-clamp-1" title={posting.note}>“{posting.note}”</p>}
        </div>
      </div>

      {/* bracket and region */}
      <div className="flex @3xl:flex-col items-center @3xl:items-start gap-2 @3xl:gap-0.5">
        <span className="lfg-bracket">{posting.bracket && bracketLabel[posting.bracket]}</span>
        <span className="text-xs text-white/45">{regionLabel(c.region)}</span>
        {/* on narrow layouts the rating sits on this line too */}
        <span className="@3xl:hidden ml-auto text-right">
          <span className="text-lg font-bold tabular-nums">{posting.matchRating || "Unrated"}</span>
          <span className="ml-1 text-xs text-white/45">{source}</span>
        </span>
      </div>

      {/* rating */}
      <div className="hidden @3xl:block text-right">
        <div className="text-xl font-bold tabular-nums leading-tight">{posting.matchRating || <span className="text-white/40 text-base font-medium">Unrated</span>}</div>
        <div className="text-xs text-white/45 whitespace-nowrap">{source}</div>
        {!!best && <div className="text-xs text-white/35 whitespace-nowrap">best {best}</div>}
      </div>

      {/* queues with */}
      <Partners posting={posting} catalog={catalog} />

      {/* posted, actions */}
      <div className="flex flex-wrap items-center justify-end gap-x-3 gap-y-1">
        <span className="text-xs text-white/40 whitespace-nowrap">{timeAgo(posting.createdAt)}</span>
        {actions}
      </div>
    </article>
  );
}

// where the match rating comes from, as the queue picks it
function ratingSource(p: LfgPostingDto): string {
  const c = p.character!;
  const current = p.bracket === "TwoVsTwo" ? c.rating2v2 : c.rating3v3;
  if (!p.matchRating) return "no rating yet";
  if (current) return "this season";
  if (c.shuffleRatings?.[p.spec ?? ""]) return "Solo Shuffle";
  return "best ever";
}

// the compositions: the first two, then how many more; all of them on hover
function Partners({ posting }: { posting: LfgPostingDto; catalog: LfgCatalogDto | null }) {
  const comps = (posting.comps ?? []).map(compLabel);
  const shown = comps.slice(0, 2);
  return (
    <Tooltip content={<span className="whitespace-pre-line">{comps.join("\n")}</span>}>
      <div className="min-w-0 text-[13px] text-white/70 truncate">
        <span className="@3xl:hidden text-white/40">Queues with </span>
        {shown.map((c, i) => <span key={c}>{i > 0 && <span className="text-white/30"> · </span>}{c}</span>)}
        {comps.length > shown.length && <span className="text-white/40"> · +{comps.length - shown.length} more</span>}
      </div>
    </Tooltip>
  );
}
