import type { ReactNode } from "react";
import { Link } from "react-router";
import { Callout, Flex, Text } from "@radix-ui/themes";
import PageHeader from "../components/PageHeader";
import { business } from "../legal/business";

// keep in step with ServicePolicy.Version on the server; change both whenever this text changes
export const POLICY_VERSION = "2026-12-28";
const updated = "December 28, 2026";

const contents = [
  { id: "customer-first", title: "Customer first" },
  { id: "agreement", title: "A binding agreement" },
  { id: "delivery", title: "How sessions are delivered" },
  { id: "quality", title: "Quality of service" },
  { id: "respect", title: "Respect and feedback" },
  { id: "discounts", title: "Discounts for customers" },
  { id: "refunds", title: "Cancellation and refunds" },
  { id: "your-part", title: "What we ask of you" },
  { id: "account-safety", title: "Independent coaching & account safety" },
];

export default function Policy() {
  return (
    <div className="max-w-3xl">
      <PageHeader eyebrow="Service policy" title="Our promise to you"
        subtitle={<>How ConquestCoaching works, what you can expect from us, and what we agree to when you pay.<span className="block mt-2 text-sm">Last updated {updated}.</span></>} />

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
            and no price changes afterwards. You can message an admin on your ticket, or email us, at any time, and in live
            coaching you always play your own character alongside your coach.
          </p>
          <p>
            If something isn't right, tell us on your ticket. We'd rather fix a problem early than have you leave unhappy.
          </p>
          <p>
            Custom tickets don't have messages. For those, email <a href={`mailto:${business.contactEmail}`}>{business.contactEmail}</a>{" "}
            wherever this policy says to tell us or message us on your ticket.
          </p>
        </Section>

        <Section id="agreement" n={2} title="A binding agreement">
          <p>
            When you pay for a ticket, it becomes a binding agreement between you and ConquestCoaching under this policy.
            The ticket sets out exactly what was agreed:
          </p>
          <ul>
            <li>the coaching service, such as 2v2 or 3v3 hourly coaching, a VOD review, or the custom coaching described on it;</li>
            <li>the number of hours or sessions included;</li>
            <li>the total price you paid, in US dollars (USD), which won't change.</li>
          </ul>
          <p>
            <strong>Live coaching is for North American (NA) accounts only:</strong> for now, sessions where a coach
            plays with you (hourly coaching, and custom coaching that includes playing together) are only available for
            World of Warcraft accounts in the North American (NA) region. By paying for one, you confirm that yours is an
            NA account. VOD reviews booked on their own are open to every region.
          </p>
          <p>
            <strong>Matchmaking is for North American (NA) accounts only</strong> as well, including its monthly VOD review. By
            subscribing, you confirm that yours is an NA account.
          </p>
          <p>What we sell:</p>
          <ul>
            <li>
              <strong>Hourly coaching:</strong> live 2v2 or 3v3 sessions. You play your own character and your coach
              plays in your group with you, calling plays and explaining decisions as you go. In 3v3, two coaches play with you.
            </li>
            <li>
              <strong>VOD review:</strong> a one-on-one call with a coach, going through your recorded games.
            </li>
            <li>
              <strong>Custom coaching:</strong> coaching our staff agree with you and put on a ticket, with its own
              description and price. You see both before you pay.
            </li>
            <li>
              <strong>Matchmaking:</strong> a monthly subscription. Staff introduce you to partners at your level and
              help set up sessions, and each month you get one live VOD review: a Discord call where a pro goes through your
              recorded games with you.
            </li>
          </ul>
          <p>
            You pay for coaching time and teaching. <strong>We don't promise a rating, title or reward:</strong> results
            depend on your own play and the games you get. Our coaches never log in to your account.
          </p>
          <p>Tickets bought before this policy keep the terms you accepted when you paid.</p>
          <p>
            We're bound to deliver the coaching set out on your ticket. You're bound by the points under{" "}
            <a href="#your-part">What we ask of you</a>. Before you pay, you tick two boxes: one accepting this
            policy, and one accepting its <a href="#refunds">cancellation and refund</a> terms. We record the date and the
            version you accepted.
          </p>
        </Section>

        <Section id="delivery" n={3} title="How sessions are delivered">
          <p>
            Everything is delivered online; nothing is shipped. You sign a short coaching agreement on the payment page.
            Once you've paid and an admin approves a coach for your ticket, we set up a private Discord group with you and your coach (two coaches in 3v3), and you agree on times there or,
            except on custom tickets, in the messages on your ticket. Start times depend on coach availability.
          </p>
          <p>
            Your coach logs every session on your ticket: the date and time, how long it was, what it covered, and proof
            that it took place. The proof is links to screenshots on Imgur: one of the Discord call showing its length, and
            one of the last game's win or loss, which is optional for VOD reviews and custom tickets. Sessions logged
            before December 28, 2026 may have other proof, such as a recording link or the Discord record. We ask you to
            confirm each session, or tell us if something isn't right. We keep these records in case a payment is ever
            questioned.
          </p>
        </Section>

        <Section id="quality" n={4} title="Quality of service">
          <p>
            We offer the highest quality coaching we can. Every coach is approved by our admins before they can take a
            ticket, and our lead coaches have played at an elite level for years. We keep
            refining how we teach.
          </p>
        </Section>

        <Section id="respect" n={5} title="Respect and feedback">
          <p>
            Coaching is about more than the rating. We make sure our coaches are respectful throughout your service:
            patient, polite and professional with you and your teammates, win or lose.
          </p>
          <p>
            Coaches are also expected to give insightful feedback: why a game was won or lost, what to change in your
            positioning, cooldowns and decisions, and what to practise next. Ask them anything.
          </p>
          <p>
            If a coach falls short of this, or just isn't the right fit, tell us on your ticket. An admin will move your
            ticket to another coach as soon as one is available. Sessions you've already had still count, and the time you
            haven't used stays yours.
          </p>
        </Section>

        <Section id="discounts" n={6} title="Discounts for customers">
          <p>
            Customers who come back are rewarded. Once you've paid for a ticket you opened from your own account,
            and it wasn't cancelled, every ticket you open after that while signed in gets a returning-customer discount. It's taken off automatically: you'll see it in the order
            summary before you pay, and on your ticket afterwards. It doesn't apply to custom-priced tickets, tickets an
            advertiser opens for you, or the Matchmaking subscription.
          </p>
        </Section>

        <Section id="refunds" n={7} title="Cancellation and refunds">
          <ul>
            <li><strong>Before your coaching starts:</strong> cancel before the first session for a full refund.</li>
            <li><strong>After your first session:</strong> cancel any time for a prorated refund of the hours or sessions you
              haven't used.</li>
            <li>
              <strong>Sessions already delivered</strong> aren't refundable, unless one wasn't delivered as described. If
              that happens, tell us on your ticket page.
            </li>
            <li>
              <strong>Custom-priced tickets</strong> follow the same rules: a full refund before the first session, and
              after that a refund for the part we haven't delivered.
            </li>
            <li>
              <strong>Accounts outside North America (NA)</strong> aren't eligible for live coaching. If you pay for it by
              mistake, we cancel the ticket and refund any part we haven't delivered.
            </li>
            <li>
              <strong>Matchmaking</strong> renews every month, in US dollars (USD), at the price you subscribed at, until
              you cancel. Cancel any time on the Matchmaking page: you won't be charged again, and you keep access until
              the month you've paid for ends. A month you've paid for isn't refundable, including when you cancel partway
              through it.
            </li>
          </ul>
          <p>
            To cancel or ask for a refund, use the refund request on your ticket page, or email{" "}
            <a href={`mailto:${business.contactEmail}`}>{business.contactEmail}</a>. Approved refunds go back to
            your original payment method through Stripe.
          </p>
        </Section>

        <Section id="your-part" n={8} title="What we ask of you">
          <ul>
            <li>Only order live coaching or Matchmaking for a North American (NA) World of Warcraft account.</li>
            <li>Give us a Discord ID we can reach you on and a link to the character you'll be playing.</li>
            <li>Turn up for the sessions you arrange with your coach, or let them know in good time if you need to
              reschedule.</li>
            <li>Treat your coach with the same respect we expect them to show you.</li>
            <li>
              Always play on your own account. Never share your login credentials or password with anyone, including
              coaches, our staff, or anyone who says they're from ConquestCoaching.
            </li>
          </ul>
        </Section>

        <Section id="account-safety" n={9} title="Independent coaching & account safety">
          <p>
            ConquestCoaching provides independent gameplay coaching, live instruction, and strategy mentorship. Hourly 2v2
            sessions and VOD reviews are 1-on-1 with a coach; hourly 3v3 sessions have two coaches playing with you. We are not affiliated with, endorsed by, or sponsored by Blizzard Entertainment, and all game trademarks belong to
            their respective owners.
          </p>
          <p>
            <strong>No Account Sharing:</strong> Clients always play on their own accounts. Our coaches will never ask for
            your login credentials, passwords, or account access.
          </p>
          <p>
            <strong>No Guaranteed Outcomes:</strong> Coaching is an educational service. While our coaches work to help you
            improve your gameplay and decision-making, in-game ratings and match outcomes depend on your own performance and
            are not guaranteed.
          </p>
        </Section>
      </Flex>

      <Callout.Root mt="8" variant="surface">
        <Callout.Text>
          ConquestCoaching is based in the {business.location}. Questions about this policy? Email{" "}
          <a href={`mailto:${business.contactEmail}`} className="underline">{business.contactEmail}</a>. See also our <Link to="/terms" className="underline">terms of use</Link> and{" "}
          <Link to="/privacy" className="underline">privacy policy</Link>.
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
