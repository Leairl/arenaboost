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
| **Buyer** | Everyone starts here. Sees services, opens tickets (Discord ID and character link required), pays, and messages on their tickets. |
| **Coach** | Sees paid, open tickets with what they'd earn, and requests one. An admin approves one coach per ticket, then sets up a Discord group with the customer and marks it done. |
| **Advertiser** | Earns 10% of every ticket they open for an off-site customer or refer through their `/signup?ref=` link. Messages those customers on the ticket. |
| **Admin** | Everything. |

At sign-up, people can ask to be a Coach or an Advertiser. They stay Buyers until an admin approves them on **Admin → Users**.

**Permissions, like IAM policies.** Endpoints check permissions (`[HasPermission(Permissions.TicketsRequest)]`), never role names. Each role holds a set of permissions, which admins edit on **Admin → Roles**. The list lives in `Data/Permissions.cs`. Admin always has every permission. A permission change applies right away; a change to a user's role reaches their sessions within a minute.

**Tickets.** An order is a ticket. Anyone with its tracking link can see it, pay for it and message on it, which is how an advertiser's off-site customer talks to them without an account. Coaches see a ticket's short reference, never its tracking link. Earnings are split when the ticket is placed: advertiser `Earnings__AdvertiserCutPercent` (default 10), coach the rest.

**The first admin.** Put your email in `Admin__Email` (in `.env` locally, in the server's env file in production), sign up with it and click the link in the confirmation email: the account becomes an admin once its email is confirmed, so nobody else can claim the address. Locally, without an email server, the link is in the API log. Once you're an admin, you can promote others on the Users tab.

**Admin area** (`/admin`), each tab needing its permission:
- **Tickets:** every ticket. **Manage** shows contact details, coach requests (approve/decline), the Discord group step, and the status. Moving an unpaid ticket forward records it as paid outside Stripe.
- **Services:** hourly (price per hour, recommended rating range) or guaranteed rating (price per point, rating range). Add, edit, or take off sale.
- **Users:** change roles and approve role requests.
- **Roles:** the role × permission grid.

## Payments (Stripe)

Placing an order sends the customer to Stripe Checkout. Orders start as **AwaitingPayment** and become **Open** once Stripe reports them paid. The tracking page has a Pay button for unpaid orders.

Stripe reports a payment in two ways. The webhook (`/api/Payment/Webhook`) is the main one. When the customer comes back from Stripe, the tracking page also asks the server to check the session, so orders open locally without a webhook.

For local testing, put your **test** keys in `.env` (`Stripe__SecretKey=sk_test_...`) and pay with card `4242 4242 4242 4242`. To test the webhook too, run `stripe listen --forward-to localhost:5059/api/Payment/Webhook` and put the `whsec_...` it prints in `Stripe__WebhookSecret`. Without a secret key, the site still runs but orders can't be paid online.

## Email

The site emails people when:

- an admin approves a coach for a ticket (the coach and the buyer),
- an admin decides a Coach/Advertiser request from sign-up,
- they sign up (confirm your email) or forget their password,
- they ask to delete their account (Profile → Delete account). The account is only deleted when they open that link. It's anonymised rather than removed, so tickets and payments keep their records: email, name and Discord ID are wiped, sign-in stops, messages show "Deleted user" and reviews "Former customer". Admins, and anyone with a paid ticket still open or in progress (as buyer or coach), can't delete.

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

## Working on the API

- Each table has one service class that reads and writes it: `CatalogService` → `services`, `OrderService` → `orders`, `TicketRequestService` → `ticket_requests`, `TicketMessageService` → `ticket_messages`, `ReviewService` → `reviews`, `AccountService` → `users`/`user_roles` (through Identity), `PermissionService` → `roles`/`role_claims`. Controllers call services and never touch `AppDbContext`.
- Protect an endpoint with `[HasPermission(Permissions.X)]`. To add a permission, add it to `Data/Permissions.cs` (and to `Defaults` if a role should start with it, plus a migration for the seed).
- A Debug `dotnet build` regenerates the TypeScript client in `arenaboost.client/src/clients/ArenaBoost.ts`. Commit it; CI doesn't regenerate it.
- Add a migration after changing entities: `dotnet ef migrations add <Name> -p ArenaBoost.Server`.

## Not built yet

- The seeded services in `AppDbContext` are samples. Replace them with your real catalog.

## Deploying

See [deploy/README.md](deploy/README.md).
