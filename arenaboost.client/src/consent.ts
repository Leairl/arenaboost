// the two boxes a payer ticks before checkout, each on its own: the service policy, and cancellation and refunds
export interface Consent {
  policy: boolean;
  refunds: boolean;
}

export const NO_CONSENT: Consent = { policy: false, refunds: false };

// a first and a last name, which is what it takes to sign the coaching agreement
export const isFullName = (name: string) => name.trim().split(/\s+/).filter((w) => /\p{L}/u.test(w)).length >= 2;
