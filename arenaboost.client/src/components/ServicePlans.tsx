import { useState, type ReactNode } from "react";
import { Link } from "react-router";
import type { BoostService } from "../clients/ArenaBoost";
import { formatPrice } from "../api";
import { MATCHMAKING_PERKS } from "../matchmaking";
import { RATING_MILESTONES, guaranteedHours, ratingPrice, snapClimb } from "../pricing";
import { KIND_BENEFITS } from "../benefits";
import { timeGuarantee } from "../tickets";
import RatingSlider from "./RatingSlider";

// the services as plan cards, one per kind: pick a variant (2v2/3v3, Gladiator/Rank 1) inside the card. The card you
// pick glows in its own colour.

type Accent = "blue" | "violet" | "gold" | "amber" | "cyan" | "green";

interface Plan {
  key: string;
  title: string;
  tagline: string;
  accent: Accent;
  icon: ReactNode;
  features: string[];
  variants: BoostService[];
}

const icons = {
  target: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
      <circle cx="12" cy="12" r="8.5" /><circle cx="12" cy="12" r="5" /><circle cx="12" cy="12" r="1.5" />
    </svg>
  ),
  clock: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
      <circle cx="12" cy="12" r="8.5" /><path d="M12 7.5V12l3 2" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  ),
  crown: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
      <path d="M4 17.5 3 7.5l5 4 4-6 4 6 5-4-1 10z" strokeLinejoin="round" /><path d="M5 20.5h14" strokeLinecap="round" />
    </svg>
  ),
  sword: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
      <path d="M19.5 4.5 9 15M19.5 4.5h-4L7 13l4 4 8.5-8.5zM5 13l6 6M8 16l-3.5 3.5" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  ),
  video: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
      <rect x="3" y="5" width="18" height="14" rx="2.5" /><path d="m10 9 5 3-5 3z" strokeLinejoin="round" />
    </svg>
  ),
  people: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
      <circle cx="9" cy="8.5" r="3.2" /><path d="M3.5 19c.6-3.2 2.8-5 5.5-5s4.9 1.8 5.5 5" strokeLinecap="round" />
      <circle cx="16.5" cy="9.5" r="2.6" /><path d="M15.5 14.2c2.6-.3 4.5 1.3 5 4.3" strokeLinecap="round" />
    </svg>
  ),
};

// "2v2" from "2v2 Hourly"; "Gladiator" or "Rank 1" for pilots
const bracketOf = (name = "") => /\d\s*v\s*\d/i.exec(name)?.[0].replace(/\s/g, "") ?? name;
const titleOf = (name = "") => (/rank\s*1|\br1\b/i.test(name) ? "Rank 1" : /glad/i.test(name) ? "Gladiator" : name);

function variantLabel(s: BoostService) {
  return s.kind === "Pilot" || s.kind === "Title" ? titleOf(s.name) : bracketOf(s.name);
}

function priceOf(s: BoostService): { amount?: number; unit: string; note: string } {
  if (s.kind === "Pilot") return { amount: s.fixedPrice, unit: "per title", note: "One fixed price; account sharing" };
  if (s.kind === "Title") return { amount: s.fixedPrice, unit: "per title", note: "One fixed price; you play your own account" };
  if (s.kind === "VodReview") return { amount: s.pricePerHour, unit: "per hour", note: "One-on-one on a call, for any rating" };
  return { amount: s.pricePerHour, unit: "per hour", note: `Recommended for ${s.minRating}–${s.maxRating}` };
}

// the climb the guaranteed card shows first: from the bottom to the first milestone the service reaches
function defaultClimb(s: BoostService): [number, number] {
  const min = s.minRating ?? 0;
  const max = s.maxRating ?? min;
  return [min, RATING_MILESTONES.find((m) => m.rating > min && m.rating <= max)?.rating ?? max];
}

export default function ServicePlans({ services, matchmakingPrice }: { services: BoostService[]; matchmakingPrice: number | null }) {
  const byKind = (kind: BoostService["kind"]) => services.filter((s) => s.kind === kind);
  const plans: Plan[] = [
    {
      key: "guaranteed", title: "Guaranteed", tagline: "Best for a set rating goal", accent: "blue", icon: icons.target,
      features: [...KIND_BENEFITS.GuaranteedRating, "Prices vary based on rating gained"],
      variants: byKind("GuaranteedRating").sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "")),
    },
    {
      key: "hourly", title: "Hourly", tagline: "Best for learning as you climb", accent: "violet", icon: icons.clock,
      features: KIND_BENEFITS.Hourly,
      variants: byKind("Hourly").sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "")),
    },
    {
      key: "title", title: "Road to Glad", tagline: "Best for earning Gladiator yourself", accent: "gold", icon: icons.sword,
      features: KIND_BENEFITS.Title,
      variants: byKind("Title").sort((a, b) => (a.fixedPrice ?? 0) - (b.fixedPrice ?? 0)),
    },
    {
      key: "pilot", title: "Title pilot", tagline: "Best for a Gladiator or Rank 1 title", accent: "amber", icon: icons.crown,
      features: KIND_BENEFITS.Pilot,
      variants: byKind("Pilot").sort((a, b) => (a.fixedPrice ?? 0) - (b.fixedPrice ?? 0)),
    },
    {
      key: "vod", title: "VOD review", tagline: "Best for learning from your games", accent: "cyan", icon: icons.video,
      features: KIND_BENEFITS.VodReview,
      variants: byKind("VodReview").sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "")),
    },
  ].filter((p) => p.variants.length > 0) as Plan[];

  const keys = [...plans.map((p) => p.key), ...(matchmakingPrice ? ["matchmaking"] : [])];
  const [selected, setSelected] = useState(keys[0]);
  const columns = keys.length === 4 ? "md:grid-cols-2 xl:grid-cols-4" : "md:grid-cols-2 lg:grid-cols-3";

  return (
    <div className={`grid grid-cols-1 ${columns} gap-6 items-stretch`}>
      {plans.map((p) => (
        <PlanCard key={p.key} plan={p} selected={selected === p.key} onSelect={() => setSelected(p.key)} />
      ))}
      {!!matchmakingPrice && (
        <MatchmakingPlan price={matchmakingPrice} selected={selected === "matchmaking"} onSelect={() => setSelected("matchmaking")} />
      )}
    </div>
  );
}

function Shell({ accent, icon, title, tagline, selected, onSelect, children }: {
  accent: Accent;
  icon: ReactNode;
  title: string;
  tagline: string;
  selected: boolean;
  onSelect: () => void;
  children: ReactNode;
}) {
  return (
    // selecting is a visual highlight only; every control inside works on its own, so keyboard users lose nothing
    <article className="plan-card" data-accent={accent} data-selected={selected || undefined}
      onClick={onSelect} onFocusCapture={onSelect}>
      <header className="flex items-center gap-4 px-7 pt-7 pb-6 border-b border-white/10">
        <span className="plan-icon">{icon}</span>
        <div className="min-w-0">
          <h3 className="display text-3xl xl:text-[1.7rem] leading-none whitespace-nowrap text-white">{title}</h3>
          <p className="text-sm text-white/60 mt-1">{tagline}</p>
        </div>
      </header>
      <div className="flex flex-col gap-5 px-7 pt-6 pb-7 flex-1">{children}</div>
    </article>
  );
}

function Features({ items }: { items: string[] }) {
  return (
    <ul className="flex flex-col gap-3 text-sm leading-relaxed text-white/80">
      {items.map((f) => (
        <li key={f} className="flex gap-2.5"><span className="plan-check" aria-hidden="true">✓</span>{f}</li>
      ))}
    </ul>
  );
}

function Price({ amount, unit, note }: { amount?: number; unit: string; note: string }) {
  return (
    <div>
      <div className="flex items-baseline gap-2 flex-wrap">
        <span className="display text-5xl leading-none text-white">{formatPrice(amount)}</span>
        <span className="text-sm text-white/60">{unit}</span>
      </div>
      <div className="text-xs text-white/50 mt-1.5">{note}</div>
    </div>
  );
}

function PlanCard({ plan: p, selected, onSelect }: { plan: Plan; selected: boolean; onSelect: () => void }) {
  const [index, setIndex] = useState(0);
  const s = p.variants[Math.min(index, p.variants.length - 1)];
  const label = variantLabel(s);
  const guaranteed = s.kind === "GuaranteedRating";
  // guaranteed rating: the climb picked on the slider, kept when switching 2v2/3v3 and fitted to its range
  const [climb, setClimb] = useState(() => defaultClimb(s));
  const [from, to] = snapClimb(s.ratingBrackets, climb[0], climb[1]);
  const promise = guaranteed ? timeGuarantee(guaranteedHours(s.ratingBrackets, from, to)) : null;
  const order = guaranteed ? `/order?service=${s.id}&from=${from}&to=${to}` : `/order?service=${s.id}`;
  return (
    <Shell accent={p.accent} icon={p.icon} title={p.title} tagline={p.tagline} selected={selected} onSelect={onSelect}>
      <p className="text-sm text-white/70">{s.description}</p>
      <Features items={p.features} />
      <div className="mt-auto pt-6 border-t border-white/10 flex flex-col gap-5">
        {p.variants.length > 1 ? (
          <div className="plan-toggle" role="radiogroup" aria-label={`${p.title} options`}>
            {p.variants.map((v, i) => (
              <button key={v.id} type="button" role="radio" aria-checked={i === index} onClick={() => setIndex(i)}>
                {variantLabel(v)}
              </button>
            ))}
          </div>
        ) : <div className="plan-toggle"><span>{label}</span></div>}
        {guaranteed ? (
          <>
            <RatingSlider service={s} from={from} to={to} onChange={(f, t) => setClimb([f, t])} />
            <Price amount={ratingPrice(s.ratingBrackets, from, to)} unit={`for ${from} → ${to}`}
              note="Drag both ends to your current and target rating" />
            {promise && <p className="text-sm font-medium" style={{ color: "var(--plan-text)" }}>{promise}</p>}
          </>
        ) : <Price {...priceOf(s)} />}
        <Link to={order} className="plan-cta">Order {label}</Link>
      </div>
    </Shell>
  );
}

function MatchmakingPlan({ price, selected, onSelect }: { price: number; selected: boolean; onSelect: () => void }) {
  return (
    <Shell accent="green" icon={icons.people} title="Matchmaking" tagline="Best for finding arena partners"
      selected={selected} onSelect={onSelect}>
      <p className="text-sm text-white/70">
        Arena partners from our player directory. Tell us when you want to play and we set up the session.
      </p>
      <Features items={[...MATCHMAKING_PERKS, "Cancel any time"]} />
      <div className="mt-auto pt-6 border-t border-white/10 flex flex-col gap-5">
        <div className="plan-toggle"><span>Monthly</span></div>
        <Price amount={price} unit="per month" note="Subscription, cancel any time" />
        <Link to="/matchmaking" className="plan-cta">Subscribe</Link>
      </div>
    </Shell>
  );
}
