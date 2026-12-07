import { Link } from "react-router";
import { LegalPage, LegalSection } from "../components/LegalPage";
import { business } from "../legal/business";

export default function Terms() {
  const b = business;
  return (
    <LegalPage eyebrow="Legal" title="Terms of use"
      intro={<>The rules for using ConquestCoaching, run by {b.legalName}. By creating an account or paying for a ticket you agree to them.</>}>
      <LegalSection title="1. Who can use the site">
        <p>
          You must be at least 18, or the age of majority where you live, to create an account or pay for coaching. You
          must give accurate details and keep your password to yourself. You're responsible for what happens under your
          account.
        </p>
      </LegalSection>

      <LegalSection title="2. What we provide">
        <p>
          ConquestCoaching connects players with approved coaches for World of Warcraft arena play, by the hour or for a
          guaranteed rating. What each ticket includes, its price, how cancellations and refunds work, and the risks
          involved are set out in our <Link to="/policy">service policy</Link>, which forms part of these terms. When you
          pay for a ticket, the ticket and the service policy are the agreement between you and us.
        </p>
      </LegalSection>

      <LegalSection title="3. Payments">
        <p>
          Prices are shown before you pay and are charged in US dollars through Stripe. We don't see or store your card
          details. Refunds follow the <Link to="/policy#refunds">service policy</Link> and go back to the card you paid with.
        </p>
      </LegalSection>

      <LegalSection title="4. Game accounts and risk">
        <p>
          ConquestCoaching isn't affiliated with or endorsed by Blizzard Entertainment. Buying third-party services for a
          game can break the game's terms, and Blizzard may act against an account, up to a ban. You choose to use the
          service knowing this; read <Link to="/policy#risks">Know the risks</Link> first. Account sharing is optional:
          if you choose it, you accept the extra risk that comes with it, give your login only to your coach, and should
          change your password once the service is finished.
        </p>
      </LegalSection>

      <LegalSection title="5. How to behave">
        <ul>
          <li>Be respectful to coaches, customers and staff, in tickets, messages and Discord.</li>
          <li>Don't harass anyone, post anything illegal, or try to get round payment.</li>
          <li>Don't try to break, overload or get unauthorised access to the site.</li>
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
        <p>Questions about these terms: {b.contactEmail}, or message us on any ticket.</p>
      </LegalSection>
    </LegalPage>
  );
}
