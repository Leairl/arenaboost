# Deploying ConquestCoaching

Deploys run from GitHub Actions (**Actions → Deploy → Run workflow**). The workflow builds a self-contained linux-x64 bundle, copies it to the server over SSH, and runs `remote-deploy.sh`. That script unpacks the release under `/opt/arenaboost/releases/<sha>`, points the `current` symlink at it, and restarts the `arenaboost` systemd service. If `/healthz` doesn't come up, it switches back to the previous release.

Request flow: browser → Cloudflare → Nginx :443 → Kestrel `127.0.0.1:5000` → Postgres (Docker, `127.0.0.1:5432`).

## Where it runs: conquestcoaching.io on Amazon Lightsail

The workflow and scripts here are built for one Ubuntu server on **Amazon Lightsail** (an EC2 instance works the same way;
Lightsail is simpler and has a fixed monthly price). Nothing is deployed yet: no server exists and no deploy secrets
are set in GitHub. To go live, in this order:

1. **Buy the domain** `conquestcoaching.io` at [Cloudflare Registrar](https://www.cloudflare.com/products/registrar/)
   (Cloudflare dashboard → Domain Registration → Register Domains). It sells at cost with no markup on renewal
   (about $50/year for .io), and the domain's DNS is then already on Cloudflare, which step 5 below needs.
   [Porkbun](https://porkbun.com) is a little cheaper for the first year; if you buy there, add the domain to a free
   Cloudflare account and switch its nameservers to Cloudflare's.
2. **Create the server**: Lightsail → Create instance → Linux/Unix → OS only → newest **Ubuntu LTS**, plan
   **2 GB RAM** (about $12/month with a public IPv4; the API, Postgres and a 2 GB swap fit). Attach a **static IP**
   (free while attached) and, under Networking, open **HTTPS 443** and keep **SSH 22**.
3. **Point the domain at it**: in Cloudflare DNS add `A conquestcoaching.io → <static IP>` and
   `CNAME www → conquestcoaching.io`, both **Proxied** (orange cloud).
4. Do the **one-time server setup** below, then add the **secrets** to the GitHub `production` environment, then run
   **Actions → Deploy**.
5. **Leave Resend's test mode** (needs the domain from step 1):
   - Resend → **Domains** → Add `mail.conquestcoaching.io`.
   - Copy every record it shows (DKIM `TXT`, SPF `MX` and `TXT` on `send.mail…`) into Cloudflare DNS exactly as given,
     all **DNS only** (grey cloud).
   - Wait for **Verified**, then add `_dmarc.mail.conquestcoaching.io TXT "v=DMARC1; p=none;"`.
   - Add the GitHub secret `RESEND_API_KEY` and run **Deploy**; the sender is already
     `support@mail.conquestcoaching.io` (variable `EMAIL_FROM` to change it).
   - Until then Resend only delivers to the address on your Resend account, from `onboarding@resend.dev`.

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
| `DEPLOY_HOST` | The server's static IP | yes |
| `DEPLOY_USER` | `ubuntu` on Lightsail | yes |
| `DEPLOY_KEY` | Private key of an SSH key made only for deploys; its public half goes in the server's `~/.ssh/authorized_keys` | yes |
| `PROD_KNOWN_HOSTS` | Output of `ssh-keyscan -H <host>`. Check its fingerprint against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server before saving it | yes |
| `POSTGRES_PASSWORD` | `openssl rand -hex 32` (letters, digits, `-`, `_`, at least 24) | yes |
| `ADMIN_EMAIL` | Your email: that account becomes admin once the email is confirmed | first deploy |
| `STRIPE_SECRET_KEY` | `sk_live_...` | to take payments |
| `STRIPE_WEBHOOK_SECRET` | `whsec_...` from the webhook below | to take payments |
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
- **Stripe settings for chargeback protection** (README → Chargeback protection): turn on **ACH Direct Debit** in Settings → Payment methods (big tickets are paid by bank); set a clear **statement descriptor** in Settings → Public details (for example `CONQUESTCOACHING`) so customers recognise the charge on their statement instead of disputing it; optionally add a Radar rule to block payments where 3D Secure fails.

## One-time server setup (newest Ubuntu LTS)

1. **Swap** (small instances):
   ```bash
   sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile
   echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
   ```

2. **Docker** with the compose plugin:
   ```bash
   curl -fsSL https://get.docker.com | sudo sh
   ```

3. **App secrets**: nothing to do here. The first deploy writes `/etc/arenaboost/arenaboost.env` from the GitHub
   secrets above.

4. **Nginx** reverse proxy (`/etc/nginx/sites-available/arenaboost`, then symlink into `sites-enabled` and `sudo nginx -t && sudo systemctl reload nginx`):
   ```nginx
   server {
       listen 443 ssl;
       http2 on;
       server_name conquestcoaching.io www.conquestcoaching.io;
       ssl_certificate     /etc/ssl/arenaboost/origin.pem;
       ssl_certificate_key /etc/ssl/arenaboost/origin.key;
       location / {
           proxy_pass http://127.0.0.1:5000;
           proxy_http_version 1.1;
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
           proxy_set_header X-Forwarded-Proto $scheme;
           proxy_set_header Connection "";
       }
   }
   ```

5. **Cloudflare**
   - Add a proxied DNS record for the domain and set SSL mode to **Full (strict)**.
   - The simplest origin certificate is a Cloudflare Origin CA cert (long-lived, no renewal cron). Save it as `/etc/ssl/arenaboost/origin.pem` and `origin.key` (mode 600). The alternative is an ACME certificate (Google Trust Services or Let's Encrypt) renewed by cron.

6. **Firewall**: allow 443 (ideally only from [Cloudflare's IP ranges](https://www.cloudflare.com/ips/)) and SSH for deploys, with key-only auth.

7. **Deploy user** needs passwordless sudo. The `ubuntu` user on Lightsail/EC2 images already has it.

8. **Daily Postgres backups**, kept for 14 days:
   ```bash
   sudo mkdir -p /var/backups/arenaboost
   echo "0 4 * * * root docker exec arenaboost_postgres pg_dump -U arenaboost -d arenaboost -Fc > /var/backups/arenaboost/pg-\$(date +\%F).dump && find /var/backups/arenaboost -name 'pg-*.dump' -mtime +14 -delete" \
     | sudo tee /etc/cron.d/arenaboost-backup
   ```
   - Also turn on Lightsail automatic snapshots, because the dumps sit on the same disk as the database.
   - Restore: `docker exec -i arenaboost_postgres pg_restore -U arenaboost -d arenaboost --clean --if-exists < file.dump`
   - **Warning:** `docker compose down -v` or `docker volume prune` deletes the data.

## After the first deploy

- The workflow log ends with `deployed <sha>`.
- `systemctl status arenaboost` shows active; logs: `journalctl -u arenaboost -f`.
- Browse to `https://conquestcoaching.io`.
