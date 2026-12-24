import { useState, type ReactNode } from "react";
import { Link } from "react-router";
import type { BoostService } from "../clients/ArenaBoost";
import { formatPrice } from "../api";
import { MATCHMAKING_PERKS } from "../matchmaking";
import { KIND_BENEFITS } from "../benefits";
import { SERVICE_ICONS as icons, variantLabel, type Accent } from "../serviceLook";

// the services as plan cards, one per kind: pick a variant (2v2/3v3) inside the card. The card you
// pick glows in its own colour.

interface Plan {
  key: string;
  title: string;
  tagline: string;
  accent: Accent;
  icon: ReactNode;
  features: string[];
  variants: BoostService[];
}

const pricedByRating = (s: BoostService) => s.highRating != null && s.highRatingPricePerHour != null;

function priceOf(s: BoostService, high: boolean): { amount?: number; unit: string; note: string } {
  if (s.kind === "VodReview") return { amount: s.pricePerHour, unit: "USD / hour", note: "Any rating · All regions" };
  if (pricedByRating(s)) return { amount: high ? s.highRatingPricePerHour : s.pricePerHour, unit: "USD / hour", note: "NA only" };
  return { amount: s.pricePerHour, unit: "USD / hour", note: `Ratings ${s.minRating}–${s.maxRating} · NA accounts only` };
}

export default function ServicePlans({ services, matchmakingPrice }: { services: BoostService[]; matchmakingPrice: number | null }) {
  const byKind = (kind: BoostService["kind"]) => services.filter((s) => s.kind === kind);
  const plans: Plan[] = [
    {
      key: "hourly", title: "Hourly coaching", tagline: "Play alongside a coach", accent: "violet", icon: icons.clock,
      features: KIND_BENEFITS.Hourly,
      variants: byKind("Hourly").sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "")),
    },
    {
      key: "vod", title: "VOD review", tagline: "In-depth game analysis", accent: "cyan", icon: icons.video,
      features: KIND_BENEFITS.VodReview,
      variants: byKind("VodReview").sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "")),
    },
  ].filter((p) => p.variants.length > 0) as Plan[];

  const keys = [...plans.map((p) => p.key), ...(matchmakingPrice ? ["matchmaking"] : [])];
  const [selected, setSelected] = useState(keys[0]);
  const columns = keys.length === 4 ? "md:grid-cols-2 xl:grid-cols-4" : "md:grid-cols-2 lg:grid-cols-3 md:max-lg:[&>*:last-child:nth-child(odd)]:col-span-2";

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
      <header className="flex items-center gap-3.5">
        <span className="plan-icon">{icon}</span>
        <div className="min-w-0">
          <h3 className="text-lg font-semibold leading-tight text-white">{title}</h3>
          <p className="text-sm text-white/60 mt-0.5">{tagline}</p>
        </div>
      </header>
      {children}
    </article>
  );
}

function Features({ items }: { items: string[] }) {
  return (
    <div className="mt-7 border-t border-white/10 pt-6">
      <h4 className="text-sm font-medium text-white">What's included</h4>
      <ul className="mt-4 flex flex-col gap-3 text-sm leading-6 text-white/75">
        {items.map((f) => (
          <li key={f} className="flex gap-3">
            <svg className="plan-check" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
              <path d="m3.5 8.5 3 3 6-7" strokeLinecap="round" strokeLinejoin="round" />
            </svg>
            <span className="min-w-0 text-pretty">{f}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}

// whole prices read better without the cents: "$20", but "$19.50"
const shortPrice = (amount?: number) => formatPrice(amount).replace(/\.00$/, "");

// the price, with the variant switch (if any) beside it and the rating switch (if any) beside the note
function Price({ amount, unit, note, rating, children }: { amount?: number; unit: string; note: string; rating?: ReactNode; children?: ReactNode }) {
  return (
    <div className="mt-7 mb-6">
      <div className="flex flex-wrap items-center justify-between gap-x-2 gap-y-3">
        <div className="flex items-baseline gap-2">
          <span className="text-[2.75rem] font-semibold leading-none tracking-tight tabular-nums text-white">{shortPrice(amount)}</span>
          <span className="text-sm whitespace-nowrap text-white/60">{unit}</span>
        </div>
        {children}
      </div>
      {/* as tall as the rating switch on every card, so the buttons below line up */}
      <div className="mt-3 flex min-h-10 flex-wrap items-center justify-between gap-x-2 gap-y-2">
        <p className="text-sm text-white/60">{note}</p>
        {rating}
      </div>
    </div>
  );
}

function PlanCard({ plan: p, selected, onSelect }: { plan: Plan; selected: boolean; onSelect: () => void }) {
  const [index, setIndex] = useState(0);
  const [high, setHigh] = useState(false);
  const s = p.variants[Math.min(index, p.variants.length - 1)];
  const byRating = pricedByRating(s);
  return (
    <Shell accent={p.accent} icon={p.icon} title={p.title} tagline={p.tagline} selected={selected} onSelect={onSelect}>
      <Price {...priceOf(s, high)} rating={byRating && (
        <div className="plan-toggle" role="group" aria-label="Your current rating">
          <button type="button" aria-pressed={!high} onClick={() => setHigh(false)}>Below {s.highRating}</button>
          <button type="button" aria-pressed={high} onClick={() => setHigh(true)}>{s.highRating}+</button>
        </div>
      )}>
        {p.variants.length > 1 && (
          <div className="plan-toggle" role="group" aria-label={`${p.title} options`}>
            {p.variants.map((v, i) => (
              <button key={v.id} type="button" aria-pressed={i === index} onClick={() => setIndex(i)}>
                {variantLabel(v)}
              </button>
            ))}
          </div>
        )}
      </Price>
      <Link to={`/order?service=${s.id}${byRating ? `&rating=${high ? "high" : "low"}` : ""}`} className="plan-cta">
        {s.kind === "VodReview" ? "Book a VOD review" : `Book ${variantLabel(s)} coaching`}
      </Link>
      <Features items={p.features} />
    </Shell>
  );
}

function MatchmakingPlan({ price, selected, onSelect }: { price: number; selected: boolean; onSelect: () => void }) {
  return (
    <Shell accent="green" icon={icons.people} title="Matchmaking" tagline="Find partners at your level"
      selected={selected} onSelect={onSelect}>
      <Price amount={price} unit="USD / month" note="Renews monthly until you cancel" />
      <Link to="/matchmaking" className="plan-cta">Subscribe to Matchmaking</Link>
      <Features items={[...MATCHMAKING_PERKS, "Cancel at any time"]} />
    </Shell>
  );
}
