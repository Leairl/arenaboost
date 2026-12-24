import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router";
import { Button, Callout, Container, Flex, Grid, Text } from "@radix-ui/themes";
import type { BoostService, ReviewSummaryDto } from "../clients/ArenaBoost";
import { catalogClient, errorMessage, reviewClient } from "../api";
import ServicePlans from "../components/ServicePlans";
import ReviewShowcase from "../components/ReviewShowcase";
import { useMatchmakingPrice } from "../matchmaking";
import HeroCarousel from "../components/HeroCarousel";
import MeetTheElite from "../components/MeetTheElite";
import "../components/hero-arena.css";

const steps = [
  { title: "Pick a service", text: "Hourly 2v2 or 3v3 coaching, or a VOD review. Add your Discord ID and a link to your character." },
  { title: "Pay securely", text: "Sign a short coaching agreement, then check out through Stripe." },
  { title: "Get matched", text: "Coaches request your ticket and an admin approves the right one for it." },
  { title: "Play and learn", text: "We set up a private Discord group, you agree on times, and your coach joins you in game or on a call." },
];

const faqs = [
  { q: "What happens in an hourly session?", a: "You play your own character in 2v2 or 3v3, and your coach plays in your group with you. They call plays as the game goes, explain why, and go over what to change between games, with voice on Discord. In 3v3, two coaches play with you." },
  { q: "Which regions do you cover?", a: "Live coaching, where a coach plays with you, is only available for North American (NA) World of Warcraft accounts for now, and so is Matchmaking. VOD reviews you book on their own are open to every region." },
  { q: "Do I have to share my account?", a: "No, and please don't. You play your own character in every session, and our coaches never log in to a customer's account. If anyone asks for your password and says they're from ConquestCoaching, don't give it to them, and tell us." },
  { q: "Do you promise a rating or a title?", a: "No. You pay for a coach's time and teaching. Your results depend on your own play and the games you get, so we don't promise a rating, title or reward. The rating range on hourly coaching only shows who it suits best." },
  { q: "What's a VOD review?", a: "A one-on-one call with a coach, going through your recorded games. Send links to your recordings with your ticket, or share your screen on the call. It's paid by the hour." },
  { q: "What's Matchmaking?", a: "A monthly subscription for finding people to play with. Our staff introduce you to partners at your level and help set up a time, and you get one live VOD review call with a pro each month. It's for North American (NA) accounts only. It renews each month until you cancel, and you can cancel any time." },
  { q: "How do I talk to my coach?", a: "Once an admin approves a coach for your ticket, they set up a private Discord group with you, the coach and the admin. You can also message us on the ticket page at any time." },
  { q: "When does my coaching start?", a: "Once you've paid, we approve a coach for you. Start times depend on coach availability; your ticket page shows where things are." },
  { q: "Can I cancel and get a refund?", a: "Yes. Cancel before your first session for a full refund. After that, we refund the hours you haven't used. Ask on your ticket page; our service policy has the details." },
  { q: "Are you affiliated with Blizzard?", a: "No. We're an independent coaching service, not affiliated with, endorsed by or sponsored by Blizzard Entertainment. Blizzard sets its own rules for World of Warcraft accounts and makes its own decisions about them, which we don't control. Our terms of use explain more." },
  { q: "Can I check on my order without an account?", a: "Yes. Every ticket has a private tracking link. Anyone with the link can see the ticket and message on it, so keep it to yourself." },
];

export default function Home() {
  const [services, setServices] = useState<BoostService[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reviews, setReviews] = useState<ReviewSummaryDto | null>(null);

  useEffect(() => {
    catalogClient.getServices().then(setServices).catch((e) => setError(errorMessage(e)));
    // reviews are extra; the page works without them
    reviewClient.public().then(setReviews).catch(() => setReviews(null));
  }, []);

  const matchmakingPrice = useMatchmakingPrice();

  return (
    <>
      <HeroCarousel slides={[
        {
          id: "arena",
          label: "Arena coaching",
          content: (
            <>
              <Container size="4" px="4" className="relative">
                <div className="pt-24 pb-28 md:pt-36 md:pb-40 max-w-3xl">
                  <div className="eyebrow mb-4" style={{ color: "#ffd36b" }}>World of Warcraft arena coaching</div>
                  <h1 className="arena-title display text-6xl md:text-8xl lg:text-9xl text-white">
                    Master the <span className="arena-gold arena-gold-shine">arena</span>
                  </h1>
                  <Text as="p" size="4" mt="5" className="max-w-xl text-white/80">
                    Live 2v2 and 3v3 coaching. You play your own character, and your coach plays alongside you and
                    explains every decision.
                  </Text>
                  <Flex gap="3" mt="7" wrap="wrap">
                    <Button asChild size="4" className="arena-cta"><a href="#services">See services</a></Button>
                    <Button asChild size="4" variant="surface" color="gray" highContrast><Link to="/track">Track a ticket</Link></Button>
                  </Flex>
                  <div className="mt-8 flex flex-wrap gap-2">
                    <span className="arena-chip">Coached by AWC competitors</span>
                    <span className="arena-chip"><strong>100+</strong> clients coached</span>
                  </div>
                </div>
              </Container>
            </>
          ),
        },
      ]} />

      <section id="services" className="section scroll-mt-16">
        <Container size="4" px="4">
          <SectionTitle eyebrow="Services" title="Choose your coaching">
            Play with a coach, review your games one on one{matchmakingPrice ? ", or find arena partners" : ""}.
          </SectionTitle>
          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          {!services && !error && <Text color="gray">Loading services…</Text>}
          {services?.length === 0 && <Text color="gray">No services are available right now.</Text>}
          {!!services?.length && <ServicePlans services={services} matchmakingPrice={matchmakingPrice} />}
        </Container>
      </section>

      <MeetTheElite />

      {!!reviews?.count && (
        <section id="reviews" className="section border-t border-white/10 scroll-mt-16">
          <Container size="4" px="4">
            <SectionTitle eyebrow="Reviews" title="What our customers say">
              Real reviews from customers we've coached. Nothing is filtered by rating.
            </SectionTitle>
            <ReviewShowcase summary={reviews} />
          </Container>
        </section>
      )}

      <section className="section border-y border-white/10 bg-[#0c0d13]">
        <Container size="4" px="4">
          <SectionTitle eyebrow="How it works" title="From ticket to first session in four steps" />
          <Grid columns={{ initial: "1", sm: "2", md: "4" }} gap="4">
            {steps.map((s, i) => (
              <div key={s.title} className="panel p-6">
                <div className="display text-5xl" style={{ color: "var(--accent-11)" }}>{String(i + 1).padStart(2, "0")}</div>
                <Text as="div" size="4" weight="bold" mt="3">{s.title}</Text>
                <Text as="p" size="2" color="gray" mt="2">{s.text}</Text>
              </div>
            ))}
          </Grid>
        </Container>
      </section>

      <section className="section">
        <Container size="3" px="4">
          <SectionTitle eyebrow="FAQ" title="Questions, answered" center />
          <div className="flex flex-col gap-3">
            {faqs.map((f) => (
              <details key={f.q} className="panel group px-5 py-4 open:border-white/20">
                <summary className="flex cursor-pointer list-none items-center justify-between gap-4 font-semibold">
                  {f.q}
                  <span className="text-xl leading-none text-white/50 transition-transform group-open:rotate-45">+</span>
                </summary>
                <Text as="p" size="2" color="gray" mt="3">{f.a}</Text>
              </details>
            ))}
          </div>
        </Container>
      </section>

      <section className="hero-bg border-t border-white/10">
        <Container size="4" px="4" className="relative">
          <Flex direction={{ initial: "column", md: "row" }} align={{ md: "center" }} justify="between" gap="5" py="9">
            <div>
              <h2 className="display text-4xl md:text-5xl text-white">Ready to play with a coach?</h2>
              <Text as="p" color="gray" size="3" mt="2">Open a ticket in a couple of minutes. Coaches see it as soon as it's paid.</Text>
            </div>
            <Flex gap="3">
              <Button asChild size="4"><Link to="/order">Get coached</Link></Button>
              <Button asChild size="4" variant="soft" color="gray"><Link to="/apply/coach">Become a coach</Link></Button>
            </Flex>
          </Flex>
        </Container>
      </section>
    </>
  );
}

function SectionTitle({ eyebrow, title, center, children }: { eyebrow: string; title: string; center?: boolean; children?: ReactNode }) {
  return (
    <div className={center ? "mb-10 text-center" : "mb-10"}>
      <div className="eyebrow mb-2">{eyebrow}</div>
      <h2 className="display text-4xl md:text-5xl text-white">{title}</h2>
      {children && <Text as="p" color="gray" size="3" mt="3" className={center ? "mx-auto max-w-2xl" : "max-w-2xl"}>{children}</Text>}
    </div>
  );
}

