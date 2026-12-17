import { Link } from "react-router";
import { Badge, Button, Flex, Text } from "@radix-ui/themes";
import { formatPrice } from "../api";
import { MATCHMAKING_PERKS } from "../lfg";

// the Matchmaking membership among the services: a monthly membership rather than a ticket, so it has its own card
export default function MatchmakingCard({ price }: { price: number }) {
  return (
    <div className="panel panel-hover flex flex-col">
      <div className="card-art card-art-hourly">
        <span className="display text-6xl text-white/95 relative z-10">LFG</span>
        <Badge size="2" variant="solid" color="green" className="absolute! top-3 right-3 z-10">Monthly</Badge>
      </div>
      <Flex direction="column" gap="3" p="5" className="flex-1">
        <div>
          <Text as="div" size="1" color="gray" className="uppercase tracking-wider">World of Warcraft</Text>
          <Text as="div" size="5" weight="bold">Matchmaking membership</Text>
        </div>
        <Text size="2" color="gray">
          Find arena partners through our directory of players. Tell us when you want to play and we set up the session.
        </Text>
        <ul className="flex flex-col gap-1.5 text-sm text-white/80">
          {[...MATCHMAKING_PERKS, "Cancel any time"].map((f) => (
            <li key={f} className="flex gap-2"><span style={{ color: "var(--accent-11)" }}>✓</span>{f}</li>
          ))}
        </ul>
        <Flex align="end" justify="between" mt="auto" pt="3" className="border-t border-white/10">
          <div>
            <Text as="div" size="1" color="gray">Per month</Text>
            <Text as="div" className="display text-3xl text-white">{formatPrice(price)}</Text>
          </div>
          <Button asChild size="3"><Link to="/lfg?tab=mine">Get matched</Link></Button>
        </Flex>
      </Flex>
    </div>
  );
}
