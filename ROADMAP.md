# Roadmap

Work queued for Claude. `/roadmap` (or "continue") runs the unchecked items under **Next**, top to bottom.

## Next

## Ideas
Not queued. Move an item into Next to have it done.

- [ ] Replace the sample services seeded in `AppDbContext` with the real catalog
- [ ] Decide how guaranteed-rating prices adjust for rating inflation (open question from the buyer role)
- [ ] Discord bot that creates the customer + coach group chat when an admin approves a coach (today admins make it by hand)
- [ ] Refund through Stripe when an admin cancels a paid ticket (today: refund in the Stripe dashboard)
- [ ] Let coaches mark their job finished so admins only confirm it
- [ ] Email or Discord notifications: new ticket messages, coach approved, role request decided
- [ ] Email confirmation and password reset for accounts
- [ ] Real artwork for service cards and the hero (screenshots or commissioned art you own the rights to)
- [ ] Terms of use and privacy policy pages (the service policy at /policy covers refunds)
- [ ] A site cut on each ticket (today the coach gets everything after the advertiser's share)

## Done
- [x] stripe format on the ticket needs to be on its own line with a better format — 2026-12-06: admin ticket details: the Stripe payment now has its own "Stripe payment" row — shortened id in a code chip (full id on hover), a Copy button, and "View in Stripe ↗" opening the payment in the dashboard (test-mode link when using sk_test keys). Paid row shows just the date. Verified the links via the admin API.
- [x] allow customers to add reviews — 2026-12-06: customers review a ticket from its tracking page once it's Completed (1–5 stars + comment, one per ticket, works for off-site customers too since it uses the tracking link). Home page "What our customers say" section with the average and latest reviews (hidden until there's one); admins get a Reviews tab to hide/show (new permission admin.reviews). Migration Reviews. Verified: unpaid ticket refused, 6 stars refused, second review refused, admin endpoints 401/403 for others, hiding removes it from the site. Smoke-test review deleted afterwards.
- [x] Make the policy's customer discounts real: let checkout apply a discount (e.g. Stripe promotion codes or a per-customer discount), base the coach/advertiser split on the amount actually paid, and show it on the ticket — 2026-12-06: automatic returning-customer discount: once a signed-in buyer has paid for a ticket, every later ticket they open is 5% off (Discounts:ReturningCustomerPercent in appsettings, 0 turns it off). Shown in the order summary, on the ticket, to admins and on the Stripe line item; earnings split on the discounted price; tickets advertisers open for off-site customers don't get it. Migration ReturningCustomerDiscount (backfills list price). Policy wording updated to match. Verified: 40.00 → paid via signed webhook → next ticket 38.00. Assumption: 5% — change it in appsettings.
- [x] another thing to mention is the transparency of risk as well when choosing to work with us as RMT can get you banned as an example, although we have not had any confirmed bans with clients working with us so far. — 2026-12-06: "Know the risks" section in the service policy (RMT is against Blizzard's terms and can lead to suspension or a ban; we never log in, which helps but doesn't remove the risk; no confirmed bans among our clients so far — our record, not a guarantee), an amber warning at the top of the policy, a "Know the risks before you buy" panel on the home page linking to /policy#risks, a new FAQ entry, and the pay-button checkbox now says the payer accepts the risks. Builds; not viewed in a browser here.
- [x] also mention how with coaching we make sure the boosters are respectful with their service and are willing to provide insightful feedback — 2026-12-06: new "Respect and feedback" section in the service policy (respectful with you and your teammates, explain wins/losses, positioning, cooldowns, what to practise; report a coach who falls short), two promise points under the coach cards on the home page, and "Insightful feedback as you play" on the hourly service cards. Builds.
- [x] list the boosters we have (dopamine / awaken) which are elite boosters for years and have provided many clients with the rewards they have been searching for in pvp.  we make sure the quality is extremely high as we optimize our service and expedite the process. — 2026-12-06: "Meet the elite" section on the home page (after services) with cards for Dopamine and Awaken — initial avatars and the description you gave, no invented ratings or titles; named in the policy's quality section too. Says "coach" per the earlier rename. Real photos/bios can replace the placeholders. Builds; not viewed in a browser here.
- [x] make sure we have a policy for our boosting services, which showcase binding contracts and customer-first mindsets — 2026-12-06: new /policy page (customer first, binding agreement, quality, discounts, refunds, what we ask of you), linked in the footer and from both pay buttons. Paying now needs a "I accept the service policy" checkbox; the server refuses checkout without it and records the policy version + time on the ticket (shown to the customer and admins; migration ServicePolicyAcceptance). Assumptions: refund rules drafted (full refund before coaching starts, unused hours, unreached rating points) — have them reviewed; discounts are promised in general terms only since checkout can't apply one yet (follow-up in Next). Verified checkout 400 without acceptance, acceptance recorded with it.
  - customer discounts from each purchase and we offer highest quality service with our boosters
- [x] i dont like the boxes in the background either, same with the lines on the rating cards — 2026-12-06: removed the grid overlay behind the hero/closing section/sign-in panel and the diagonal stripes on the service-card art; the soft blue/violet glow stays. Builds; not viewed in a browser here.
- [x] guaranteed should be 0-2100 — 2026-12-06: 2v2 and 3v3 guaranteed (and the inactive Solo Shuffle) now cover 0–2100; migration GuaranteedRatingTo2100 updates existing DBs on startup. Verified: API rejects target 2200, accepts 2100. Hourly ranges unchanged.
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
