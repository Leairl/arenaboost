import { useEffect, useState } from "react";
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
  { title: "Pick a service", text: "Live coaching or a VOD review." },
  { title: "Pay securely", text: "Sign the coaching agreement and check out with Stripe." },
  { title: "Get matched", text: "We assign a coach suited to your class and goals." },
  { title: "Play and learn", text: "Meet your coach on Discord at a time you agree on." },
];

const faqs = [
  { q: "What happens in an hourly session?", a: "You play your own character with your coach in your group, on Discord voice. 3v3 sessions include two coaches." },
  { q: "Which regions do you cover?", a: "Live coaching and Matchmaking are for North American (NA) accounts only. VOD reviews booked on their own are open to every region." },
  { q: "Do I have to share my account?", a: "No. You play your own character in every session. Never share your password with anyone, including our coaches." },
  { q: "Do you promise a rating or a title?", a: "No. You pay for a coach's time and teaching. Your current rating only sets the hourly price." },
  { q: "When does my coaching start?", a: "Once you've paid and we've approved a coach. Times depend on availability, and your ticket page shows the status." },
  { q: "Can I cancel and get a refund?", a: "Yes. Cancel before your first session for a full refund. After that, we refund unused hours. Matchmaking can be cancelled at any time, but months already paid for aren't refunded." },
  { q: "Are you affiliated with Blizzard?", a: "No. We're an independent coaching service, not affiliated with or endorsed by Blizzard Entertainment." },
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
                    Live 2v2 and 3v3 coaching with experienced competitors.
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
          <SectionTitle eyebrow="Services" title="Choose your coaching" />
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
            <SectionTitle eyebrow="Reviews" title="What our customers say" />
            <ReviewShowcase summary={reviews} />
          </Container>
        </section>
      )}

      <section className="section border-y border-white/10 bg-[#0c0d13]">
        <Container size="4" px="4">
          <SectionTitle eyebrow="How it works" title="Four simple steps" />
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

function SectionTitle({ eyebrow, title, center }: { eyebrow: string; title: string; center?: boolean }) {
  return (
    <div className={center ? "mb-10 text-center" : "mb-10"}>
      <div className="eyebrow mb-2">{eyebrow}</div>
      <h2 className="display text-4xl md:text-5xl text-white">{title}</h2>
    </div>
  );
}

