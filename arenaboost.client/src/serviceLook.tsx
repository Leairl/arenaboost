import type { ReactNode } from "react";
import type { BoostService } from "./clients/ArenaBoost";

// how each service looks, shared by the home page cards and the booking pages they lead to

export type Accent = "violet" | "cyan" | "green" | "amber";

export const SERVICE_ICONS = {
  clock: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.4" aria-hidden="true">
      <circle cx="12" cy="12" r="8.5" /><path d="M12 7.5V12l3 2" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  ),
  video: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.4" aria-hidden="true">
      <rect x="3" y="5" width="18" height="14" rx="2.5" /><path d="m10 9 5 3-5 3z" strokeLinejoin="round" />
    </svg>
  ),
  // a ticket, for custom services
  ticket: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.4" aria-hidden="true">
      <path d="M4 7.5h16v3a1.8 1.8 0 0 0 0 3.5v3H4v-3a1.8 1.8 0 0 0 0-3.5z" strokeLinejoin="round" /><path d="M14 7.5v9.5" strokeDasharray="2 2" />
    </svg>
  ),
  people: (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.4" aria-hidden="true">
      <circle cx="9" cy="8.5" r="3.2" /><path d="M3.5 19c.6-3.2 2.8-5 5.5-5s4.9 1.8 5.5 5" strokeLinecap="round" />
      <circle cx="16.5" cy="9.5" r="2.6" /><path d="M15.5 14.2c2.6-.3 4.5 1.3 5 4.3" strokeLinecap="round" />
    </svg>
  ),
};

export interface ServiceLook { accent: Accent; icon: ReactNode }

export const CUSTOM_LOOK: ServiceLook = { accent: "amber", icon: SERVICE_ICONS.ticket };
export const MATCHMAKING_LOOK: ServiceLook = { accent: "green", icon: SERVICE_ICONS.people };

export function serviceLook(kind: BoostService["kind"]): ServiceLook {
  if (kind === "Hourly") return { accent: "violet", icon: SERVICE_ICONS.clock };
  if (kind === "VodReview") return { accent: "cyan", icon: SERVICE_ICONS.video };
  return CUSTOM_LOOK;
}

// "2v2" from "2v2 Hourly"
export const variantLabel = (s: BoostService) => /\d\s*v\s*\d/i.exec(s.name ?? "")?.[0].replace(/\s/g, "") ?? s.name;
