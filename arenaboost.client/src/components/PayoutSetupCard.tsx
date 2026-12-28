import { Link } from "react-router";
import { Badge, Button, Flex, Text } from "@radix-ui/themes";
import type { PayoutsDto } from "../clients/ArenaBoost";

// where someone's Stripe setup stands, on the coach and advertiser pages; the rest is on /payouts
export default function PayoutSetupCard({ payouts }: { payouts: PayoutsDto | null }) {
  if (!payouts?.enabled) return null;
  const ready = payouts.setup === "Ready";
  return (
    <section className="panel p-4">
      <Flex justify="between" align="center" gap="3" wrap="wrap">
        <div className="min-w-0">
          <Flex align="center" gap="2" wrap="wrap">
            <Text size="2" weight="bold">Payouts</Text>
            <Badge color={ready ? "green" : "amber"}>{ready ? "Ready" : payouts.inReview ? "Stripe is checking" : "Not set up"}</Badge>
          </Flex>
          <Text as="p" size="2" color="gray" mt="1" className="text-pretty">
            {ready ? payouts.payPal?.enabled && !payouts.payPal.sendTo && !payouts.payPal.keepInBusiness
                ? "Your Stripe is ready. Add your PayPal or Venmo too, for customers who pay that way."
                : "You're paid when an admin completes a ticket."
              : payouts.inReview ? "Stripe is checking your details. There's nothing more to do for now."
              : payouts.requiredToClaim ? "Set up payouts with Stripe before you request tickets."
              : "Set up payouts with Stripe so we can pay you."}
          </Text>
        </div>
        <Button asChild size="2" variant={ready || payouts.inReview ? "soft" : "solid"}>
          <Link to="/payouts">{ready || payouts.inReview ? "View payouts" : payouts.setup === "Incomplete" ? "Continue setup" : "Set up payouts"}</Link>
        </Button>
      </Flex>
    </section>
  );
}
