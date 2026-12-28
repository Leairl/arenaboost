import { useId, type ReactNode } from "react";
import { Checkbox, Flex, Text } from "@radix-ui/themes";
import { formatPrice } from "../api";
import type { Consent } from "../consent";

// the payer accepts the service policy and, in a box of its own, the cancellation and refund policy: never ticked for
// them, and the server refuses to start checkout without both. With a monthly price it's the Matchmaking
// subscription's version, which says it renews.
export default function PolicyConsent({ value, onChange, monthlyPrice, naOnly, custom, large }: {
  value: Consent;
  onChange: (v: Consent) => void;
  monthlyPrice?: number;
  // live coaching, where a coach plays with the customer, and Matchmaking are only for NA accounts
  naOnly?: boolean;
  // a custom ticket: may not be sold by the hour, and may or may not include playing together
  custom?: boolean;
  // bigger text and boxes, on a ticket's sheet
  large?: boolean;
}) {
  const subscription = monthlyPrice !== undefined;
  return (
    <div className="flex flex-col gap-4">
      <Box large={large} checked={value.policy} onChange={(policy) => onChange({ ...value, policy })}
        terms={custom ? "If the service includes playing with a coach, your World of Warcraft account must be a North American (NA) account." : undefined}>
        I accept the <PolicyLink to="/policy">service policy</PolicyLink>{naOnly && " and confirm this is a North American (NA) account"}.
      </Box>
      <Box large={large} checked={value.refunds} onChange={(refunds) => onChange({ ...value, refunds })}
        terms={subscription
          ? "Cancel at any time on this page. You keep access until the end of the month you paid for; a month you've paid for isn't refundable."
          : `Full refund if you cancel before the first session. After that, ${custom ? "any part not yet delivered" : "unused hours"} will be refunded; completed sessions are non-refundable unless a session was not delivered as described.`}>
        I accept the <PolicyLink to="/policy#refunds">cancellation and refund policy</PolicyLink>
        {subscription && <>, and authorize {formatPrice(monthlyPrice)} USD every month until I cancel</>}.
      </Box>
    </div>
  );
}

// one box, with its terms in view under it before payment, not only behind the link
function Box({ checked, onChange, terms, large, children }: {
  checked: boolean;
  onChange: (v: boolean) => void;
  terms?: string;
  large?: boolean;
  children: ReactNode;
}) {
  const termsId = useId();
  return (
    <div className="flex flex-col gap-1.5">
      <Text as="label" size={large ? "3" : "2"}>
        <Flex gap={large ? "3" : "2"} align="start">
          <Checkbox size={large ? "3" : "2"} mt={large ? "2px" : "1"} checked={checked} onCheckedChange={(v) => onChange(v === true)} required aria-describedby={terms && termsId} />
          <span>{children}</span>
        </Flex>
      </Text>
      {terms && <p id={termsId} className={`${large ? "pl-8 text-sm" : "pl-6 text-xs"} leading-5 text-white/60 text-pretty`}>{terms}</p>}
    </div>
  );
}

const PolicyLink = ({ to, children }: { to: string; children: ReactNode }) => (
  <a href={to} target="_blank" rel="noopener" className="underline" style={{ color: "var(--accent-11)" }}>{children}</a>
);
