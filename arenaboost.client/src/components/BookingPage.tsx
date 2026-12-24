import type { ReactNode } from "react";
import { Link } from "react-router";
import { Theme } from "@radix-ui/themes";
import type { ServiceLook } from "../serviceLook";

// the frame of a booking page: a way back, a compact title with the service's icon, and the service's colour
// for every control inside, the same as on its home page card
export default function BookingPage({ look, title, subtitle, back, action, children }: {
  look: ServiceLook;
  title: string;
  subtitle?: ReactNode;
  // where the way back leads; the services unless said otherwise
  back?: { to: string; label: string };
  // on the right of the title
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <Theme accentColor={look.accent} hasBackground={false}>
      <div className="plan-accent mx-auto max-w-[1040px]" data-accent={look.accent}>
        <Link to={back?.to ?? "/#services"} className="inline-flex items-center gap-1.5 rounded text-sm text-white/60 transition-colors hover:text-white">
          <svg className="h-4 w-4" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" aria-hidden="true">
            <path d="m10 4-4 4 4 4" strokeLinecap="round" strokeLinejoin="round" />
          </svg>
          {back?.label ?? "Back to services"}
        </Link>
        <header className="mt-5 mb-6 flex flex-wrap items-start gap-4 sm:flex-nowrap sm:items-center">
          <span className="plan-icon">{look.icon}</span>
          <div className="min-w-0 flex-1">
            <h1 className="text-2xl font-semibold leading-tight tracking-tight text-white break-words">{title}</h1>
            {subtitle && <p className="mt-1 text-sm leading-6 text-white/65 text-pretty">{subtitle}</p>}
          </div>
          {action}
        </header>
        {children}
      </div>
    </Theme>
  );
}
