# Deploying ConquestCoaching

Deploys run from GitHub Actions (**Actions → Deploy → Run workflow**). The workflow builds a self-contained linux-x64 bundle, copies it to the server over SSH, and runs `remote-deploy.sh`. That script unpacks the release under `/opt/arenaboost/releases/<sha>`, points the `current` symlink at it, and restarts the `arenaboost` systemd service. If `/healthz` doesn't come up, it switches back to the previous release.

Request flow: browser → Cloudflare → Nginx :443 → Kestrel `127.0.0.1:5000` → Postgres (Docker, `127.0.0.1:5432`).

## Where it runs: conquestcoaching.io on Amazon EC2

One Ubuntu server on **Amazon EC2** in **us-east-2 (Ohio)**: a `t3.micro` (1 GB RAM, x86) with a 20 GiB gp3 disk,
Elastic IP **3.149.18.169**, about $13/month. The account encrypts new EBS volumes by default, Lifecycle Manager
takes a daily snapshot of every volume (kept 7 days), and an AWS Budget alerts at $30/month.

To set it up again from nothing, in this order:

1. **Domain**: `conquestcoaching.io` is registered at Cloudflare Registrar, so its DNS is on Cloudflare.
2. **Server**: EC2 → Launch instance → newest **Ubuntu LTS**, **64-bit (x86)** (the build is `linux-x64`), `t3.micro`,
   20 GiB gp3. Security group: **SSH 22** and **HTTPS 443** from anywhere (the server's own firewall then limits 443
   to Cloudflare). Allocate an **Elastic IP** and associate it with the instance.
   To grow, stop the instance, change its type to `t3.small` (2 GB) and start it; add
   `POSTGRES_SHARED_BUFFERS=256MB` to the `EXTRA_SETTINGS` variable and deploy.
3. **Cloudflare**:
   - DNS: `A conquestcoaching.io → <Elastic IP>` and `CNAME www → conquestcoaching.io`, both **Proxied** (orange cloud).
   - SSL/TLS → Overview: **Full (strict)**.
   - SSL/TLS → Origin Server → **Create Certificate** (defaults). The setup script asks for it.
4. **Set up the server** (below), check the **secrets** (next section), then run **Actions → Deploy**.
5. **Email**: Resend → Domains → `mail.conquestcoaching.io`, its records in Cloudflare as **DNS only** (grey cloud),
   then `_dmarc.mail TXT "v=DMARC1; p=none;"`. The `RESEND_API_KEY` secret turns sending on.

## Secrets: GitHub, environment "production"

Every secret, including the app's, lives in GitHub. In the repo, go to **Settings → Environments → New environment**,
name it `production`, and add the values below. Each deploy builds `/etc/arenaboost/arenaboost.env` from them
(`deploy/write-env.sh`), sends it over SSH, and installs it with mode 600, so the server is never edited by hand.
To change a setting, change the secret and run **Deploy** again. A deploy that fails its health check rolls back to
the previous release and the previous settings.

Optionally, under the environment's **Deployment protection rules**, turn on **Required reviewers** (yourself) so
nothing reaches production without a click, and limit **Deployment branches** to `main`.

**Secrets** (Environment secrets → Add):

| Secret | Value | Needed |
|---|---|---|
| `DEPLOY_HOST` | The server's Elastic IP | yes |
| `DEPLOY_USER` | `ubuntu` | yes |
| `DEPLOY_KEY` | Private key of an SSH key made only for deploys; its public half is `deploy/deploy_key.pub` | yes |
| `PROD_KNOWN_HOSTS` | Output of `ssh-keyscan -H <host>`. Check its fingerprint against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server before saving it | yes |
| `POSTGRES_PASSWORD` | `openssl rand -hex 32` (letters, digits, `-`, `_`, at least 24) | yes |
| `ADMIN_EMAIL` | Your email: that account becomes admin once the email is confirmed | first deploy |
| `STRIPE_SECRET_KEY` | `sk_live_...` | to take payments |
| `STRIPE_WEBHOOK_SECRET` | `whsec_...` from the webhook below | to take payments |
| `STRIPE_CONNECT_WEBHOOK_SECRET` | `whsec_...` from the second webhook below | to pay coaches |
| `PAYPAL_CLIENT_ID`, `PAYPAL_CLIENT_SECRET` | from the live app at developer.paypal.com | for PayPal and Venmo |
| `PAYPAL_WEBHOOK_ID` | the ID of the PayPal webhook below | for PayPal and Venmo |
| `PAYPAL_PAYOUTS` (variable) | `true` once PayPal has approved Payouts for the account | to pay coaches through PayPal |
| `RESEND_API_KEY` | `re_...`, a **separate** key from your local one. Turns on email through Resend | to send email |
| `DISCORD_BOT_TOKEN` | The ticket-channel bot's token (README → Discord bot) | optional |

**Variables** (Environment variables → Add; not secret, all optional):

| Variable | Default |
|---|---|
| `PUBLIC_URL` | `https://conquestcoaching.io` (where Stripe returns customers; every email link points here) |
| `EMAIL_FROM` | `ConquestCoaching <support@mail.conquestcoaching.io>` |
| `DISCORD_GUILD_ID`, `DISCORD_CATEGORY_ID`, `DISCORD_STAFF_ROLE_ID` | none |
| `EXTRA_SETTINGS` | Any other setting from `.env.example`, one `Name=value` per line, e.g. `Earnings__SiteCutPercent=10` |

Values can't contain a single quote, a backslash or a line break; the deploy stops and names the setting if one does.

**Don't change `POSTGRES_PASSWORD` after the first deploy.** Postgres sets its password only when the database is
created, so a new value would lock the app out. To rotate it, first run
`docker exec -it arenaboost_postgres psql -U arenaboost -c "ALTER USER arenaboost PASSWORD '<new>'"`, then update the
secret and deploy.

Notes on the values:
- `ADMIN_EMAIL`: email sending has to work for the confirmation link. Until it does, use "Forgot password" and take the
  link from the log (`journalctl -u arenaboost`), which confirms the email too.
- **Stripe webhook:** in the Stripe dashboard (Developers → Webhooks), add the endpoint `https://conquestcoaching.io/api/Payment/Webhook` with the events `checkout.session.completed`, `checkout.session.async_payment_succeeded`, `checkout.session.async_payment_failed` (bank payments), `charge.dispute.created`, `charge.dispute.updated`, `charge.dispute.closed` (chargebacks), `customer.subscription.created`, `customer.subscription.updated` and `customer.subscription.deleted` (Matchmaking subscriptions: renewals, cancellations, failed payments). Its signing secret is `STRIPE_WEBHOOK_SECRET`.
- **Stripe Connect (paying coaches and advertisers):** activate Connect and complete the platform profile in the live dashboard first (README → Paying coaches and advertisers). Then add a **second** webhook endpoint, `https://conquestcoaching.io/api/Payment/ConnectWebhook`, that listens to events on **Connected accounts** (not "Your account") with the event `account.updated`. It has its own signing secret: `STRIPE_CONNECT_WEBHOOK_SECRET`.
- **PayPal and Venmo:** with a PayPal **Business** account, create a live app at developer.paypal.com (Apps & Credentials). In the app, add the webhook `https://conquestcoaching.io/api/Payment/PayPalWebhook` with the events `PAYMENT.CAPTURE.COMPLETED`, `PAYMENT.CAPTURE.PENDING`, `PAYMENT.CAPTURE.DENIED`, `PAYMENT.CAPTURE.DECLINED`, `CUSTOMER.DISPUTE.CREATED`, `CUSTOMER.DISPUTE.UPDATED` and `CUSTOMER.DISPUTE.RESOLVED`; to pay coaches from PayPal, also every `PAYMENT.PAYOUTS-ITEM.*` event. Its ID is `PAYPAL_WEBHOOK_ID`. To try it with pretend money first, use a sandbox app's keys and set the variable `PAYPAL_SANDBOX` to `true`; real customers would then see buttons that take no real money, so do that locally instead when you can.
- **Stripe settings for chargeback protection** (README → Chargeback protection): turn on **ACH Direct Debit** in Settings → Payment methods (big tickets are paid by bank); set a clear **statement descriptor** in Settings → Public details (for example `CONQUESTCOACHING`) so customers recognise the charge on their statement instead of disputing it; optionally add a Radar rule to block payments where 3D Secure fails.

## One-time server setup

Open a terminal on the server (EC2 → the instance → **Connect → EC2 Instance Connect**) and run:

```bash
curl -fsSL https://raw.githubusercontent.com/Leairl/arenaboost/main/deploy/setup-server.sh -o setup.sh
sudo bash setup.sh
```

[`setup-server.sh`](setup-server.sh) is safe to run again. It:
- installs Nginx, Docker and automatic security updates, and adds 2 GB of swap;
- authorizes the deploy key ([`deploy_key.pub`](deploy_key.pub), the public half of the `DEPLOY_KEY` secret) for
  `ubuntu`, and turns off SSH passwords and root login;
- asks you to paste the Cloudflare Origin certificate and its private key, and checks they match;
- configures Nginx for `conquestcoaching.io` with visitors' real IPs from Cloudflare (the app records them), and
  refuses requests for any other host name;
- firewalls the server: SSH from anywhere (keys only), HTTPS only from
  [Cloudflare's IP ranges](https://www.cloudflare.com/ips/). Run it again if Cloudflare adds ranges;
- adds a daily Postgres dump at 04:00 to `/var/backups/arenaboost`, kept 14 days.
  - Restore: `docker exec -i arenaboost_postgres pg_restore -U arenaboost -d arenaboost --clean --if-exists < file.dump`
  - **Warning:** `docker compose down -v` or `docker volume prune` deletes the data.

It ends by printing the server's SSH fingerprint. `PROD_KNOWN_HOSTS` must match it: compare with
`ssh-keyscan -t ed25519 <host> | ssh-keygen -lf -`.

**A new deploy key:** `ssh-keygen -t ed25519 -N '' -f key`, put `key` in the `DEPLOY_KEY` secret, commit `key.pub` as
`deploy/deploy_key.pub`, run the setup script again, and delete `key`.

## After the first deploy

- The workflow log ends with `deployed <sha>`.
- `systemctl status arenaboost` shows active; logs: `journalctl -u arenaboost -f`.
- Browse to `https://conquestcoaching.io`.
