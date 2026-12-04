#!/bin/sh
# Runs the backup script on a fixed interval. The service is meant to be
# started by docker compose.
set -eu

DB_PATH="${DB_PATH:-/app/data/employee_management.db}"
BACKUP_DIR="${BACKUP_DIR:-/app/backups}"
RETENTION_DAYS="${RETENTION_DAYS:-14}"
INTERVAL_SECONDS="${INTERVAL_SECONDS:-86400}"

export DB_PATH BACKUP_DIR RETENTION_DAYS

while true; do
    if ! /opt/scripts/backup-sqlite.sh; then
        echo "The backup failed and will be retried at the next interval." >&2
    fi

    sleep "$INTERVAL_SECONDS"
done
