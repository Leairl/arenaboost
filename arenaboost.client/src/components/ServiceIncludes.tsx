import type { DetailSection } from "../benefits";
import CheckList from "./CheckList";

// what a service includes, under the order page's panel: the main points on the left, and the details as rows that
// open on the right (underneath on small screens)
export default function ServiceIncludes({ name, intro, benefits, details }: {
  name: string;
  intro: string | null;
  benefits: string[];
  details: DetailSection[];
}) {
  return (
    <section className="mt-10 grid items-start gap-x-14 gap-y-8 lg:grid-cols-2" aria-label={`What ${name} includes`}>
      <div className="min-w-0">
        <h2 className="text-base font-semibold text-white">What's included</h2>
        {intro && <p className="mt-2 text-sm leading-6 text-white/65 text-pretty">{intro}</p>}
        <CheckList items={benefits} className="mt-4 flex flex-col gap-2.5 text-sm leading-6 text-white/85" />
      </div>
      {details.length > 0 && (
        <div className="min-w-0 border-y border-white/10">
          {details.map((d) => (
            // keyed by service too, so switching service starts with every row closed
            <details key={`${name} ${d.title}`} className="group border-b border-white/10 last:border-b-0">
              <summary className="flex cursor-pointer list-none items-center justify-between gap-4 rounded py-3.5 text-[15px] font-medium text-white/90 transition-colors hover:text-white focus-visible:outline-2 focus-visible:outline-(--accent-8) [&::-webkit-details-marker]:hidden">
                {d.title}
                <svg className="h-4 w-4 flex-none text-white/50 transition-transform group-open:rotate-180 motion-reduce:transition-none"
                  viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" aria-hidden="true">
                  <path d="m4 6 4 4 4-4" strokeLinecap="round" strokeLinejoin="round" />
                </svg>
              </summary>
              <ul className="flex list-disc flex-col gap-2 pb-5 pl-4 text-sm leading-6 text-white/65 marker:text-white/30">
                {d.items.map((item) => <li key={item} className="text-pretty">{item}</li>)}
              </ul>
            </details>
          ))}
        </div>
      )}
    </section>
  );
}
