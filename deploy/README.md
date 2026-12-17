# Deploying ConquestCoaching

Deploys run from GitHub Actions (**Actions → Deploy → Run workflow**). The workflow builds a self-contained linux-x64 bundle, copies it to the server over SSH, and runs `remote-deploy.sh`. That script unpacks the release under `/opt/arenaboost/releases/<sha>`, points the `current` symlink at it, and restarts the `arenaboost` systemd service. If `/healthz` doesn't come up, it switches back to the previous release.

Request flow: browser → Cloudflare → Nginx :443 → Kestrel `127.0.0.1:5000` → Postgres (Docker, `127.0.0.1:5432`).

## GitHub repository secrets

| Secret | Value |
|---|---|
| `DEPLOY_HOST` | Server IP or hostname |
| `DEPLOY_USER` | SSH user with passwordless sudo (`ubuntu` on Lightsail) |
| `DEPLOY_KEY` | Private key for that user (use a key made only for deploys) |
| `PROD_KNOWN_HOSTS` | Output of `ssh-keyscan -H <host>`. Check its fingerprint against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server before saving it |

App secrets live on the server in `/etc/arenaboost/arenaboost.env`, never in GitHub.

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

3. **App secrets** in `/etc/arenaboost/arenaboost.env` (mode 600). Both systemd and compose read this file:
   ```bash
   sudo mkdir -p /etc/arenaboost
   sudo install -m 600 /dev/null /etc/arenaboost/arenaboost.env
   sudoedit /etc/arenaboost/arenaboost.env
   ```
   ```
   POSTGRES_PASSWORD='<long random password>'
   ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=arenaboost;Username=arenaboost;Password=<same password>'
   App__PublicUrl='https://example.com'
   Admin__Email='you@example.com'
   Stripe__SecretKey='sk_live_...'
   Stripe__WebhookSecret='whsec_...'
   Email__Host='smtp.resend.com'
   Email__User='resend'
   Email__Password='re_...'
   Email__From='ConquestCoaching <support@mail.example.com>'
   # optional
   Discord__BotToken='...'
   Discord__GuildId='...'
   Earnings__SiteCutPercent=0
   ```
   - `App__PublicUrl` is the site's address: Stripe sends customers back to it, and every link in emails points at it.
   - `Email__*`: Resend (above), or any SMTP provider. The From address must be on a domain verified in Resend. Without `Email__Host`, emails (confirmations, password resets, notifications) are only written to the log. See README → Email.
   - `Discord__*`: the ticket-channel bot; see README → Discord bot.
   - `Admin__Email`: your email. The account with it becomes an admin once that email is **confirmed** (the link in the sign-up email), so nobody else can claim it. Email sending (`Email__*`) has to work for that; until it does, use "Forgot password" and take the link from the API log (`journalctl -u <service>`), which confirms the email too.
   - **Stripe webhook:** in the Stripe dashboard (Developers → Webhooks), add the endpoint `https://example.com/api/Payment/Webhook` with the events `checkout.session.completed` and `checkout.session.async_payment_succeeded`. Copy its signing secret into `Stripe__WebhookSecret`.

4. **Nginx** reverse proxy (`/etc/nginx/sites-available/arenaboost`, then symlink into `sites-enabled` and `sudo nginx -t && sudo systemctl reload nginx`):
   ```nginx
   server {
       listen 443 ssl;
       http2 on;
       server_name example.com;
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
   Replace `example.com` with the real domain.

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
- Browse to `https://example.com` (your domain).
