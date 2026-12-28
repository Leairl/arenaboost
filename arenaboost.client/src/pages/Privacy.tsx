import { LegalPage, LegalSection } from "../components/LegalPage";
import { business } from "../legal/business";

export default function Privacy() {
  const b = business;
  return (
    <LegalPage eyebrow="Legal" title="Privacy policy"
      intro={<>What we collect, why, and who sees it. {b.legalName}, based in {b.location}, is responsible for your data.</>}>
      <LegalSection title="What we collect">
        <ul>
          <li><strong>Account:</strong> your email, display name, a securely hashed password (we can't read it), your role and, if you add them, your Discord ID and the advertiser who referred you.</li>
          <li><strong>Tickets:</strong> the service, rating or hours, price, your Discord ID, the link to your character, notes, messages on the ticket, and your review if you leave one.</li>
          <li><strong>Payments:</strong> Stripe handles your card or bank account. We keep the Stripe payment reference, the amount, any refund, and what Stripe tells us about the payment: the cardholder's name and email, the card brand, last four digits and country (or the bank account's last four digits), and whether 3D Secure verified it. If you pay with PayPal or Venmo, PayPal handles the payment, and we keep its payment reference, the amount, any refund, and the name and email it gives us for the payer. The payment page loads PayPal's own buttons from paypal.com, which can set PayPal's cookies.</li>
          <li><strong>Matchmaking:</strong> if you subscribe, your subscription's status and renewal date and its Stripe references, and what you ask staff for: the bracket, your character, your notes, a link to your game recording for a VOD review, and our reply.</li>
          <li><strong>Coaching agreement and ticket records:</strong> the agreement you sign when you pay (the text, the name you typed, when, your IP address and browser), the sessions your coach logs (date, length, what was covered, and sometimes a link to a screenshot of the completed service; earlier sessions may have a recording link or the Discord record instead) and any problem you report with them, and a log of actions on your ticket (such as paying, signing and opening the ticket page) with the time, IP address and browser. We keep these to show the service was ordered and delivered if a payment is disputed.</li>
          <li><strong>Coach and advertiser applications:</strong> if you apply to work with us, what you tell us (Rank 1 titles, peak rating, characters, experience), your Discord ID, when you accepted our rules, our decision and its note, the Freelance Services contract you sign (the name you typed and when), and who on our staff completed each onboarding step. Coaches' periodic skill tests are recorded with the date, the result and a note.</li>
          <li><strong>Identity check:</strong> to finish onboarding, coaches and advertisers show our staff a government-issued ID and a selfie. The site doesn't store those images: we record only that your identity was checked, when, by whom, and a short note on how.</li>
          <li><strong>Payout accounts:</strong> coaches and advertisers are paid through their own Stripe account. They give Stripe their identity and bank details directly, and we never receive them. We keep the Stripe account's ID, whether Stripe can pay it, and a record of each payout (the ticket, the amount and when it was sent). When an account is created we give Stripe the person's email address.</li>
          <li><strong>Technical:</strong> a sign-in cookie, and server logs that include IP addresses, kept to run and protect the site.</li>
        </ul>
      </LegalSection>

      <LegalSection title="Why we use it">
        <ul>
          <li>To run your tickets: match you with a coach, set up your Discord group, take payment and give refunds.</li>
          <li>To email you about your tickets and account (your coach, confirmations, password resets).</li>
          <li>To run Matchmaking: find you partners, set up sessions and review your recordings.</li>
          <li>To review applications, onboard coaches and advertisers, check who they are, and keep checking coaches' skill, so customers get who they paid for.</li>
          <li>To pay coaches and advertisers their share, and keep the records the law requires.</li>
          <li>To keep the site secure and stop abuse, including answering chargebacks with the ticket records above.</li>
        </ul>
        <p>We don't sell your data, and we don't use it for advertising.</p>
      </LegalSection>

      <LegalSection title="Who sees it">
        <ul>
          <li><strong>Our admins</strong> see tickets, accounts, Matchmaking requests and applications to run the service.</li>
          <li><strong>Your coach</strong> sees your ticket details, character link and Discord ID once approved for your ticket.</li>
          <li><strong>The advertiser</strong> who referred you or opened your ticket sees that ticket and its messages.</li>
          <li><strong>Stripe</strong> processes payments and pays coaches and advertisers; if you dispute a payment, we send Stripe (and through it your bank) the agreement and ticket records. <strong>PayPal</strong> processes PayPal and Venmo payments; if you dispute one, we send PayPal the same records. <strong>Discord</strong> receives Discord IDs when our bot sets up your ticket's channel.</li>
          <li><strong>Imgur</strong> hosts the session screenshots your coach uploads. They may show your Discord name and character name to anyone with the link.</li>
          <li><strong>Amazon Web Services</strong> hosts the site and its database in the United States. <strong>Cloudflare</strong> sits in front of the site to deliver it and protect it from attacks, so it handles every request, including your IP address. <strong>Resend</strong> delivers our emails. Each only processes data to provide that service to us.</li>
          <li>Anyone you give your ticket's tracking link to can see that ticket, so keep it private.</li>
          <li>Reviews you post are public, with your name.</li>
        </ul>
      </LegalSection>

      <LegalSection title="Cookies">
        <p>We use one cookie, to keep you signed in. Cloudflare may also set a security cookie to tell people from bots. Both are needed for the site to work, so there's nothing to opt out of. No tracking or advertising cookies.</p>
      </LegalSection>

      <LegalSection title="How long we keep it">
        <p>
          Account details for as long as you have an account. When you delete it (Profile → Delete account), your
          email, name and Discord ID are wiped straight away, and your messages and reviews stay without your name.
          So are the details of your Matchmaking requests and what you wrote in an application; the signed name on a
          contract is replaced, while the dates of decisions, onboarding steps and skill tests are kept.
          Tickets, payment and payout records, signed agreements and ticket records for as long as the law requires
          for accounting (usually several years), and at least as long as a payment can be disputed. Deleting your account doesn't remove session screenshots from Imgur; email us if you want one taken down. Server logs for a short time unless needed to look into abuse.
        </p>
        <p>We keep backups of the database for up to 14 days, so deleted data is gone from them within two weeks.</p>
      </LegalSection>

      <LegalSection title="Your rights">
        <p>
          You can delete your account yourself from your profile. You can also ask to see, correct or delete your data, or object to how we use it, by emailing {b.contactEmail}. We'll
          answer within a month. Some records (like payments) may have to be kept by law. You can also complain to your
          local data protection authority.
        </p>
      </LegalSection>

      <LegalSection title="Changes and contact">
        <p>We'll update this page if anything changes; the date at the top shows when.</p>
        <p>Questions: <a href={`mailto:${b.contactEmail}`}>{b.contactEmail}</a></p>
      </LegalSection>
    </LegalPage>
  );
}
