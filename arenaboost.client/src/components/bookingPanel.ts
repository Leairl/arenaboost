// the booking pages' layout: one panel, the form and the summary side by side, anything else attached underneath.
export const PANEL = "overflow-hidden rounded-2xl border border-white/10 bg-[#101218]";
export const COLUMNS = "lg:grid lg:grid-cols-[minmax(0,1fr)_340px]";
export const ASIDE = "min-w-0 border-t border-white/10 bg-black/25 p-5 sm:p-8 lg:p-7 lg:border-t-0 lg:border-l";

// every text field on the booking pages: filled rather than outlined, so the rows stay quiet
export const SOFT = { size: "3", variant: "soft", color: "gray" } as const;
