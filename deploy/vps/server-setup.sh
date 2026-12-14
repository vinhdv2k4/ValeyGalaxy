#!/usr/bin/env bash
# First-time (and repeatable) setup of an Ubuntu 22.04/24.04 or Debian 12 VPS, run as root:
#   bash /opt/valeygalaxy/src/deploy/vps/server-setup.sh [domain]
# Without a domain the server uses <ip>.sslip.io, a free name that resolves to its IP.
# Installs Docker, a firewall (22/80/443), swap, the secrets file, the daily backup, then deploys.
set -euo pipefail
[ "$(id -u)" = 0 ] || { echo "Run as root (sudo -i)." >&2; exit 1; }
APP_DIR=/opt/valeygalaxy
ENV_FILE="$APP_DIR/.env"
HERE="$(cd "$(dirname "$0")" && pwd)"
DOMAIN_ARG="${1:-}"

echo "== Packages and Docker"
export DEBIAN_FRONTEND=noninteractive
apt-get update -qq
apt-get install -y -qq curl ca-certificates openssl ufw cron >/dev/null
if ! command -v docker >/dev/null; then
  curl -fsSL https://get.docker.com | sh
fi
systemctl enable --now docker >/dev/null

echo "== Firewall: SSH, HTTP, HTTPS"
ufw allow OpenSSH >/dev/null
ufw allow 80/tcp >/dev/null
ufw allow 443/tcp >/dev/null
ufw allow 443/udp >/dev/null
ufw --force enable >/dev/null

echo "== Swap (the .NET build needs memory on 1-2 GB servers)"
if ! swapon --show | grep -q .; then
  fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile
  grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

echo "== Secrets file $ENV_FILE"
mkdir -p "$APP_DIR"
if [ ! -f "$ENV_FILE" ]; then
  if [ -z "$DOMAIN_ARG" ]; then
    IP=$(curl -fsS4 --max-time 10 https://api.ipify.org || hostname -I | awk '{print $1}')
    DOMAIN_ARG="$(echo "$IP" | tr . -).sslip.io"
  fi
  ADMIN_PASSWORD="Adm1n-$(openssl rand -hex 10)"
  umask 077
  cat > "$ENV_FILE" <<EOF
# ValeyGalaxy production secrets. Back this file up somewhere safe (password manager).
# Never change SECURITY_HASH_SECRET or POSTGRES_PASSWORD after the first start.
DOMAIN=$DOMAIN_ARG
POSTGRES_PASSWORD=$(openssl rand -hex 24)
SECURITY_HASH_SECRET=$(openssl rand -hex 32)
ADMIN_USERNAME=admin
ADMIN_PASSWORD=$ADMIN_PASSWORD
GAME_MIN_SECONDS_PER_DAY=20
EOF
  echo "Created $ENV_FILE  (admin login: admin / $ADMIN_PASSWORD)"
elif [ -n "$DOMAIN_ARG" ]; then
  sed -i "s/^DOMAIN=.*/DOMAIN=$DOMAIN_ARG/" "$ENV_FILE"
fi
chmod 600 "$ENV_FILE"

echo "== Shortcut: vg <compose command>   (vg ps, vg logs -f api, vg restart api)"
cat > /usr/local/bin/vg <<'EOF'
#!/usr/bin/env bash
exec docker compose --env-file /opt/valeygalaxy/.env -f /opt/valeygalaxy/src/deploy/vps/docker-compose.yml -p valeygalaxy "$@"
EOF
chmod 755 /usr/local/bin/vg

echo "== Daily database backup at 03:30"
install -m 755 "$HERE/backup.sh" /usr/local/bin/valeygalaxy-backup
echo "30 3 * * * root /usr/local/bin/valeygalaxy-backup >> /var/log/valeygalaxy-backup.log 2>&1" > /etc/cron.d/valeygalaxy-backup

echo "== Deploy"
bash "$HERE/deploy.sh"
