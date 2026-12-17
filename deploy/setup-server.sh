#!/usr/bin/env bash
# One-time setup of a fresh Ubuntu server for ConquestCoaching (see deploy/README.md).
# Run it as the "ubuntu" user, in EC2 Instance Connect or over SSH:
#   curl -fsSL https://raw.githubusercontent.com/Leairl/arenaboost/main/deploy/setup-server.sh -o setup.sh
#   sudo bash setup.sh
# It authorizes deploy/deploy_key.pub (the public half of the DEPLOY_KEY secret); pass another key to override.
# It's safe to run again: every step checks what's already there.
set -euo pipefail

name=arenaboost
domain=conquestcoaching.io
deploy_user=ubuntu
raw=https://raw.githubusercontent.com/Leairl/arenaboost/main
deploy_key="${1:-$(curl -fsSL "$raw/deploy/deploy_key.pub" || true)}"
ssl_dir=/etc/ssl/$name

say() { printf '\n\033[1;33m== %s\033[0m\n' "$1"; }
fail() { printf '\033[1;31m%s\033[0m\n' "$1" >&2; exit 1; }

[ "$(id -u)" -eq 0 ] || fail "Run it with sudo: sudo bash setup.sh"
[[ "$deploy_key" =~ ^ssh-ed25519\ [A-Za-z0-9+/=]+(\ .*)?$ ]] \
    || fail "Couldn't get the deploy public key; pass it in single quotes: sudo bash setup.sh 'ssh-ed25519 ...'"
id "$deploy_user" >/dev/null 2>&1 || fail "There's no $deploy_user user on this server"

say "Packages and automatic security updates"
export DEBIAN_FRONTEND=noninteractive
apt-get update -q
apt-get upgrade -yq
apt-get install -yq nginx ufw unattended-upgrades curl openssl
dpkg-reconfigure -f noninteractive unattended-upgrades

say "Swap (2 GB)"
if ! swapon --show | grep -q /swapfile; then
    [ -f /swapfile ] || { fallocate -l 2G /swapfile; chmod 600 /swapfile; mkswap /swapfile; }
    swapon /swapfile
    grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi
# use swap only under real pressure
echo 'vm.swappiness=10' > /etc/sysctl.d/99-$name.conf
sysctl -q -p /etc/sysctl.d/99-$name.conf

say "Docker"
if ! command -v docker >/dev/null || ! docker compose version >/dev/null 2>&1; then
    curl -fsSL https://get.docker.com | sh
fi
systemctl enable --now docker

say "Deploy key and SSH (keys only)"
ssh_dir="/home/$deploy_user/.ssh"
install -d -m 700 -o "$deploy_user" -g "$deploy_user" "$ssh_dir"
touch "$ssh_dir/authorized_keys"
key_body="$(awk '{print $2}' <<< "$deploy_key")"
grep -qF "$key_body" "$ssh_dir/authorized_keys" || echo "$deploy_key" >> "$ssh_dir/authorized_keys"
chown "$deploy_user:$deploy_user" "$ssh_dir/authorized_keys"; chmod 600 "$ssh_dir/authorized_keys"
cat > /etc/ssh/sshd_config.d/99-$name.conf <<'EOF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
EOF
sshd -t
systemctl try-reload-or-restart ssh

say "Cloudflare Origin certificate"
install -d -m 755 "$ssl_dir"
read_pem() {  # reads pasted lines up to the END line
    local out="$1" line
    : > "$out"
    while IFS= read -r line; do
        line="${line%$'\r'}"
        printf '%s\n' "$line" >> "$out"
        [[ "$line" == "-----END "* ]] && break
    done
}
if [ -s "$ssl_dir/origin.pem" ] && [ -s "$ssl_dir/origin.key" ]; then
    echo "Already installed; delete $ssl_dir/origin.* and run again to replace it."
else
    echo "Cloudflare → conquestcoaching.io → SSL/TLS → Origin Server → Create Certificate (keep the defaults)."
    echo "Paste the ORIGIN CERTIFICATE (from -----BEGIN CERTIFICATE----- to -----END CERTIFICATE-----):"
    read_pem "$ssl_dir/origin.pem" < /dev/tty
    echo "Now paste the PRIVATE KEY (from -----BEGIN PRIVATE KEY----- to -----END PRIVATE KEY-----):"
    install -m 600 /dev/null "$ssl_dir/origin.key"
    read_pem "$ssl_dir/origin.key" < /dev/tty
    openssl x509 -in "$ssl_dir/origin.pem" -noout 2>/dev/null || { rm -f "$ssl_dir"/origin.*; fail "That certificate didn't read; run the script again."; }
    openssl pkey -in "$ssl_dir/origin.key" -noout 2>/dev/null || { rm -f "$ssl_dir"/origin.*; fail "That private key didn't read; run the script again."; }
    [ "$(openssl x509 -in "$ssl_dir/origin.pem" -noout -pubkey)" = "$(openssl pkey -in "$ssl_dir/origin.key" -pubout)" ] \
        || { rm -f "$ssl_dir"/origin.*; fail "The key doesn't belong to that certificate; run the script again."; }
    echo "Certificate installed."
fi
chmod 644 "$ssl_dir/origin.pem"; chmod 600 "$ssl_dir/origin.key"

say "Cloudflare IP ranges"
cf_v4="$(curl -fsSL https://www.cloudflare.com/ips-v4)"
cf_v6="$(curl -fsSL https://www.cloudflare.com/ips-v6)"
[ -n "$cf_v4" ] || fail "Couldn't download Cloudflare's IP list"

say "Nginx"
{
    echo "# visitors' real IPs: only Cloudflare reaches this server, and it sends them in CF-Connecting-IP"
    for range in $cf_v4 $cf_v6; do echo "set_real_ip_from $range;"; done
    echo "real_ip_header CF-Connecting-IP;"
} > /etc/nginx/conf.d/cloudflare-real-ip.conf
cat > /etc/nginx/sites-available/$name <<EOF
# anything not addressed to the site is refused
server {
    listen 443 ssl default_server;
    listen [::]:443 ssl default_server;
    ssl_reject_handshake on;
}

server {
    listen 443 ssl;
    listen [::]:443 ssl;
    http2 on;
    server_name $domain www.$domain;
    ssl_certificate     $ssl_dir/origin.pem;
    ssl_certificate_key $ssl_dir/origin.key;

    location / {
        proxy_pass http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        # the visitor's address (from CF-Connecting-IP above), not Cloudflare's
        proxy_set_header X-Forwarded-For \$remote_addr;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header Connection "";
    }
}
EOF
ln -sfn /etc/nginx/sites-available/$name /etc/nginx/sites-enabled/$name
rm -f /etc/nginx/sites-enabled/default
nginx -t
systemctl enable nginx
systemctl reload nginx || systemctl restart nginx

say "Firewall: SSH from anywhere (keys only), HTTPS only from Cloudflare"
ufw --force reset >/dev/null
ufw default deny incoming
ufw default allow outgoing
ufw allow 22/tcp
for range in $cf_v4 $cf_v6; do ufw allow proto tcp from "$range" to any port 443 >/dev/null; done
ufw --force enable

say "Folders and daily database backups (kept 14 days)"
install -d -m 755 /opt/$name /opt/$name/releases
install -d -m 700 /etc/$name /var/backups/$name
cat > /etc/cron.d/$name-backup <<EOF
0 4 * * * root docker exec ${name}_postgres pg_dump -U $name -d $name -Fc > /var/backups/$name/pg-\$(date +\%F).dump && find /var/backups/$name -name 'pg-*.dump' -mtime +14 -delete
EOF

say "Done"
echo "This server's SSH fingerprint (compare it with the one Claude gave you):"
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
