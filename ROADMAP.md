# Roadmap

Work queued for Claude. `/roadmap` (or "continue") runs the unchecked items under **Next**, top to bottom.

## Next

## Ideas
Not queued. Move an item into Next to have it done.

- [ ] Replace the sample services seeded in `AppDbContext` with the real catalog
- [ ] Decide how guaranteed-rating prices adjust for rating inflation (open question from the buyer role)
- [ ] Discord bot that creates the customer + booster group chat when an admin approves a booster (today admins make it by hand)
- [ ] Refund through Stripe when an admin cancels a paid ticket (today: refund in the Stripe dashboard)
- [ ] Let boosters mark their job finished so admins only confirm it
- [ ] Email or Discord notifications: new ticket messages, booster approved, role request decided
- [ ] Email confirmation and password reset for accounts
- [ ] Real artwork for service cards and the hero (screenshots or commissioned art you own the rights to)
- [ ] Policy pages linked from the footer: terms, refund policy, privacy
- [ ] A site cut on each ticket (today the booster gets everything after the advertiser's share)

## Done
- [x] i want the ui to look a bit more professional, here are some examples that have solid UI as a site: — 2026-12-06: new look inspired by their layouts (own branding): sticky blurred header with "Get boosted" CTA and mobile menu, shield logo + favicon, Inter/Barlow Condensed fonts, hero with glow and grid, trust strip (real features only, no invented review counts), service cards with bracket art and prices, how-it-works steps, FAQ, closing CTA, full footer with Blizzard trademark disclaimer; split sign-in/sign-up, page headers on inner pages, order form with a sticky price summary. Typechecks and builds; not viewed in a browser here.
  - https://www.skill-capped.com/wowarticles/
  - https://blazingboost.com/
- [x] each user that logins in should establish a certain role and each role should have permissions depending on the role they are given (similar to IAM roles in AWS). — 2026-12-06: Buyer/Booster/Advertiser/Admin roles holding permissions (Admin → Roles grid edits them, like IAM); tickets need Discord ID + character link; hourly and guaranteed 2v2/3v3 services (Solo Shuffle off, no Blitz); advertiser referral link, tickets for off-site customers, ticket messages, 10% cut; booster board → request → admin approves → admin marks Discord group set up; earnings per ticket and totals for each role. Assumptions: one role per account, Booster/Advertiser asked for at sign-up and approved by an admin; booster gets the price minus the advertiser cut, the site keeps nothing; Discord groups are made by hand. Verified end to end through the API; pages typecheck and build but were not opened in a browser.
  - advertiser role should have the ability to:
    - communicate with the customer from the ticketing system
    - identify the amount that they earned and if the customer doesn't want to file on the site the advertiser can fulfill the request by making a ticket for that customer
    - provides the earning amount per ticket, advertiser receives 10% cut 
  - buyer:
    - should be able to see all the potential services (hourly 2v2/3v3 not doing blitz rn- recommended / guaranteed rating requirement - guaranteed varies based on inflation so not sure how to do that yet)
    - in the ticket it must require you to place your discord id as well, and a link of your character you want boosted
  - booster:
    - sees available tickets open made by customers and earnings
    - can request a ticket that is available
    - requires permission from an admin in order to progress
    - once permission is granted by admin they will be set up in a discord group chat by the admins with the client
  - admin:
    - can manage all roles, can add or remove roles from account ids
    - can see all earnings from each ticket, all the tickets posted
- [x] sign-in / sign-up page which is already established in the ideas. follow that design — 2026-12-06: /signin and /signup (Identity + cookie session); admin area at /admin with Orders (view, change status) and Services (add, edit, take off sale). First admin = the account with the email in `Admin__Email`.
- [x] for payments, can do a stripe model — 2026-12-06: Stripe Checkout; orders start AwaitingPayment and open once paid (webhook + check on return). Verified with a signed test webhook; real checkout needs test keys in `.env` (see README → Payments).
