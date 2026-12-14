#!/usr/bin/env bash
# Daily logical dump of the game database (cron, installed by server-setup.sh).
# Keeps the last 14 dumps in /opt/valeygalaxy/backups. Restore:
#   gunzip -c FILE.sql.gz | vg exec -T postgres psql -U game -d game
set -euo pipefail
DIR=/opt/valeygalaxy/backups
mkdir -p "$DIR"
FILE="$DIR/game-$(date +%Y%m%d-%H%M%S).sql.gz"
/usr/local/bin/vg exec -T postgres pg_dump -U game -d game --no-owner | gzip > "$FILE.part"
mv "$FILE.part" "$FILE"
ls -1t "$DIR"/game-*.sql.gz | tail -n +15 | xargs -r rm -f
echo "Backup: $FILE"
