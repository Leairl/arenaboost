import { Link } from "react-router";
import { Badge, Button, Flex, Text } from "@radix-ui/themes";
import type { BoostService } from "../clients/ArenaBoost";
import { formatPrice } from "../api";

const features: Record<string, string[]> = {
  Hourly: ["Play alongside a vetted coach", "Insightful feedback as you play", "Pick any number of hours", "Coordinated in a private Discord group"],
  GuaranteedRating: ["We reach your target rating", "Priced per rating point", "Coordinated in a private Discord group"],
  Pilot: ["A top coach plays on your account to earn the title", "Account sharing through VPN services", "One fixed price", "Updates in a private Discord group"],
};

// "2v2" from "2v2 Hourly", shown large on the card art
const bracketOf = (name = "") => /\d\s*v\s*\d/i.exec(name)?.[0].replace(/\s/g, "") ?? "PvP";
// "R1" or "GLAD" for pilot cards
const titleOf = (name = "") => (/rank\s*1|\br1\b/i.test(name) ? "R1" : /glad/i.test(name) ? "GLAD" : "PILOT");

export default function ServiceCard({ service: s }: { service: BoostService }) {
  const hourly = s.kind === "Hourly";
  const pilot = s.kind === "Pilot";
  return (
    <div className="panel panel-hover flex flex-col">
      <div className={pilot ? "card-art card-art-pilot" : hourly ? "card-art card-art-hourly" : "card-art card-art-guaranteed"}>
        <span className="display text-6xl text-white/95 relative z-10">{pilot ? titleOf(s.name) : bracketOf(s.name)}</span>
        <Badge size="2" variant="solid" color={pilot ? "amber" : hourly ? "violet" : undefined} className="absolute! top-3 right-3 z-10">
          {pilot ? "Pilot" : hourly ? "Hourly" : "Guaranteed"}
        </Badge>
      </div>
      <Flex direction="column" gap="3" p="5" className="flex-1">
        <div>
          <Text as="div" size="1" color="gray" className="uppercase tracking-wider">{s.game}</Text>
          <Text as="div" size="5" weight="bold">{s.name}</Text>
        </div>
        <Text size="2" color="gray">{s.description}</Text>
        <ul className="flex flex-col gap-1.5 text-sm text-white/80">
          {(features[s.kind ?? "GuaranteedRating"]).map((f) => (
            <li key={f} className="flex gap-2">
              <span style={{ color: "var(--accent-11)" }}>✓</span>{f}
            </li>
          ))}
          {!pilot && (
            <li className="flex gap-2">
              <span style={{ color: "var(--accent-11)" }}>✓</span>
              {hourly ? `Recommended for ${s.minRating}–${s.maxRating} rating` : `Ratings ${s.minRating} to ${s.maxRating}`}
            </li>
          )}
        </ul>
        <Flex align="end" justify="between" mt="auto" pt="3" className="border-t border-white/10">
          <div>
            <Text as="div" size="1" color="gray">{pilot ? "Fixed price" : hourly ? "Per hour" : "Per rating point"}</Text>
            <Text as="div" className="display text-3xl text-white">
              {formatPrice(pilot ? s.fixedPrice : hourly ? s.pricePerHour : s.pricePerPoint)}
            </Text>
          </div>
          <Button asChild size="3">
            <Link to={`/order?service=${s.id}`}>Order now</Link>
          </Button>
        </Flex>
      </Flex>
    </div>
  );
}
