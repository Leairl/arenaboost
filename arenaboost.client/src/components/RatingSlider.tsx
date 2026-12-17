import { Slider, Text } from "@radix-ui/themes";
import type { BoostService } from "../clients/ArenaBoost";
import { RATING_MILESTONES, ratingEdges, snapClimb } from "../pricing";

// picks a guaranteed-rating climb: the two ends of the bar stop only at the price brackets' edges (0, 1400, 1600…),
// so every price is a sum of whole brackets. A milestone button sets the target in one click.
export default function RatingSlider({ service, from, to, onChange, color, label }: {
  service: BoostService;
  from: number;
  to: number;
  onChange: (from: number, to: number) => void;
  color?: "blue" | "amber";
  label?: string;
}) {
  const edges = ratingEdges(service.ratingBrackets);
  if (edges.length < 2) return null;
  const last = edges.length - 1;
  // ratings off the edges (an old link, say) snap to the nearest ones
  const [start, end] = snapClimb(service.ratingBrackets, from, to);
  const lo = edges.indexOf(start);
  const hi = edges.indexOf(end);
  const milestones = RATING_MILESTONES.filter((m) => edges.includes(m.rating) && m.rating > edges[0]);

  return (
    <div className="flex flex-col gap-3">
      {label && <Text size="2" weight="medium">{label}</Text>}
      <Slider value={[lo, hi]} min={0} max={last} step={1} minStepsBetweenThumbs={1} color={color}
        onValueChange={([f, t]) => onChange(edges[f], edges[t])} aria-label="Current and target rating" />
      {/* the ratings the ends can stop at, under their marks */}
      <div className="relative h-4 text-[10px] text-white/50 -mt-1 mx-[9px]">
        {edges.map((e, i) => (
          <span key={e} className="absolute -translate-x-1/2 tabular-nums"
            style={{ left: `${(i / last) * 100}%`, color: i === lo || i === hi ? "#fff" : undefined }}>
            {e === 0 ? "0" : `${e / 1000}k`.replace(/\.0k$/, "k")}
          </span>
        ))}
      </div>
      {milestones.length > 0 && (
        <div className="grid gap-2" style={{ gridTemplateColumns: `repeat(${milestones.length}, minmax(0, 1fr))` }}>
          {milestones.map((m) => (
            <button key={m.rating} type="button" className="rating-milestone" aria-pressed={edges[hi] === m.rating}
              onClick={(e) => { e.stopPropagation(); onChange(edges[lo] < m.rating ? edges[lo] : edges[0], m.rating); }}>
              <span className="block font-semibold">{m.name}</span>
              <span className="block text-white/60">{m.rating}</span>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
