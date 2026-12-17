#!/usr/bin/env bash
# Installs the settings sent on stdin, unpacks a release next to the previous ones, switches the "current" symlink,
# restarts the service, and switches back (settings too) if the new release doesn't pass /healthz.
set -euo pipefail

name=arenaboost
release="$1"   # commit sha
bundle="$2"    # uploaded tarball
app_dir=/opt/$name
releases="$app_dir/releases"
env_file=/etc/$name/$name.env
health_url=http://127.0.0.1:5000/healthz
keep=5

# the settings file arrives on stdin (built by write-env.sh from GitHub secrets); read it before anything else does
mkdir -p -m 700 "/etc/$name"
new_env="$(mktemp "/etc/$name/.env.XXXXXX")"
trap 'rm -f "$new_env"' EXIT
cat > "$new_env"
grep -q '^ConnectionStrings__Postgres=' "$new_env" || { echo "no settings arrived on stdin - see deploy/README.md" >&2; exit 1; }
chmod 600 "$new_env"
# kept so a rollback also gets the settings it ran with
[ -f "$env_file" ] && cp -p "$env_file" "$env_file.previous"
mv -f "$new_env" "$env_file"

target="$releases/$release"
rm -rf "$target"; mkdir -p "$target"
tar -xzf "$bundle" -C "$target"; rm -f "$bundle"
chmod +x "$target/app/"*.Server

# postgres; "up" leaves the container alone when the compose file hasn't changed
mkdir -p "$app_dir/compose"
cp "$target/deploy/docker-compose.yml" "$app_dir/compose/docker-compose.yml"
docker compose -f "$app_dir/compose/docker-compose.yml" --env-file "$env_file" up -d --wait --wait-timeout 300

if ! cmp -s "$target/deploy/$name.service" "/etc/systemd/system/$name.service"; then
    cp "$target/deploy/$name.service" "/etc/systemd/system/$name.service"
    systemctl daemon-reload
    systemctl enable "$name"
fi

previous="$(readlink -f "$app_dir/current" || true)"

switch_to() {
    ln -sfn "$1" "$app_dir/current.tmp"
    mv -Tf "$app_dir/current.tmp" "$app_dir/current"
    systemctl restart "$name"
}

healthy() {
    for _ in $(seq 1 60); do
        curl -fsS -o /dev/null "$health_url" && return 0
        sleep 2
    done
    return 1
}

switch_to "$target"
if healthy; then
    echo "deployed $release"
else
    echo "release $release did not come up:" >&2
    journalctl -u "$name" -n 100 --no-pager >&2 || true
    if [ -n "$previous" ] && [ -d "$previous" ] && [ "$previous" != "$target" ]; then
        echo "rolling back to $previous" >&2
        [ -f "$env_file.previous" ] && cp -p "$env_file.previous" "$env_file"
        switch_to "$previous"
        healthy && echo "rollback is up" >&2 || echo "rollback did not come up either" >&2
    fi
    exit 1
fi

# keep the newest $keep releases, never the live one
ls -1dt "$releases"/*/ | tail -n +$((keep + 1)) | while read -r old; do
    [ "$(readlink -f "$old")" = "$(readlink -f "$app_dir/current")" ] || rm -rf "$old"
done
