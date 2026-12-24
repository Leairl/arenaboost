import type { OrderStatus } from "../clients/ArenaBoost";

const STEPS = ["Payment", "Coach assigned", "Coaching", "Complete"];
// how many steps are behind the customer in each status
const DONE: Record<OrderStatus, number> = { AwaitingPayment: 0, Open: 1, InProgress: 2, Completed: 4, Cancelled: 0 };

// where the ticket stands, and in one sentence what happens next
export default function TicketProgress({ status, text }: { status: OrderStatus; text: string }) {
  const done = DONE[status];
  return (
    <section aria-label="Progress" className="border-b border-white/10 p-5 sm:px-8 sm:py-6">
      {status !== "Cancelled" && (
        <ol className="mb-5 grid grid-cols-4 gap-2 sm:gap-3">
          {STEPS.map((label, i) => {
            const state = i < done ? "done" : i === done ? "current" : "later";
            return (
              <li key={label} aria-current={state === "current" ? "step" : undefined}>
                <div className="h-1 rounded-full" style={{ background: state === "later" ? "rgba(255,255,255,0.1)" : "var(--plan)", opacity: state === "current" ? 0.45 : 1 }} />
                <div className={`mt-2.5 flex items-start gap-1.5 text-xs leading-4 sm:text-[13px] ${state === "later" ? "text-white/50" : "font-medium text-white"}`}>
                  {state === "done" && (
                    <svg className="mt-px hidden h-3.5 w-3.5 flex-none sm:block" style={{ color: "var(--plan-text)" }} viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
                      <path d="m3.5 8.5 3 3 6-7" strokeLinecap="round" strokeLinejoin="round" />
                    </svg>
                  )}
                  {label}
                  {state === "done" && <span className="sr-only">(done)</span>}
                </div>
              </li>
            );
          })}
        </ol>
      )}
      <p className="text-sm leading-6 text-white/75 text-pretty" role="status">{text}</p>
    </section>
  );
}
