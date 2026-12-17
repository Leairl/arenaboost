import { LegalPage, LegalSection } from "../components/LegalPage";
import { business } from "../legal/business";

export default function Privacy() {
  const b = business;
  return (
    <LegalPage eyebrow="Legal" title="Privacy policy"
      intro={<>What we collect, why, and who sees it. {b.legalName} is responsible for your data on ConquestCoaching.</>}>
      <LegalSection title="What we collect">
        <ul>
          <li><strong>Account:</strong> your email, display name, a securely hashed password (we can't read it), your role and, if you add them, your Discord ID and the advertiser who referred you.</li>
          <li><strong>Tickets:</strong> the service, rating or hours, price, your Discord ID, the link to your character, notes, messages on the ticket, and your review if you leave one.</li>
          <li><strong>Payments:</strong> Stripe handles your card or bank account. We keep the Stripe payment reference, the amount, any refund, and what Stripe tells us about the payment: the cardholder's name and email, the card brand, last four digits and country (or the bank account's last four digits), and whether 3D Secure verified it.</li>
          <li><strong>Coaching agreement and ticket records:</strong> the agreement you sign before your first session (the text, the name you typed, when, your IP address and browser), the sessions your coach logs and whether you confirmed them, and a log of actions on your ticket (such as paying, signing and opening the ticket page) with the time, IP address and browser. We keep these to show the service was ordered and delivered if a payment is disputed.</li>
          <li><strong>Technical:</strong> a sign-in cookie, and server logs that include IP addresses, kept to run and protect the site.</li>
        </ul>
      </LegalSection>

      <LegalSection title="Why we use it">
        <ul>
          <li>To run your tickets: match you with a coach, set up your Discord group, take payment and give refunds.</li>
          <li>To email you about your tickets and account (your coach, confirmations, password resets).</li>
          <li>To pay coaches and advertisers their share, and keep the records the law requires.</li>
          <li>To keep the site secure and stop abuse, including answering chargebacks with the ticket records above.</li>
        </ul>
        <p>We don't sell your data, and we don't use it for advertising.</p>
      </LegalSection>

      <LegalSection title="Who sees it">
        <ul>
          <li><strong>Our admins</strong> see tickets and accounts to run the service.</li>
          <li><strong>Your coach</strong> sees your ticket details, character link and Discord ID once approved for your ticket.</li>
          <li><strong>The advertiser</strong> who referred you or opened your ticket sees that ticket and its messages.</li>
          <li><strong>Stripe</strong> processes payments; if you dispute a payment, we send Stripe (and through it your bank) the agreement and ticket records. <strong>Discord</strong> receives Discord IDs when our bot sets up your ticket's channel. <strong>Our email provider</strong> delivers our emails.</li>
          <li>Anyone you give your ticket's tracking link to can see that ticket, so keep it private.</li>
          <li>Reviews you post are public, with your name.</li>
        </ul>
      </LegalSection>

      <LegalSection title="Cookies">
        <p>We use one cookie, to keep you signed in. It's needed for the site to work, so there's nothing to opt out of. No tracking or advertising cookies.</p>
      </LegalSection>

      <LegalSection title="How long we keep it">
        <p>
          Account details for as long as you have an account. When you delete it (Profile → Delete account), your
          email, name and Discord ID are wiped straight away, and your messages and reviews stay without your name.
          Tickets, payment records, signed agreements and ticket records for as long as the law requires
          for accounting (usually several years), and at least as long as a payment can be disputed. Server logs for a short time unless needed to look into abuse.
        </p>
      </LegalSection>

      <LegalSection title="Your rights">
        <p>
          You can delete your account yourself from your profile. You can also ask to see, correct or delete your data, or object to how we use it, by emailing {b.contactEmail}. We'll
          answer within a month. Some records (like payments) may have to be kept by law. You can also complain to your
          local data protection authority.
        </p>
      </LegalSection>

      <LegalSection title="Changes and contact">
        <p>We'll update this page if anything changes; the date at the top shows when. Questions: {b.contactEmail}.</p>
      </LegalSection>
    </LegalPage>
  );
}
