import { useId, type ReactNode } from "react";
import { formatPrice } from "../api";
import type { ServiceLook } from "../serviceLook";

// the parts the booking pages are built from, so the order page and Matchmaking always match

// one line of the form: its name on the left, the answer on the right, a hairline above. A group holds several
// controls that carry their own name, so it isn't a <label>
export function Row({ label, hint, group, children }: { label: string; hint?: ReactNode; group?: boolean; children: ReactNode }) {
  const Tag = group ? "div" : "label";
  return (
    <Tag className="grid gap-x-6 gap-y-2 border-t border-white/10 py-3.5 sm:grid-cols-[8rem_minmax(0,1fr)]">
      <span className="text-sm leading-5 text-white/70 sm:pt-2.5" aria-hidden={group || undefined}>{label}</span>
      <span className="block min-w-0">
        {children}
        {hint && <span className="mt-2 block text-[13px] leading-5 text-white/60 text-pretty">{hint}</span>}
      </span>
    </Tag>
  );
}

// radio buttons drawn as one segmented bar; three or more stack on phones
export function Choice({ label, value, onChange, options }: {
  label: string;
  value?: string;
  onChange: (v: string) => void;
  options: { value: string; label: string }[];
}) {
  const id = useId();
  return (
    <div className={`grid min-h-10 gap-1 rounded-lg bg-white/[0.05] p-1 ${options.length > 2 ? "sm:auto-cols-fr sm:grid-flow-col" : "auto-cols-fr grid-flow-col"}`}
      role="radiogroup" aria-label={label}>
      {options.map((o) => (
        <label key={o.value} className="relative flex min-h-8 cursor-pointer items-center justify-center rounded-md px-2 text-center text-sm font-medium text-white/65 transition-colors
          hover:text-white has-checked:bg-(--accent-a4) has-checked:text-white has-checked:shadow-[inset_0_0_0_1px_var(--accent-a7)]
          has-focus-visible:outline-2 has-focus-visible:outline-offset-1 has-focus-visible:outline-(--accent-8)">
          <input type="radio" className="absolute inset-0 cursor-pointer appearance-none rounded-md outline-none" name={id} value={o.value}
            checked={o.value === value} onChange={() => onChange(o.value)} />
          {o.label}
        </label>
      ))}
    </div>
  );
}

// what is being ordered, at the top of the summary
export function SummaryService({ look, name }: { look: ServiceLook; name: string }) {
  return (
    <div className="flex items-center gap-3">
      <span className="plan-icon !h-9 !w-9">{look.icon}</span>
      <span className="min-w-0 text-[15px] font-medium leading-5 text-white break-words">{name}</span>
    </div>
  );
}

export function SummaryLine({ label, value, green }: { label: string; value: ReactNode; green?: boolean }) {
  return (
    <div className="flex items-baseline justify-between gap-4" style={green ? { color: "var(--green-11)" } : undefined}>
      <dt className={`min-w-0 break-words ${green ? "" : "text-white/70"}`}>{label}</dt>
      <dd className={`min-w-0 text-right ${green ? "" : "text-white"}`}>{value}</dd>
    </div>
  );
}

export function Total({ label, amount }: { label: string; amount: number | null | undefined }) {
  return (
    <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-2 border-t border-white/10 pt-5">
      <span className="text-sm font-medium text-white">{label}</span>
      <span className="text-4xl font-semibold leading-none tracking-tight tabular-nums text-white">{formatPrice(amount && amount > 0 ? amount : 0)}</span>
    </div>
  );
}

export function SecurePayment({ payPal = false }: { payPal?: boolean }) {
  return (
    <p className="flex items-center justify-center gap-1.5 text-xs text-white/60">
      <svg className="h-3.5 w-3.5 flex-none" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.4" aria-hidden="true">
        <rect x="3" y="7" width="10" height="6.5" rx="1.5" /><path d="M5.5 7V5a2.5 2.5 0 0 1 5 0v2" />
      </svg>
      Secure payment through Stripe{payPal && " or PayPal"}
    </p>
  );
}
