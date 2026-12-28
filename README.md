# ConquestCoaching

PvP coaching site: an ASP.NET Core 10 API with a React/Vite SPA and PostgreSQL. A single process serves both the API and the built SPA.

```
ArenaBoost.slnx
├─ ArenaBoost.Server/    API: controllers → services → EF Core; serves the SPA
├─ arenaboost.client/    Vite + React + TypeScript SPA
├─ deploy/               systemd unit, remote-deploy.sh, server setup guide
├─ docker-compose.yml    Postgres (local dev and production)
└─ .github/workflows/deploy.yml
```

## Local development

Needs the .NET 10 SDK, Node 22.22+ (26 LTS recommended) and Docker.

```bash
cp .env.example .env                 # set a password
docker compose up -d --wait

cd ArenaBoost.Server
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Database=arenaboost;Username=arenaboost;Password=<your password>"
dotnet run                           # http://localhost:5059; migrations apply on start; Swagger UI at /swagger

cd ../arenaboost.client
npm install
npm run dev                          # https://localhost:5173, proxies /api to the server
```

### From VS Code

Copy `.env.example` to `.env` and set the password. Then open Run and Debug and pick **Full stack (DB + API + Client)**. It starts Postgres, builds the API and runs it under the debugger with the `http` launch profile and the connection string from `.env`. It also starts Vite and opens the site in your browser. With `.env` in place, you don't need `dotnet user-secrets`. You can also run **API (.NET)** or **Client (Vite)** on their own. The individual steps are tasks too (Terminal → Run Task): `db: up`, `db: down`, `server: build`, `client: dev`.

## Accounts, roles and permissions

People sign up at `/signup` and sign in at `/signin`. That uses ASP.NET Core Identity with a cookie session, stored in `users`, `roles` and the related tables.

**Roles.** Every account has exactly one role:

| Role | Does |
|---|---|
| **Buyer** | Everyone starts here. Sees services, opens tickets (Discord ID and character link required), pays, and messages on their tickets (custom tickets have no messages). |
| **Coach** | Sees paid, open tickets with what they'd earn, and requests one. Has to finish Stripe payout setup first. An admin approves the coach, then sets up a Discord group with the customer and marks it done. |
| **Advertiser** | Earns 10% of every ticket they open for an off-site customer or refer through their `/signup?ref=` link. Messages those customers on the ticket. |
| **Admin** | Everything. |

At sign-up, people can ask to be a Coach or an Advertiser. They stay Buyers until an admin approves them on **Admin → Users**.

**Permissions, like IAM policies.** Endpoints check permissions (`[HasPermission(Permissions.TicketsRequest)]`), never role names. Each role holds a set of permissions, which admins edit on **Admin → Roles**. The list lives in `Data/Permissions.cs`. Admin always has every permission. A permission change applies right away; a change to a user's role reaches their sessions within a minute.

**Tickets.** An order is a ticket. Anyone with its tracking link can see it, pay for it and message on it (except on custom tickets, which have no messages), which is how an advertiser's off-site customer talks to them without an account. Coaches see a ticket's short reference, never its tracking link. Earnings are split when the ticket is placed: advertiser `Earnings__AdvertiserCutPercent` (default 10), coach the rest. A 3v3 hourly ticket takes two coaches, who get half of that each; a coach taken off a ticket partway is paid for the minutes logged, and the next one gets the rest of that half. A custom ticket isn't split: whoever opened it gets all of it. Those are estimates from the price; what's actually paid is split from what's left after Stripe's fee (see [Paying coaches and advertisers](#paying-coaches-and-advertisers-stripe-connect)).

**The first admin.** Put your email in `Admin__Email` (in `.env` locally, in the server's env file in production), sign up with it and click the link in the confirmation email: the account becomes an admin once its email is confirmed, so nobody else can claim the address. Locally, without an email server, the link is in the API log. Once you're an admin, you can promote others on the Users tab.

**Admin area** (`/admin`), each tab needing its permission:
- **Tickets:** every ticket. **Remove** takes an unpaid, cancelled or completed one off the list and out of the figures (an unpaid one is cancelled too); its records are kept, and **Show → Removed** puts it back. A new dispute or refund request puts it back by itself. **Manage** shows contact details, coach requests (approve/decline), the Discord group step, and the status. Moving an unpaid ticket forward records it as paid outside Stripe.
- **Services:** hourly coaching (price per hour, with a higher price from a set rating: $25 for 2v2 and $50 for 3v3, or $30 and $60 from 2300; the coach plays alongside the customer) and VOD reviews (price per hour). Add, edit, or take off sale. Guaranteed rating, pilots and Road to Gladiator are retired: the server refuses new orders for them, and older tickets still show what was sold.
- **Custom tickets:** an admin opens one for a customer with its own description and price, and sends them the link to pay. Custom tickets have no messages; customers write to support@conquestcoaching.io instead. The admin who opened it earns all of it, less Stripe's fee.
- **Users:** change roles and approve role requests.
- **Roles:** the role × permission grid.

## Payments (Stripe)

Placing an order sends the customer to Stripe Checkout. Orders start as **AwaitingPayment** and become **Open** once Stripe reports them paid. The tracking page has a Pay button for unpaid orders.

Stripe reports a payment in two ways. The webhook (`/api/Payment/Webhook`) is the main one. When the customer comes back from Stripe, the tracking page also asks the server to check the session, so orders open locally without a webhook.

### PayPal and Venmo

Stripe can't take either for a US business, so they go through the site's own PayPal Business account. PayPal's and Venmo's buttons appear beside the card button on the order and ticket pages once `PayPal__ClientId` and `PayPal__ClientSecret` are set; without them nothing shows. PayPal shows its Venmo button only to people in the US.

- **Same rules as a card:** both boxes and the signed agreement come first. Tickets big enough to be paid by bank can't use PayPal, and Matchmaking subscriptions stay on Stripe.
- **No double payments:** before taking the money the server checks that the PayPal order is for this ticket and price, closes any open Stripe page and holds the ticket. If PayPal's answer gets lost, the ticket says "confirming" and the webhook, the ticket page or a check every 10 minutes settles it.
- **Paying coaches and advertisers:** the money is in PayPal, so their part goes out from there, to the PayPal email or Venmo they add on `/payouts`. Completing the ticket splits what's left after PayPal's fee, the same way as for Stripe, and sends it with PayPal Payouts. Each payout costs the site $0.25.
  - **PayPal has to approve Payouts first.** Ask for it in the PayPal account, then set `PayPal__Payouts=true` (default `false`). Until then, completing the ticket works out the amounts and an admin pays them by hand and marks them paid.
  - **The owner's part stays put:** an admin can choose on `/payouts` to keep their part in the business account. Nothing is sent, and the ticket says so.
  - **Payouts take a moment.** One stays "Sending" until PayPal says it arrived; the webhook or a check every 10 minutes settles it. It's never sent twice. One nobody claims comes back after 30 days; one PayPal can't deliver waits until the address changes or an admin presses Retry.
  - **Keep enough in PayPal.** Payouts come out of the PayPal balance. If it's too low (for example because it's moved to the bank every day), the payout waits and is tried again every 10 minutes.
- **What PayPal shows:** each payment is named "ConquestCoaching: <service>, <what was bought>", with the invoice number `ConquestCoaching-<ticket>`.
- **Refunds** work from the ticket as usual. A refund made on PayPal's own site isn't recorded here.
- **Disputes** mark the ticket and email admins. Answer them in PayPal's Resolution Center with the ticket's Evidence page as a PDF.

Locally, use a sandbox app's keys with `PayPal__Sandbox=true`. PayPal can't reach localhost, so the webhook doesn't run there; payments still complete.

### Paying coaches and advertisers (Stripe Connect)

Customers pay the site's own Stripe account. When the coaching is done, the coach logs the sessions, and an admin presses the complete button on the ticket. The site then sends each person's share to their own Stripe account.

- **Setup for each person:** coaches and advertisers open `/payouts` and follow the link to Stripe, which collects their identity and US bank details. The site keeps only the account id and whether it can be paid. If they stop halfway, the same page takes them back to it. Once it's ready, the page has a button to their Stripe dashboard (a new single-use link each time).
- **Before asking for tickets:** coaches must finish that setup (`Stripe__RequireSetupToClaim`, default `true`).
- **The split:** worked out in whole cents from the payment's real net amount in Stripe (after its fee) and after any refund. One coach gets 100%, two get 50% each; with an advertiser it's 10%, and 90% or 45% each. A cent or two left by rounding stays with the site. The figures are saved on the ticket before any money moves.
- **Completing is refused** while there's no logged session, a refund request is waiting, or a chargeback is open.
- **Someone isn't set up yet:** the ticket completes and their payout waits. It's sent when Stripe approves them, and the site tries again every 10 minutes. An admin can also retry, or mark it paid outside Stripe.
- **Refunds after a payout aren't taken back automatically.** The refund comes out of the site's balance. To recover the coach's part, reverse the transfer in the Stripe dashboard. Refund first and complete afterwards whenever you can.
- **Stripe's payout fees are the site's cost.** On top of the card fee, Stripe charges the platform $2 for each account in every month it's paid out to a bank, plus 0.25% + 25¢ per payout (https://stripe.com/connect/pricing, checked December 2026). The split doesn't take these off.
- **Tickets completed before this was added aren't paid automatically.** Neither are tickets paid outside the site. Pay those yourself.

**To turn it on**, in the Stripe dashboard (once in test mode, once live):
1. Activate **Connect** and complete the platform profile (https://dashboard.stripe.com/connect/registration).
2. Add a **second** webhook endpoint, `https://<site>/api/Payment/ConnectWebhook`, listening to events on **Connected accounts** with the event `account.updated`. The existing endpoint stays on "Your account".
3. Put its signing secret in `Stripe__ConnectWebhookSecret`; it differs from the first endpoint's.

Do this before you publish: until Connect is active, coaches can't finish setup, so they can't ask for tickets. `Stripe__RequireSetupToClaim=false` lets them ask in the meantime.

Locally, run `stripe listen --forward-to localhost:5059/api/Payment/Webhook --forward-connect-to localhost:5059/api/Payment/ConnectWebhook` and put the secret it prints in both `Stripe__WebhookSecret` and `Stripe__ConnectWebhookSecret`. Without it, coming back from Stripe to `/payouts` also checks the account.

### Chargeback protection

Every ticket keeps a paper trail, so a disputed payment can be answered with records:

- **3D Secure on cards** (`Stripe__RequestThreeDSecure`, default `automatic`): Stripe has the cardholder verified when the bank, the law or one of your Radar rules asks for it, for tickets and Matchmaking subscriptions alike. A verified payment generally shifts "I didn't authorize this" chargebacks to the bank; one that wasn't verified stays your risk. To verify more payments, add a "Request 3D Secure" rule in Radar (custom rules need a paid Radar plan). `any` asks on every card that supports it, and overrides those rules. In the Stripe dashboard (Radar → Rules) you can also block payments where 3D Secure fails.
- **Big tickets are paid by bank, not card** (`Stripe__LargeOrderAmount`, default 500): Checkout then offers only `Stripe__LargeOrderPaymentMethods` (default `us_bank_account`, ACH Direct Debit; turn it on in Settings → Payment methods). Bank payments take up to 4 business days to clear: the ticket shows "clearing", can't be paid twice meanwhile, opens when Stripe reports the money arrived, and can be paid again if the debit fails. Set the amount to 0 to take cards for everything.
- **Signed coaching agreement:** the payer signs a short agreement on the payment page by typing their full name; checkout doesn't open without it. Nothing is signed after payment; if the typed name differs from the billing name Stripe recorded, both are kept with the ticket's evidence. The exact text, its SHA-256, the typed name, the time, IP and browser are stored. Tickets marked paid outside Stripe have no signature. The wording is in `Data/CoachingAgreement.cs`; change its `Version` when you change it.
- **Session log:** the coach logs each session (when, how long, and what was covered) on their job, with a suggested Imgur screenshot of the completed service. Sessions logged earlier keep their Discord or VOD proof. The customer is emailed about it and doesn't have to confirm anything. They can report a problem, which emails admins and shows on the ticket, but doesn't stop an admin from completing it and paying the coach. A refund request or a chargeback still does.
- **Ticket timeline:** paying, signing, approvals, sessions, refunds, status changes and the customer opening their ticket page are logged with time, IP and browser.
- **Chargebacks:** the `charge.dispute.*` webhooks mark the ticket and email admins. Admin → Tickets → a ticket → **Evidence & paper trail** shows everything on one printable page, and **Fill in evidence in Stripe** copies it into the dispute (customer, purchase IP, service date, activity log, agreement, sessions, messages) without submitting it. Check it in the dashboard, attach the page as a PDF, and submit.

For local testing, put your **test** keys in `.env` (`Stripe__SecretKey=sk_test_...`) and pay with card `4242 4242 4242 4242`. To test the webhook too, run `stripe listen --forward-to localhost:5059/api/Payment/Webhook` and put the `whsec_...` it prints in `Stripe__WebhookSecret`. Without a secret key, the site still runs but orders can't be paid online.

## Matchmaking (monthly subscription)

`/matchmaking` sells a monthly subscription, listed under Subscriptions with the services. Subscribers ask staff for arena partners (staff pick players from the directory at the subscriber's skill level and set up the session on Discord), and get one VOD review from a pro each billing month. Subscribing and sending requests need the `matchmaking.use` permission (Buyer, Coach and Advertiser have it); staff with `admin.matchmaking` answer requests and don't need a subscription.

- **Subscription:** Stripe Checkout in subscription mode, seeded at $10/month and on sale. Admin → Matchmaking sets the price or takes it off sale (that hides it from the services list); a new price applies to new subscribers only. Cancelling keeps it until the paid month ends. State comes from the `customer.subscription.*` webhooks, so add them to the Stripe endpoint (deploy/README.md); `stripe listen` forwards them locally.
- **Requests:** "Find me partners" (up to 3 waiting at once) or a VOD review (one per billing month; cancelling one before staff start gives it back). Each names the bracket, the character as the member writes it (name-realm, spec, rating) and the details. Staff reply on Admin → Matchmaking and set it to In progress or Done (Done needs a reply); the member sees the reply on `/matchmaking` and by email. Admins are emailed about each new request.
- **Automated tests:** `dotnet test` runs `ArenaBoost.Server.Tests`: Matchmaking end to end over HTTP. Each run creates its own database on the local Postgres (the connection string comes from `ConnectionStrings__Postgres` or `.env`) and drops it afterwards. Emails, Stripe and Discord are switched off during tests.

## Email

The site emails people when:

- an admin approves a coach for a ticket (the coach and the buyer),
- an admin decides a Coach/Advertiser request from sign-up,
- they sign up (confirm your email) or forget their password,
- they ask to delete their account (Profile → Delete account). The account is only deleted when they open that link. It's anonymised rather than removed, so tickets and payments keep their records: email, name and Discord ID are wiped, sign-in stops, messages show "Deleted user" and reviews "Former customer". Admins, anyone with a paid ticket still open or in progress (as buyer or coach), and anyone still waiting for a payout, can't delete.

Emails go out in the background through any SMTP server (Resend, Postmark, Mailgun, Amazon SES, …): set `Email__Host`, `Email__User`, `Email__Password` and `Email__From` in `.env`, and `App__PublicUrl` so links point at your site. Without `Email__Host` every email is written to the API log instead, which is how you follow them locally.

### Sending with Resend

1. Sign up at [resend.com](https://resend.com/signup) and create an API key (**API Keys** → Create, permission **Sending access**). Keep it out of chat and out of git.
2. Put it in `.env`:
   ```
   Email__Host='smtp.resend.com'
   Email__Port=587
   Email__User='resend'
   Email__Password='re_...'
   Email__From='ConquestCoaching <onboarding@resend.dev>'
   ```
   Then restart the API. Use port 587 (STARTTLS): .NET's `SmtpClient` can't use Resend's implicit-TLS ports 465/2465.
3. Until a domain is verified, Resend sends only from `onboarding@resend.dev`, and only to the email on your Resend account. That's enough to test sign-up confirmation on your own address.
4. To email customers, add a domain in Resend (**Domains** → Add; a subdomain such as `mail.yourdomain.com` is recommended). Add the DKIM/SPF records it shows to your DNS exactly as given. In Cloudflare, set any CNAME to **DNS only** (grey cloud). Wait for **Verified** (usually under 15 minutes, up to 72 hours), then add a DMARC record such as `_dmarc.mail.yourdomain.com TXT "v=DMARC1; p=none;"`.
5. Set `Email__From='ConquestCoaching <support@mail.yourdomain.com>'` (any address on the verified domain) and restart. A "domain mismatch" (403) in the log means the From address isn't on a verified domain.

## Discord bot (optional)

When an admin approves a coach for a ticket, the bot makes a private text channel `ticket-<reference>` that only the customer, the coach, the bot and an optional staff role can see, and posts a welcome message there. If it finds both people in your server, the ticket is marked "Discord group set up" on its own; if not, it says who's missing and the admin adds them by hand. Without a token the site works as before (admins make the group by hand).

1. In the [Discord developer portal](https://discord.com/developers/applications), create an application, add a **Bot**, copy its token, and turn on **Server Members Intent**.
2. Invite it to your server (OAuth2 → URL generator, scope `bot`, permissions **Manage Channels**, **Manage Roles**, **View Channels**, **Send Messages**).
3. In Discord, turn on Developer Mode (Settings → Advanced), right-click your server → **Copy Server ID**.
4. Set `Discord__BotToken` and `Discord__GuildId` in `.env` (and optionally `Discord__CategoryId`, `Discord__StaffRoleId`), then restart the API.

People are matched by the Discord ID on the ticket and on the coach's profile: a username (`name`), the old `name#1234` form, or a numeric user ID. They have to be in your server already.

## Search engines (SEO)

The app is a single-page app, so the server writes each page's `<head>` itself (`Services/SeoPages.cs`): its title,
description, canonical address, link-preview image (`public/link-preview.jpg`, 1200×630) and, on the home page, structured
data naming the site. The table of public pages there is also the sitemap; add a page to it when you add a public
page to the app. Every other page of the app is served with `noindex`, and addresses the app doesn't have get a 404.
`/robots.txt` and `/sitemap.xml` use `App__PublicUrl`. `www.` addresses redirect to the bare domain.

The dev server (Vite) doesn't go through this, so it always shows the home page's tags.

## Working on the API

- Each table has one service class that reads and writes it: `CatalogService` → `services`, `OrderService` → `orders`, `TicketRequestService` → `ticket_requests`, `TicketMessageService` → `ticket_messages`, `ReviewService` → `reviews`, `AccountService` → `users`/`user_roles` (through Identity), `PermissionService` → `roles`/`role_claims`. Controllers call services and never touch `AppDbContext`.
- Protect an endpoint with `[HasPermission(Permissions.X)]`. To add a permission, add it to `Data/Permissions.cs` (and to `Defaults` if a role should start with it, plus a migration for the seed).
- A Debug `dotnet build` regenerates the TypeScript client in `arenaboost.client/src/clients/ArenaBoost.ts`. Commit it; CI doesn't regenerate it.
- Add a migration after changing entities: `dotnet ef migrations add <Name> -p ArenaBoost.Server`.

## Not built yet

- The seeded services in `AppDbContext` are samples. Replace them with your real catalog.

## Deploying

See [deploy/README.md](deploy/README.md).
