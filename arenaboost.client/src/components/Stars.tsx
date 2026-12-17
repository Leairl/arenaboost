// a 1–5 star rating; clickable when onChange is given
export default function Stars({ value, onChange, size = "text-lg" }: {
  value: number;
  onChange?: (v: number) => void;
  size?: string;
}) {
  return (
    <span className={`inline-flex gap-0.5 leading-none ${size}`} role={onChange ? "radiogroup" : "img"}
      aria-label={onChange ? "Rating" : `${value} out of 5 stars`}>
      {[1, 2, 3, 4, 5].map((n) => {
        const on = n <= Math.round(value);
        const star = <span style={{ color: on ? "var(--amber-9)" : "rgba(255,255,255,0.2)" }}>★</span>;
        return onChange ? (
          <button key={n} type="button" role="radio" aria-checked={n === value} aria-label={`${n} star${n === 1 ? "" : "s"}`}
            onClick={() => onChange(n)} className="cursor-pointer transition-transform hover:scale-110">{star}</button>
        ) : <span key={n}>{star}</span>;
      })}
    </span>
  );
}
