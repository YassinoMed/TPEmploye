#!/bin/sh
# Restores a SQLite database from an archive produced by backup-sqlite.sh.
#
# Environment variables:
#   DB_PATH       path of the database to overwrite
#   ARCHIVE       path of the archive to restore
#
# The archive can also be given as the first positional argument.
set -eu

DB_PATH="${DB_PATH:-/app/data/employee_management.db}"
ARCHIVE="${ARCHIVE:-${1:-}}"

if [ -z "$ARCHIVE" ]; then
    echo "Usage: restore-sqlite.sh <archive.db.gz>" >&2
    exit 1
fi

if [ ! -f "$ARCHIVE" ]; then
    echo "The archive '$ARCHIVE' does not exist." >&2
    exit 1
fi

workdir="$(mktemp -d)"
trap 'rm -rf "$workdir"' EXIT

gzip -dc "$ARCHIVE" > "$workdir/restored.db"

integrity="$(sqlite3 "$workdir/restored.db" 'PRAGMA integrity_check;')"
if [ "$integrity" != "ok" ]; then
    echo "The archive '$ARCHIVE' is corrupted (integrity check: $integrity)." >&2
    exit 1
fi

# The previous database is kept aside so the restoration can be undone.
if [ -f "$DB_PATH" ]; then
    mv "$DB_PATH" "$DB_PATH.replaced-$(date -u '+%Y%m%dT%H%M%SZ')"
fi

mkdir -p "$(dirname "$DB_PATH")"
cp "$workdir/restored.db" "$DB_PATH"

echo "Database restored from '$ARCHIVE' into '$DB_PATH'."
