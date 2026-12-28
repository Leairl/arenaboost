#!/usr/bin/env bash
# Prints the server's settings file (/etc/arenaboost/arenaboost.env) built from the environment.
# The Deploy workflow fills the environment from the GitHub "production" environment's secrets and variables
# (see deploy/README.md). Errors name the setting, never its value.
set -euo pipefail

fail() { echo "::error::$1" >&2; exit 1; }

# systemd and docker compose both read the file; a single-quoted value is taken as is, so only these break it
line() {
    local key="$1" value="$2"
    case "$value" in
        *"'"* | *\\* | *$'\n'* | *$'\r'*) fail "$key can't contain a quote, a backslash or a line break" ;;
    esac
    printf "%s='%s'\n" "$key" "$value"
}

optional() { [ -z "$2" ] || line "$1" "$2"; }

[ -n "${POSTGRES_PASSWORD:-}" ] || fail "POSTGRES_PASSWORD is not set (Settings → Environments → production → secrets)"
# it also goes inside the connection string, where ; and = would split it
[[ "$POSTGRES_PASSWORD" =~ ^[A-Za-z0-9_-]{24,}$ ]] \
    || fail "POSTGRES_PASSWORD must be at least 24 letters, digits, - or _ (for example: openssl rand -hex 32)"

line POSTGRES_PASSWORD "$POSTGRES_PASSWORD"
line ConnectionStrings__Postgres "Host=localhost;Port=5432;Database=arenaboost;Username=arenaboost;Password=$POSTGRES_PASSWORD"
line App__PublicUrl "${PUBLIC_URL:-https://conquestcoaching.io}"

optional Admin__Email "${ADMIN_EMAIL:-}"
optional Stripe__SecretKey "${STRIPE_SECRET_KEY:-}"
optional Stripe__WebhookSecret "${STRIPE_WEBHOOK_SECRET:-}"
optional Stripe__ConnectWebhookSecret "${STRIPE_CONNECT_WEBHOOK_SECRET:-}"
optional PayPal__ClientId "${PAYPAL_CLIENT_ID:-}"
optional PayPal__ClientSecret "${PAYPAL_CLIENT_SECRET:-}"
optional PayPal__WebhookId "${PAYPAL_WEBHOOK_ID:-}"
optional PayPal__Sandbox "${PAYPAL_SANDBOX:-}"
optional PayPal__Payouts "${PAYPAL_PAYOUTS:-}"

# Resend over SMTP; without a key, emails are only written to the log
if [ -n "${RESEND_API_KEY:-}" ]; then
    line Email__Host smtp.resend.com
    line Email__User resend
    line Email__Password "$RESEND_API_KEY"
    line Email__From "${EMAIL_FROM:-ConquestCoaching <support@mail.conquestcoaching.io>}"
fi

optional Discord__BotToken "${DISCORD_BOT_TOKEN:-}"
optional Discord__GuildId "${DISCORD_GUILD_ID:-}"
optional Discord__CategoryId "${DISCORD_CATEGORY_ID:-}"
optional Discord__StaffRoleId "${DISCORD_STAFF_ROLE_ID:-}"

# anything else from .env.example, one Name=value per line (for example Earnings__SiteCutPercent=10)
while IFS= read -r setting; do
    setting="${setting%$'\r'}"
    [[ -z "$setting" || "$setting" == \#* ]] && continue
    [[ "$setting" =~ ^([A-Za-z][A-Za-z0-9_]*)=(.*)$ ]] || fail "EXTRA_SETTINGS: each line must be Name=value"
    line "${BASH_REMATCH[1]}" "${BASH_REMATCH[2]}"
done <<< "${EXTRA_SETTINGS:-}"
