import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router";
import { Button, Callout, Container, Flex, Grid, Text } from "@radix-ui/themes";
import type { BoostService } from "../clients/ArenaBoost";
import { catalogClient, errorMessage } from "../api";
import ServiceCard from "../components/ServiceCard";

// things the site actually does; no invented review counts or stats
const trust = [
  { title: "Secure checkout", text: "Card payments through Stripe. We never see your card." },
  { title: "No account sharing", text: "We never ask for your password. You play your own character." },
  { title: "Approved boosters", text: "Every booster is approved by our admins before they take a ticket." },
  { title: "Private Discord group", text: "You, your booster and an admin in one chat for the whole boost." },
];

const steps = [
  { title: "Pick a service", text: "Hourly play or a guaranteed rating, in 2v2 or 3v3. Add your Discord ID and a link to your character." },
  { title: "Pay securely", text: "Checkout runs on Stripe. Your ticket opens for boosters the moment it's paid." },
  { title: "Get matched", text: "Boosters request your ticket and an admin approves the right one for it." },
  { title: "Climb together", text: "We set up a private Discord group with you and your booster, and you start playing." },
];

const faqs = [
  { q: "Do I have to share my account?", a: "No. Every boost is played with you on your own character. We never ask for your password, and you should never give it to anyone." },
  { q: "What's the difference between hourly and guaranteed?", a: "Hourly buys play time with a booster at a rate per hour; the rating range is a recommendation. Guaranteed rating is priced per point, and we play until you reach your target." },
  { q: "How do I talk to my booster?", a: "Once an admin approves a booster for your ticket, they set up a private Discord group with you, the booster and the admin. You can also message us on the ticket page at any time." },
  { q: "When does my boost start?", a: "Your ticket opens to boosters as soon as it's paid. Start times depend on booster availability; your ticket page shows where things are." },
  { q: "Can I check on my order without an account?", a: "Yes. Every ticket has a private tracking link. Anyone with the link can see the ticket and message on it, so keep it to yourself." },
];

export default function Home() {
  const [services, setServices] = useState<BoostService[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    catalogClient.getServices().then(setServices).catch((e) => setError(errorMessage(e)));
  }, []);

  const hourly = services?.filter((s) => s.kind === "Hourly") ?? [];
  const guaranteed = services?.filter((s) => s.kind !== "Hourly") ?? [];

  return (
    <>
      <section className="hero-bg border-b border-white/10">
        <Container size="4" px="4" className="relative">
          <div className="py-20 md:py-28 max-w-3xl">
            <div className="eyebrow mb-4">World of Warcraft arena boosting</div>
            <h1 className="display text-6xl md:text-8xl text-white">
              Climb the <span style={{ color: "var(--accent-11)" }}>arena</span> ladder
            </h1>
            <Text as="p" size="4" color="gray" mt="5" className="max-w-xl">
              Play 2v2 and 3v3 with approved boosters, by the hour or with a guaranteed rating. Pay securely and keep your
              account to yourself.
            </Text>
            <Flex gap="3" mt="7" wrap="wrap">
              <Button asChild size="4"><a href="#services">See services</a></Button>
              <Button asChild size="4" variant="soft" color="gray"><Link to="/track">Track a ticket</Link></Button>
            </Flex>
          </div>
        </Container>
      </section>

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
          <SectionTitle eyebrow="Services" title="Choose your boost">
            Two ways to climb. Pay for time with a booster, or pay per point for a guaranteed rating.
          </SectionTitle>
          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          {!services && !error && <Text color="gray">Loading services…</Text>}
          {services?.length === 0 && <Text color="gray">No services are available right now.</Text>}
          {guaranteed.length > 0 && <ServiceGroup title="Guaranteed rating" services={guaranteed} />}
          {hourly.length > 0 && <ServiceGroup title="Hourly" services={hourly} />}
        </Container>
      </section>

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
              <Text as="p" color="gray" size="3" mt="2">Open a ticket in a couple of minutes. Boosters see it as soon as it's paid.</Text>
            </div>
            <Flex gap="3">
              <Button asChild size="4"><Link to="/order">Get boosted</Link></Button>
              <Button asChild size="4" variant="soft" color="gray"><Link to="/signup">Become a booster</Link></Button>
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
