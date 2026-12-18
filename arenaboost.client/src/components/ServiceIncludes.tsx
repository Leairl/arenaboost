import { useState } from "react";
import EliteSetPreview from "./EliteSetPreview";
import { ELITE_SETS, SEASON, unlocksEliteSet, type DetailSection, type EliteSet, type Reward, type RewardLink } from "../benefits";

// what a service includes, featured on the order page: a numbered list with the in-game rewards as Wowhead links
// (icon, name in its quality colour) and the rating that unlocks each. Follows the climb picked on the slider.
export default function ServiceIncludes({ name, intro, lead, rewards, benefits, details }: {
  name: string;
  intro: string | null;
  // first rows, in plain words, such as the climb and its time guarantee
  lead: string[];
  rewards: Reward[];
  benefits: string[];
  details: DetailSection[];
}) {
  // the class whose set is shown in 3D
  const [preview, setPreview] = useState<EliteSet | null>(null);
  return (
    <section className="panel p-6 md:p-7" aria-label={`What ${name} includes`}>
      <h2 className="display text-3xl text-white">{name} includes</h2>
      {intro && <p className="text-[15px] leading-6 text-white/80 mt-2">{intro}</p>}
      {rewards.length > 0 && !intro && <p className="text-sm text-white/60 mt-1">{SEASON} rewards. Open an item to see it on Wowhead.</p>}
      <ol className="flex flex-col gap-3.5 mt-5">
        {[...lead, ...rewards, ...benefits].map((row, i) => (
          <li key={i} className="flex gap-3 text-[15px] leading-6 text-white/90">
            <span className="grid h-6 w-6 shrink-0 place-items-center rounded-full bg-white/10 text-xs font-semibold tabular-nums">{i + 1}</span>
            <span className="min-w-0">{typeof row === "string" ? row : <RewardText reward={row} />}</span>
          </li>
        ))}
      </ol>
      {unlocksEliteSet(rewards) && (
        <div className="mt-6 border-t border-white/10 pt-5">
          <div className="text-sm font-semibold text-white">See the Elite set for your class</div>
          <div className="flex flex-wrap gap-2 mt-3">
            {ELITE_SETS.map((s) => (
              <button key={s.name} type="button" title={`${s.name} Elite set`} aria-label={`Show the ${s.name} Elite set`}
                className="elite-set" onClick={() => setPreview(s)}>
                <Icon src={s.icon} size={36} />
              </button>
            ))}
          </div>
          <p className="text-xs text-white/50 mt-2">The full set takes 1800 rating; lower ratings unlock it piece by piece.</p>
          <EliteSetPreview set={preview} onClose={() => setPreview(null)} />
        </div>
      )}
      {details.map((d) => (
        <div key={d.title} className="mt-6 border-t border-white/10 pt-5">
          <h3 className="text-base font-semibold text-white">{d.title}</h3>
          <ul className="mt-3 flex list-disc flex-col gap-2 pl-5 text-[15px] leading-6 text-white/80">
            {d.items.map((i) => <li key={i}>{i}</li>)}
          </ul>
        </div>
      ))}
    </section>
  );
}

function RewardText({ reward }: { reward: Reward }) {
  return (
    <>
      {reward.parts.map((p, i) => (typeof p === "string" ? p : <ItemLink key={i} link={p} />))}
      {reward.rating && <> at <strong className="text-white">{reward.rating}</strong> rating</>}
    </>
  );
}

function ItemLink({ link }: { link: RewardLink }) {
  return (
    <a href={link.href} target="_blank" rel="noopener noreferrer" className="reward-link" data-quality={link.quality}>
      <Icon src={link.icon} size={20} />{link.text}
    </a>
  );
}

function Icon({ src, size }: { src: string; size: number }) {
  return <img src={src} alt="" width={size} height={size} loading="lazy" referrerPolicy="no-referrer" />;
}
