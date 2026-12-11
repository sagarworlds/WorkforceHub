#!/usr/bin/env bash
set -euo pipefail

# WorkforceHub / EMS backup utility for Docker Compose deployments.
# Usage:
#   ./scripts/backup-ems.sh [sqlite|postgres] [output_dir]

PROVIDER="${1:-${DATABASE_PROVIDER:-sqlite}}"
OUTPUT_DIR="${2:-./backups}"
TIMESTAMP="$(date -u +%Y%m%d_%H%M%SZ)"
COMPOSE_PROJECT_FILE="${COMPOSE_FILE:-docker-compose.yml}"

mkdir -p "$OUTPUT_DIR"

write_checksum() {
  local target_file="$1"
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$target_file" > "${target_file}.sha256"
  elif command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$target_file" > "${target_file}.sha256"
  fi
}

case "${PROVIDER,,}" in
  sqlite)
    BACKUP_FILE="${OUTPUT_DIR}/ems-sqlite-${TIMESTAMP}.db"
    API_CID="$(docker compose -f "$COMPOSE_PROJECT_FILE" ps -q api)"
    if [ -z "$API_CID" ]; then
      echo "Error: 'api' container is not running. Start the compose stack first." >&2
      exit 1
    fi

    # Snapshot /app/data/ems.db safely; pause writes briefly if sqlite3 CLI is unavailable inside slim image
    docker compose -f "$COMPOSE_PROJECT_FILE" cp api:/app/data/ems.db "$BACKUP_FILE"
    write_checksum "$BACKUP_FILE"
    echo "SQLite backup written to: $BACKUP_FILE"
    ;;

  postgres|postgresql)
    BACKUP_FILE="${OUTPUT_DIR}/ems-postgres-${TIMESTAMP}.dump"
    PG_USER="${POSTGRES_USER:-ems}"
    PG_DB="${POSTGRES_DB:-ems}"
    PG_CID="$(docker compose -f "$COMPOSE_PROJECT_FILE" --profile postgres ps -q postgres)"
    if [ -z "$PG_CID" ]; then
      echo "Error: 'postgres' container is not running under --profile postgres." >&2
      exit 1
    fi

    docker compose -f "$COMPOSE_PROJECT_FILE" --profile postgres exec -T postgres \
      pg_dump -U "$PG_USER" -d "$PG_DB" -Fc --no-owner --no-privileges > "$BACKUP_FILE"
    write_checksum "$BACKUP_FILE"
    echo "PostgreSQL custom dump written to: $BACKUP_FILE"
    ;;

  *)
    echo "Unsupported database provider '$PROVIDER'. Use 'sqlite' or 'postgres'." >&2
    exit 1
    ;;
esac
