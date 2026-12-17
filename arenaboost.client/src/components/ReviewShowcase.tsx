import { useCallback, useEffect, useRef, useState } from "react";
import { Text } from "@radix-ui/themes";
import type { ReviewDto, ReviewSummaryDto } from "../clients/ArenaBoost";
import { timeAgo } from "../timeAgo";
import Stars from "./Stars";

// a word for the average, like review sites show beside the stars
function ratingWord(average: number) {
  if (average >= 4.5) return "Excellent";
  if (average >= 4) return "Great";
  if (average >= 3) return "Good";
  return "Rated";
}

// the home page's reviews: the overall score with a breakdown on the left, the latest reviews in a carousel on the right.
// Every review is from a customer: through a completed ticket, or a one-time invite link we sent someone we served off
// the site. None are filtered out except ones an admin hid.
export default function ReviewShowcase({ summary }: { summary: ReviewSummaryDto }) {
  const average = summary.average ?? 0;
  const count = summary.count ?? 0;
  const starCounts = summary.starCounts ?? [0, 0, 0, 0, 0];

  return (
    <div className="grid gap-6 lg:grid-cols-[17rem_minmax(0,1fr)] items-stretch">
      <aside className="panel p-6 flex flex-col gap-4" aria-label="Overall rating">
        <div>
          <Text as="div" size="6" weight="bold">{ratingWord(average)}</Text>
          <div className="flex items-end gap-3 mt-1">
            <span className="display text-6xl leading-none text-white">{average.toFixed(1)}</span>
            <span className="pb-1"><Stars value={average} size="text-2xl" /></span>
          </div>
          <Text as="div" size="2" color="gray" mt="2">Based on {count} review{count === 1 ? "" : "s"}</Text>
        </div>
        <ul className="flex flex-col gap-1.5" aria-label="Reviews by rating">
          {[5, 4, 3, 2, 1].map((n) => {
            const c = starCounts[n - 1] ?? 0;
            const pct = count ? Math.round((c / count) * 100) : 0;
            return (
              <li key={n} className="flex items-center gap-2 text-xs text-white/70">
                <span className="w-8 shrink-0">{n} ★</span>
                <span className="h-1.5 flex-1 rounded-full bg-white/10 overflow-hidden">
                  <span className="block h-full rounded-full" style={{ width: `${pct}%`, background: "var(--amber-9)" }} />
                </span>
                <span className="w-7 shrink-0 text-right tabular-nums">{c}</span>
              </li>
            );
          })}
        </ul>
        <div className="mt-auto border-t border-white/10 pt-4 flex gap-2 text-xs text-white/60">
          <span className="text-emerald-400" aria-hidden="true">✓</span>
          <span>Verified customers only. Each review comes from a completed ticket or a personal invite we sent after working together.</span>
        </div>
      </aside>

      <ReviewCarousel reviews={summary.reviews ?? []} />
    </div>
  );
}

function ReviewCarousel({ reviews }: { reviews: ReviewDto[] }) {
  const track = useRef<HTMLDivElement>(null);
  const [atStart, setAtStart] = useState(true);
  const [atEnd, setAtEnd] = useState(true);

  const update = useCallback(() => {
    const el = track.current;
    if (!el) return;
    setAtStart(el.scrollLeft <= 4);
    setAtEnd(el.scrollLeft + el.clientWidth >= el.scrollWidth - 4);
  }, []);
  useEffect(() => {
    update();
    window.addEventListener("resize", update);
    return () => window.removeEventListener("resize", update);
  }, [update, reviews.length]);

  // one card at a time
  function step(direction: 1 | -1) {
    const el = track.current;
    const card = el?.querySelector<HTMLElement>("[data-card]");
    if (!el || !card) return;
    const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    el.scrollBy({ left: direction * (card.offsetWidth + 20), behavior: reduce ? "auto" : "smooth" });
  }

  return (
    <div className="relative min-w-0">
      <div ref={track} onScroll={update} tabIndex={0} aria-label="Latest reviews" role="region"
        className="review-track flex gap-5 overflow-x-auto snap-x snap-mandatory scroll-smooth pb-2 h-full">
        {reviews.map((r, i) => <ReviewCard key={i} review={r} />)}
      </div>
      {!atStart && <Arrow side="left" onClick={() => step(-1)} />}
      {!atEnd && <Arrow side="right" onClick={() => step(1)} />}
    </div>
  );
}

function Arrow({ side, onClick }: { side: "left" | "right"; onClick: () => void }) {
  const left = side === "left";
  return (
    <button type="button" onClick={onClick} aria-label={left ? "Earlier reviews" : "More reviews"}
      className={`absolute top-1/2 -translate-y-1/2 ${left ? "-left-4" : "-right-4"} z-10 hidden sm:grid place-items-center
        h-10 w-10 rounded-full border border-white/15 bg-[#0c0d13]/90 text-white/80 backdrop-blur
        hover:text-white hover:border-white/30 transition-colors cursor-pointer`}>
      <svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
        <path d={left ? "M10 3 5 8l5 5" : "m6 3 5 5-5 5"} strokeLinecap="round" strokeLinejoin="round" />
      </svg>
    </button>
  );
}

const LONG = 180;

function ReviewCard({ review: r }: { review: ReviewDto }) {
  const [open, setOpen] = useState(false);
  const long = (r.body?.length ?? 0) > LONG;
  return (
    <figure data-card className="panel p-5 flex flex-col gap-3 snap-start shrink-0 w-[85%] sm:w-[calc(50%-10px)] xl:w-[calc(33.333%-14px)]">
      <Stars value={r.rating ?? 0} />
      <Text as="div" size="1" color="gray">
        <Text weight="bold" className="text-white/90">{r.authorName}</Text> · {timeAgo(r.createdAt)}
      </Text>
      <blockquote className={`text-sm text-white/80 whitespace-pre-wrap flex-1 ${open ? "" : "line-clamp-5"}`}>{r.body}</blockquote>
      {long && (
        <button type="button" className="self-start text-xs underline text-white/60 hover:text-white cursor-pointer" onClick={() => setOpen(!open)}>
          {open ? "Show less" : "Read more"}
        </button>
      )}
      <figcaption className="border-t border-white/10 pt-3">
        <Text as="div" size="1" color="gray">{r.serviceName}{r.coachName && ` · coached by ${r.coachName}`}</Text>
      </figcaption>
    </figure>
  );
}
