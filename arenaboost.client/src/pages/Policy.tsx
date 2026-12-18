import { useEffect, type ReactNode } from "react";
import { Link, useLocation } from "react-router";
import { Callout, Flex, Text } from "@radix-ui/themes";
import PageHeader from "../components/PageHeader";

// keep in step with ServicePolicy.Version on the server; change both whenever this text changes
export const POLICY_VERSION = "2026-12-17.2";
const updated = "December 17, 2026";

const contents = [
  { id: "customer-first", title: "Customer first" },
  { id: "agreement", title: "A binding agreement" },
  { id: "quality", title: "Quality of service" },
  { id: "respect", title: "Respect and feedback" },
  { id: "discounts", title: "Discounts for customers" },
  { id: "refunds", title: "Cancellations and refunds" },
  { id: "your-part", title: "What we ask of you" },
  { id: "risks", title: "Know the risks" },
];

export default function Policy() {
  const { hash } = useLocation();
  // links like /policy#risks from other pages don't scroll on their own in a client-side route
  useEffect(() => {
    if (hash) document.getElementById(hash.slice(1))?.scrollIntoView();
  }, [hash]);

  return (
    <div className="max-w-3xl">
      <PageHeader eyebrow="Service policy" title="Our promise to you"
        subtitle={<>How ConquestCoaching works, what you can expect from us, and what we agree to when you pay.<span className="block mt-2 text-sm">Last updated {updated}.</span></>} />

      <Callout.Root color="amber" variant="surface" mb="5">
        <Callout.Text>
          Paying for help with a game account carries a risk of action by Blizzard, including a ban.{" "}
          <a href="#risks" className="underline">Read about the risks</a> before you buy.
        </Callout.Text>
      </Callout.Root>

      <nav className="panel p-5 mb-8">
        <Text as="div" size="1" weight="bold" mb="2" className="uppercase tracking-wider text-white/60">On this page</Text>
        <ol className="grid gap-1 sm:grid-cols-2 text-sm">
          {contents.map((c, i) => (
            <li key={c.id}>
              <a href={`#${c.id}`} className="text-white/70 hover:text-white">{i + 1}. {c.title}</a>
            </li>
          ))}
        </ol>
      </nav>

      <Flex direction="column" gap="8">
        <Section id="customer-first" n={1} title="Customer first">
          <p>
            Every decision we make starts with the customer. You see the full price before you pay, with no hidden fees
            and no price changes afterwards. You can message an admin on your ticket at any time, and you choose how
            your coaching works: play alongside your coach on your own character, or choose account sharing.
          </p>
          <p>
            If something isn't right, tell us on your ticket. We'd rather fix a problem early than have you leave unhappy.
          </p>
        </Section>

        <Section id="agreement" n={2} title="A binding agreement">
          <p>
            When you pay for a ticket, it becomes a binding agreement between you and ConquestCoaching under this policy.
            The ticket sets out exactly what was agreed:
          </p>
          <ul>
            <li>the service, such as 2v2 Hourly, 3v3 Guaranteed rating, Road to Gladiator or a VOD review;</li>
            <li>the number of hours, your starting and target rating, or the title you're going for;</li>
            <li>the time guarantee, if your climb has one;</li>
            <li>the price you paid, which won't change.</li>
          </ul>
          <p>
            Guaranteed rating is priced by the rating you gain. The ladder is split into brackets (such as 1400–1600
            and 1600–1800), each with its own price, and higher brackets cost more. Your climb starts and ends on a
            bracket's edge, and its price is the total of the brackets in between. You see it before you pay.
          </p>
          <p>
            Some 3v3 climbs that start from 0 come with a <strong>time guarantee</strong>: we reach your target within
            the hours of play shown on your ticket, or you get a <a href="#refunds">full refund</a>. You see the hours
            before you pay. They count the play time your coach logs on your ticket, not the days in between.
          </p>
          <p>
            We're bound to deliver what the ticket says. You're bound by the points under{" "}
            <a href="#your-part">What we ask of you</a>. Before you pay, you confirm that you've read and accepted this
            policy, and we record the date and the version you accepted on your ticket.
          </p>
        </Section>

        <Section id="quality" n={3} title="Quality of service">
          <p>
            We offer the highest quality coaching we can. Every coach is approved by our admins before they can take a
            ticket, and our lead coaches have played at an elite level for years. We keep refining how we work so that
            you get started sooner and reach your goal faster, without cutting corners.
          </p>
        </Section>

        <Section id="respect" n={4} title="Respect and feedback">
          <p>
            Coaching is about more than the rating. We make sure our coaches are respectful throughout your service:
            patient, polite and professional with you and your teammates, win or lose.
          </p>
          <p>
            Coaches are also expected to give insightful feedback: why a game was won or lost, what to change in your
            positioning, cooldowns and decisions, and what to practise next. Ask them anything; you should finish your
            ticket a better player, not only a higher-rated one.
          </p>
          <p>If a coach falls short of this, tell us on your ticket and we'll put it right.</p>
        </Section>

        <Section id="discounts" n={5} title="Discounts for customers">
          <p>
            Customers who come back are rewarded. Once you've paid for a ticket, every ticket you open after that while
            signed in gets a returning-customer discount. It's taken off automatically: you'll see it in the order
            summary before you pay, and on your ticket afterwards.
          </p>
        </Section>

        <Section id="refunds" n={6} title="Cancellations and refunds">
          <ul>
            <li><strong>Before your coaching starts:</strong> cancel for a full refund.</li>
            <li><strong>Hourly tickets and VOD reviews:</strong> hours you haven't used yet are refunded.</li>
            <li>
              <strong>Time guarantee:</strong> if your ticket has one and we don't reach your target within its hours of
              play, you get a full refund.
            </li>
            <li>
              <strong>Guaranteed rating:</strong> if we can't reach your target, we refund the brackets we didn't
              complete, at the prices when you ordered. A bracket we've started but not finished is refunded for the
              share of it we didn't reach.
            </li>
          </ul>
          <p>
            Ask for a cancellation or refund by messaging us on your ticket. Refunds go back to the card you paid with,
            through Stripe.
          </p>
        </Section>

        <Section id="your-part" n={7} title="What we ask of you">
          <ul>
            <li>Give us a Discord ID we can reach you on and a link to the right character.</li>
            <li>Turn up for the sessions you arrange with your coach, or let them know in good time if you can't.</li>
            <li>Treat your coach with the same respect we expect them to show you.</li>
            <li>
              If you choose account sharing, you'll need to buy a new World of Warcraft game account on your Battle.net
              account for the service. We require this to keep the service secure. Our coaches only connect through a
              verified VPN service that only our coaches use, to protect your account and lower the risk of a ban. Give
              your login only to your coach in your private Discord group, and change your password once your service is
              finished. Never give it to anyone else, even if they say they're from ConquestCoaching.
            </li>
          </ul>
        </Section>

        <Section id="risks" n={8} title="Know the risks">
          <p>
            We believe you should know the risks before you choose to work with us, so here they are plainly.
          </p>
          <p>
            Blizzard's terms don't allow buying in-game progress with real money, known as real-money trading (RMT).
            Blizzard can act against accounts involved in it, and that action can include a <strong>suspension or a
            permanent ban</strong>. Paying for a rating or for play sessions can fall under this, whoever provides it.
          </p>
          <p>
            You can play alongside your coach on your own character, or choose account sharing, where your coach plays on
            your account. <strong>Account sharing is a risk:</strong> logins from someone else are one of the most common
            reasons accounts get flagged. If you choose it, our coaches connect through VPN services to keep your account
            as safe as possible. That lowers the risk, but doesn't remove it.
          </p>
          <p>
            <strong>No client has been recorded as banned from using our services.</strong> That is our record to date,
            not a guarantee: we can't control what Blizzard does, and we can't promise that an account
            will never be penalised. Please only buy if you're comfortable with that risk.
          </p>
        </Section>
      </Flex>

      <Callout.Root mt="8" variant="surface">
        <Callout.Text>
          Questions about this policy? Message us on your ticket, or <Link to="/order">open a ticket</Link> and ask.
        </Callout.Text>
      </Callout.Root>
    </div>
  );
}

function Section({ id, n, title, children }: { id: string; n: number; title: string; children: ReactNode }) {
  return (
    <section id={id} className="scroll-mt-24">
      <h2 className="display text-3xl text-white mb-3">
        <span style={{ color: "var(--accent-11)" }}>{String(n).padStart(2, "0")}</span> {title}
      </h2>
      <div className="policy-text">{children}</div>
    </section>
  );
}
