import { Link } from "react-router";
import { LegalPage, LegalSection } from "../components/LegalPage";
import { business } from "../legal/business";

export default function Terms() {
  const b = business;
  return (
    <LegalPage eyebrow="Legal" title="Terms of use"
      intro={<>The rules for using ConquestCoaching. By creating an account or paying for a ticket you agree to them.</>}>
      <LegalSection title="1. Who can use the site">
        <p>
          You must be at least 18, or the age of majority where you live, to create an account or pay for coaching. You
          must give accurate details and keep your password to yourself. You're responsible for what happens under your
          account.
        </p>
        <p>
          <strong>Live coaching is for North American (NA) accounts only.</strong> For now, sessions where a coach plays
          with you (hourly coaching, and custom coaching that includes playing together) are only available for World of
          Warcraft accounts in the North American (NA) region. By paying for one, you confirm that yours is an NA
          account. If it isn't, we can't provide the sessions: we'll cancel the ticket and refund any part we haven't
          delivered. VOD reviews booked on their own are open to every region.
        </p>
        <p>
          <strong>Matchmaking is for North American (NA) accounts only</strong> too. By subscribing, you confirm that yours is
          an NA account.
        </p>
      </LegalSection>

      <LegalSection title="2. What we provide">
        <p>
          ConquestCoaching connects players with approved coaches for World of Warcraft arena: live coaching by the hour,
          where your coach (two coaches in 3v3) plays alongside you, and live reviews of your recorded games. We also sell Matchmaking, a monthly
          subscription for finding partners. We don't promise a rating, title or reward. What each ticket includes, its price, and how cancellations and refunds
          work are set out in our <Link to="/policy">service policy</Link>, which forms part of these terms. When you
          pay for a ticket, the ticket and the service policy are the agreement between you and us.
        </p>
      </LegalSection>

      <LegalSection title="3. Payments">
        <p>
          Prices are shown before you pay and are charged in US dollars (USD) through Stripe or, where we offer it, PayPal (which also runs Venmo
          payments). They handle your payment details over an encrypted connection and are certified to the card industry's security standard (PCI DSS). We don't
          see or store your full card details. Matchmaking renews monthly until you cancel, and a month you've paid for isn't refundable. Refunds follow the <Link to="/policy#refunds">service policy</Link> and go back to the card, bank account, PayPal or Venmo account you paid with.
        </p>
      </LegalSection>

      <LegalSection id="game-accounts" title="4. Game accounts">
        <p>
          ConquestCoaching is independent and isn't affiliated with, endorsed by or sponsored by Blizzard Entertainment.
          Blizzard sets and enforces its own rules for World of Warcraft accounts. You're responsible for reading and
          following them, and we don't control and can't predict the decisions Blizzard makes about an account.
        </p>
        <p>
          You play on your own account in every session. Our coaches never log in to it, and you must not give your login
          to them or to anyone who says they're from ConquestCoaching. See
          also <Link to="/policy#account-safety">Independent coaching & account safety</Link>.
        </p>
      </LegalSection>

      <LegalSection title="5. How to behave">
        <ul>
          <li>Be respectful to coaches, customers and staff, in tickets, messages and Discord.</li>
          <li>Don't harass anyone, post anything illegal, or try to get round payment.</li>
          <li>Coaches and advertisers also follow the rules we give them when we approve their role.</li>
        </ul>
        <p>We may suspend or close accounts that break these rules. Paid, unfinished tickets are then handled under the service policy.</p>
      </LegalSection>

      <LegalSection title="6. Reviews and messages">
        <p>
          Reviews must be honest and about your own ticket. By posting one, you let us show it on the site with your
          name, the service and your coach. We may hide reviews or messages that break these rules.
        </p>
      </LegalSection>

      <LegalSection title="7. Liability">
        <p>
          We provide coaching with reasonable skill and care. Beyond what the service policy promises, and as far as the
          law allows, we aren't liable for indirect losses, or for anything a game publisher does to your account. Our
          total liability for a ticket is limited to what you paid for it. Nothing here limits rights you have by law as a
          consumer.
        </p>
      </LegalSection>

      <LegalSection title="8. Changes and the law">
        <p>
          We may update these terms; the date at the top shows when. Changes don't affect tickets already paid for. These
          terms are governed by the laws of {b.jurisdiction}.
        </p>
      </LegalSection>

      <LegalSection title="9. Contact">
        <p>{b.legalName}, {b.location}.</p>
        <p>Questions about these terms: <a href={`mailto:${b.contactEmail}`}>{b.contactEmail}</a>.</p>
      </LegalSection>
    </LegalPage>
  );
}
