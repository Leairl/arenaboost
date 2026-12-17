import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router";
import { Badge, Button, Callout, Container, Flex, Grid, Text } from "@radix-ui/themes";
import type { BoostService, ReviewSummaryDto } from "../clients/ArenaBoost";
import { catalogClient, errorMessage, reviewClient } from "../api";
import Stars from "../components/Stars";
import ServiceCard from "../components/ServiceCard";
import HeroCarousel from "../components/HeroCarousel";
import MeetTheElite from "../components/MeetTheElite";
import arenaScene from "../assets/arena-scene.svg?raw";
import "../components/hero-arena.css";

// things the site actually does; no invented review counts or stats
const trust = [
  { title: "Secure checkout", text: "Card payments through Stripe. We never see your card." },
  { title: "Your choice of how you play", text: "Play alongside your coach, or choose account sharing, where coaches connect through VPN services." },
  { title: "Approved coaches", text: "Every coach is approved by our admins before they take a ticket." },
  { title: "Private Discord group", text: "You, your coach and an admin in one chat for the whole session." },
];

const steps = [
  { title: "Pick a service", text: "Hourly play or a guaranteed rating, in 2v2 or 3v3. Add your Discord ID and a link to your character." },
  { title: "Pay securely", text: "Checkout runs on Stripe. Your ticket opens for coaches the moment it's paid." },
  { title: "Get matched", text: "Coaches request your ticket and an admin approves the right one for it." },
  { title: "Climb together", text: "We set up a private Discord group with you and your coach, and you start playing." },
];

// what every coaching session should feel like
const faqs = [
  { q: "Do I have to share my account?", a: "No. You can play alongside your coach on your own character. Account sharing is also available if you'd rather your coach play on your account. It carries more risk, so our coaches connect through VPN services to keep it as safe as possible. If you share, change your password once your service is finished." },
  { q: "What's the difference between hourly and guaranteed?", a: "Hourly buys play time with a coach at a rate per hour; the rating range is a recommendation. Guaranteed rating is priced per point, and we play until you reach your target." },
  { q: "How do I talk to my coach?", a: "Once an admin approves a coach for your ticket, they set up a private Discord group with you, the coach and the admin. You can also message us on the ticket page at any time." },
  { q: "When does my coaching start?", a: "Your ticket opens to coaches as soon as it's paid. Start times depend on coach availability; your ticket page shows where things are." },
  { q: "Can my account get banned?", a: "It's possible, and we'd rather you hear it from us. Blizzard can act against accounts involved in real-money trading (RMT), up to a ban. Account sharing adds to that risk; if you choose it, our coaches connect through VPN services to keep your account as safe as possible. No client has been recorded as banned from using our services; that's our record, not a guarantee. Our service policy explains more." },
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

  const hourly = services?.filter((s) => s.kind === "Hourly") ?? [];
  const guaranteed = services?.filter((s) => s.kind === "GuaranteedRating") ?? [];
  const pilots = services?.filter((s) => s.kind === "Pilot") ?? [];

  return (
    <>
      <HeroCarousel slides={[
        {
          id: "arena",
          label: "Arena coaching",
          className: "hero-slide-arena",
          content: (
            <>
              {/* our own SVG file, inlined so hero-arena.css can animate its braziers, embers and banners */}
              <div className="arena-scene" aria-hidden="true" dangerouslySetInnerHTML={{ __html: arenaScene }} />
              <div className="arena-shade" aria-hidden="true" />
              <Container size="4" px="4" className="relative">
                <div className="pt-24 pb-28 md:pt-36 md:pb-40 max-w-3xl">
                  <div className="eyebrow mb-4" style={{ color: "#ffd36b" }}>World of Warcraft arena coaching</div>
                  <h1 className="arena-title display text-6xl md:text-8xl lg:text-9xl text-white">
                    Climb the <span className="arena-gold arena-gold-shine">arena</span> ladder
                  </h1>
                  <Text as="p" size="4" mt="5" className="max-w-xl text-white/80">
                    Play 2v2 and 3v3 with approved coaches, by the hour or with a guaranteed rating. Pay securely, with
                    account sharing only if you choose it.
                  </Text>
                  <Flex gap="3" mt="7" wrap="wrap">
                    <Button asChild size="4" className="arena-cta"><a href="#services">See services</a></Button>
                    <Button asChild size="4" variant="surface" color="gray" highContrast><Link to="/track">Track a ticket</Link></Button>
                  </Flex>
                  <div className="mt-8 flex flex-wrap gap-2">
                    <span className="arena-chip"><strong>15×</strong> combined Rank 1</span>
                    <span className="arena-chip">Coached by AWC competitors</span>
                    <span className="arena-chip"><strong>100+</strong> clients coached</span>
                  </div>
                </div>
              </Container>
            </>
          ),
        },
        {
          id: "pvp-journey",
          label: "PvP Journey",
          className: "hero-slide-journey",
          content: (
            <Container size="4" px="4" className="relative">
              <div className="pt-20 pb-24 md:pt-28 md:pb-32 max-w-3xl">
                <Flex align="center" gap="3" mb="4">
                  <Badge size="2" variant="solid" color="amber">New in Patch 12.2</Badge>
                  <span className="eyebrow" style={{ color: "var(--amber-11)" }}>PvP Journey</span>
                </Flex>
                <h2 className="display text-6xl md:text-8xl text-white">
                  Fast-track the <span style={{ color: "var(--amber-11)" }}>PvP Journey</span>
                </h2>
                <Text as="p" size="4" color="gray" mt="5" className="max-w-xl">
                  Midnight Season 3 brings a warband-wide PvP Journey track. Every rank comes from Honor and Conquest,
                  and its rewards include Elite tokens for past Elite PvP sets. Our expedited process gets you through it
                  sooner, with sessions planned around the fastest Honor and Conquest, so you unlock the elite rewards
                  without the grind.
                </Text>
                <ul className="mt-5 grid gap-1.5 text-sm text-white/80 sm:grid-cols-3 max-w-2xl">
                  {["A plan built around your Journey rank", "Play alongside a coach, or a pilot", "Progress updates in Discord"].map((f) => (
                    <li key={f} className="flex gap-2"><span style={{ color: "var(--amber-11)" }}>✓</span>{f}</li>
                  ))}
                </ul>
                <Flex gap="3" mt="7" wrap="wrap">
                  <Button asChild size="4" variant="soft" color="gray"><a href="#services">See services</a></Button>
                </Flex>
              </div>
            </Container>
          ),
        },
      ]} />

      <section className="border-b border-white/10 bg-[#0c0d13]">
        <Container size="4" px="4">
          <Grid columns={{ initial: "1", sm: "2", md: "4" }} gap="5" py="6">
            {trust.map((t) => (
              <Flex key={t.title} gap="3" align="start">
                <span className="mt-1 h-2 w-2 shrink-0 rounded-full" style={{ background: "var(--accent-9)" }} />
                <div>
                  <Text as="div" size="2" weight="bold">{t.title}</Text>
                  <Text as="div" size="2" color="gray">{t.text}</Text>
                </div>
              </Flex>
            ))}
          </Grid>
        </Container>
      </section>

      <section id="services" className="section scroll-mt-16">
        <Container size="4" px="4">
          <SectionTitle eyebrow="Services" title="Choose your coaching">
            Pay for time with a coach, pay per point for a guaranteed rating
            {pilots.length > 0 ? ", or have a top coach pilot your account to Gladiator or Rank 1" : ""}. Every ticket is
            covered by our <Link to="/policy" className="underline">service policy</Link>.
          </SectionTitle>
          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          {!services && !error && <Text color="gray">Loading services…</Text>}
          {services?.length === 0 && <Text color="gray">No services are available right now.</Text>}
          {guaranteed.length > 0 && <ServiceGroup title="Guaranteed rating" services={guaranteed} />}
          {hourly.length > 0 && <ServiceGroup title="Hourly" services={hourly} />}
          {pilots.length > 0 && <ServiceGroup title="Title pilots" services={pilots} />}
        </Container>
      </section>

      <MeetTheElite />

      {!!reviews?.count && (
        <section id="reviews" className="section border-t border-white/10 scroll-mt-16">
          <Container size="4" px="4">
            <SectionTitle eyebrow="Reviews" title="What our customers say">
              Every review comes from a customer with a completed ticket.
            </SectionTitle>
            <Flex align="center" gap="3" mb="6">
              <span className="display text-5xl text-white">{reviews.average?.toFixed(1)}</span>
              <div>
                <Stars value={reviews.average ?? 0} />
                <Text as="div" size="2" color="gray">from {reviews.count} review{reviews.count === 1 ? "" : "s"}</Text>
              </div>
            </Flex>
            <Grid columns={{ initial: "1", sm: "2", lg: "3" }} gap="5">
              {reviews.reviews?.map((r, i) => (
                <figure key={i} className="panel p-6 flex flex-col gap-3">
                  <Stars value={r.rating ?? 0} />
                  <blockquote className="text-sm text-white/80 whitespace-pre-wrap flex-1">“{r.body}”</blockquote>
                  <figcaption>
                    <Text as="div" size="2" weight="bold">{r.authorName}</Text>
                    <Text as="div" size="1" color="gray">{r.serviceName}{r.coachName && ` · coached by ${r.coachName}`}</Text>
                  </figcaption>
                </figure>
              ))}
            </Grid>
          </Container>
        </section>
      )}

      <section className="section border-y border-white/10 bg-[#0c0d13]">
        <Container size="4" px="4">
          <SectionTitle eyebrow="How it works" title="From ticket to rating in four steps" />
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

      <section className="section pb-0">
        <Container size="4" px="4">
          <div className="panel p-6 md:p-8 flex flex-col md:flex-row gap-6 md:items-center justify-between"
            style={{ borderColor: "color-mix(in srgb, var(--amber-9) 45%, transparent)" }}>
            <div className="max-w-2xl">
              <div className="eyebrow mb-2" style={{ color: "var(--amber-11)" }}>Transparency</div>
              <h2 className="display text-3xl md:text-4xl text-white">Know the risks before you buy</h2>
              <Text as="p" size="2" color="gray" mt="3">
                Real-money trading (RMT) is against Blizzard's terms and can get an account banned, whoever you buy
                from. Account sharing is optional and adds to the risk; when you choose it, our coaches connect through VPN
                services to keep your account as safe as possible. No client has been recorded as banned from using our
                services. That's our record, not a promise, so we want you to decide with the full picture.
              </Text>
            </div>
            <Button asChild size="3" variant="soft" color="amber" className="shrink-0">
              <Link to="/policy#risks">Read our risk policy</Link>
            </Button>
          </div>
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
              <h2 className="display text-4xl md:text-5xl text-white">Ready to climb?</h2>
              <Text as="p" color="gray" size="3" mt="2">Open a ticket in a couple of minutes. Coaches see it as soon as it's paid.</Text>
            </div>
            <Flex gap="3">
              <Button asChild size="4"><Link to="/order">Get coached</Link></Button>
              <Button asChild size="4" variant="soft" color="gray"><Link to="/signup">Become a coach</Link></Button>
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

function ServiceGroup({ title, services }: { title: string; services: BoostService[] }) {
  return (
    <div className="mb-10">
      <Text as="div" size="2" weight="bold" mb="4" className="uppercase tracking-wider text-white/70">{title}</Text>
      <Grid columns={{ initial: "1", sm: "2", lg: "3" }} gap="5">
        {services.map((s) => <ServiceCard key={s.id} service={s} />)}
      </Grid>
    </div>
  );
}
