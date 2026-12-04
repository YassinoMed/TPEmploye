#!/bin/sh
# Creates a consistent backup of the SQLite database.
#
# The ".backup" command of the SQLite CLI is used instead of a plain file copy:
# it takes a read lock on the source and produces a consistent snapshot even
# while the database is in write-ahead logging mode.
#
# Environment variables:
#   DB_PATH          path of the database to back up
#   BACKUP_DIR       directory where the archives are written
#   RETENTION_DAYS   number of days a backup is kept (default 14)
set -eu

DB_PATH="${DB_PATH:-/app/data/employee_management.db}"
BACKUP_DIR="${BACKUP_DIR:-/app/backups}"
RETENTION_DAYS="${RETENTION_DAYS:-14}"

if [ ! -f "$DB_PATH" ]; then
    echo "The database '$DB_PATH' does not exist yet: nothing to back up." >&2
    exit 0
fi

mkdir -p "$BACKUP_DIR"

timestamp="$(date -u '+%Y%m%dT%H%M%SZ')"
target="$BACKUP_DIR/employee_management-$timestamp.db"

sqlite3 "$DB_PATH" ".backup '$target'"

# The snapshot is switched back to the rollback journal: the write-ahead log
# files are then removed and the archive contains a single self-contained file.
sqlite3 "$target" "PRAGMA journal_mode=DELETE;"
rm -f "$target-wal" "$target-shm"

# The snapshot is verified before it is compressed: a truncated archive is
# useless.
integrity="$(sqlite3 "$target" 'PRAGMA integrity_check;')"
if [ "$integrity" != "ok" ]; then
    echo "The backup '$target' is corrupted (integrity check: $integrity)." >&2
    rm -f "$target"
    exit 1
fi

gzip -f "$target"
chmod 600 "$target.gz"

# The expired archives are purged.
find "$BACKUP_DIR" -name 'employee_management-*.db.gz' -type f -mtime "+$RETENTION_DAYS" -delete

echo "Backup written: $target.gz"
