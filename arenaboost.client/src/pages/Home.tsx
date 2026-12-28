import { useEffect, useState } from "react";
import { Link } from "react-router";
import { Callout, Container, Text } from "@radix-ui/themes";
import type { BoostService, ReviewSummaryDto } from "../clients/ArenaBoost";
import { catalogClient, errorMessage, reviewClient } from "../api";
import ServicePlans from "../components/ServicePlans";
import ReviewShowcase from "../components/ReviewShowcase";
import { useMatchmakingPrice } from "../matchmaking";
import ArenaHero from "../components/ArenaHero";
import MeetTheElite from "../components/MeetTheElite";
import { business } from "../legal/business";
import "./home.css";

const steps = [
  { title: "Pick a service", text: "Live coaching or a VOD review." },
  { title: "Pay securely", text: "Sign the coaching agreement and check out securely online." },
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
      <ArenaHero />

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
        <section id="reviews" className="section scroll-mt-16">
          <Container size="4" px="4">
            <SectionTitle eyebrow="Reviews" title="What our customers say" />
            <ReviewShowcase summary={reviews} />
          </Container>
        </section>
      )}

      <section className="hp hp-how">
        <div className="hp-wrap">
          <p className="hp-eye">How it works</p>
          <h2>Four simple steps</h2>
          <ol className="hp-steps">
            {steps.map((s, i) => (
              <li key={s.title}>
                <span className="hp-num">{String(i + 1).padStart(2, "0")}</span>
                <h3>{s.title}</h3>
                <p>{s.text}</p>
              </li>
            ))}
          </ol>
        </div>
      </section>

      <section className="hp hp-faq">
        <div className="hp-wrap hp-faqgrid">
          <div>
            <p className="hp-eye">FAQ</p>
            <h2>Questions, answered</h2>
            <p className="hp-help">Something else on your mind? Write to us.</p>
            <a className="hp-mail" href={`mailto:${business.contactEmail}`}>{business.contactEmail}</a>
          </div>
          <div className="hp-rows">
            {faqs.map((f, i) => (
              <details key={f.q} open={i === 0}>
                <summary>{f.q}<i aria-hidden="true" /></summary>
                <p>{f.a}</p>
              </details>
            ))}
          </div>
        </div>
      </section>

      <section className="hp hp-end">
        <div className="hp-wrap">
          <div className="hp-panel">
            <div className="hp-art" aria-hidden="true" />
            <div className="hp-endcopy">
              <h2>Ready to play with a coach?</h2>
              <p>Live 2v2 and 3v3 on NA. VOD reviews in every region.</p>
              <div className="hp-cta">
                <Link className="hp-btn hp-gold" to="/order">Get coached</Link>
                <Link className="hp-btn hp-ghost" to="/apply/coach">Become a coach</Link>
              </div>
            </div>
          </div>
        </div>
      </section>
    </>
  );
}

function SectionTitle({ eyebrow, title }: { eyebrow: string; title: string }) {
  return (
    <div className="mb-10">
      <div className="eyebrow mb-2">{eyebrow}</div>
      <h2 className="display text-4xl md:text-5xl text-white">{title}</h2>
    </div>
  );
}

