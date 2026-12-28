import { Card, Flex, Text } from "@radix-ui/themes";
import type { EarningsDto } from "../clients/ArenaBoost";
import { formatPrice } from "../api";

export default function EarningsCards({ earnings }: { earnings: EarningsDto }) {
  return (
    <Flex gap="3" wrap="wrap">
      <Card size="2" className="min-w-48">
        <Text as="div" size="2" color="gray">Earned</Text>
        <Text as="div" size="6" weight="bold">{formatPrice(earnings.earned)}</Text>
        <Text as="div" size="1" color="gray">completed tickets</Text>
      </Card>
      <Card size="2" className="min-w-48">
        <Text as="div" size="2" color="gray">Pending</Text>
        <Text as="div" size="6" weight="bold">{formatPrice(earnings.pending)}</Text>
        <Text as="div" size="1" color="gray">paid tickets not completed yet, before the payment fee</Text>
      </Card>
    </Flex>
  );
}
