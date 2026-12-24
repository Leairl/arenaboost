import type { PayoutRole, PayoutStatus } from "./clients/ArenaBoost";

export const payoutRoleLabel: Record<PayoutRole, string> = {
  Coach: "Coach",
  FormerCoach: "Coach for part of it",
  Referrer: "Advertiser",
};

export const payoutStatusLabel: Record<PayoutStatus, string> = {
  Pending: "Waiting",
  Processing: "Sending",
  Paid: "Paid",
  PaidOutside: "Paid another way",
};

export const payoutStatusColor: Record<PayoutStatus, "amber" | "blue" | "green"> = {
  Pending: "amber",
  Processing: "blue",
  Paid: "green",
  PaidOutside: "green",
};
