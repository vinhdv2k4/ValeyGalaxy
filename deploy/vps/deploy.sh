#!/usr/bin/env bash
# Build and (re)start the stack from the uploaded source. Safe to run again after every upload:
# the database and the certificates live in docker volumes and are kept.
set -euo pipefail
APP_DIR=/opt/valeygalaxy
SRC="$APP_DIR/src"
ENV_FILE="$APP_DIR/.env"
[ -f "$ENV_FILE" ] || { echo "Missing $ENV_FILE: run server-setup.sh first." >&2; exit 1; }

cd "$SRC"
docker compose --env-file "$ENV_FILE" -f deploy/vps/docker-compose.yml -p valeygalaxy up -d --build --remove-orphans
docker image prune -f >/dev/null

DOMAIN=$(grep -E '^DOMAIN=' "$ENV_FILE" | cut -d= -f2-)
echo "Waiting for https://$DOMAIN/api/health/ready ..."
for i in $(seq 1 60); do
  if curl -fsS --max-time 5 "https://$DOMAIN/api/health/ready" 2>/dev/null | grep -q '"ready"'; then
    echo "READY: https://$DOMAIN/api/health/ready"
    exit 0
  fi
  sleep 5
done
echo "Not ready after 5 minutes. Logs:" >&2
docker compose --env-file "$ENV_FILE" -f deploy/vps/docker-compose.yml -p valeygalaxy logs --tail=80 api caddy >&2
exit 1
