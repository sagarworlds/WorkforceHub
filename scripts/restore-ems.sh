#!/usr/bin/env bash
set -euo pipefail

# WorkforceHub / EMS restore utility for Docker Compose deployments.
# Usage:
#   ./scripts/restore-ems.sh <sqlite|postgres> <backup_file_path>

if [ "$#" -lt 2 ]; then
  echo "Usage: $0 <sqlite|postgres> <backup_file_path>" >&2
  exit 1
fi

PROVIDER="$1"
BACKUP_FILE="$2"
COMPOSE_PROJECT_FILE="${COMPOSE_FILE:-docker-compose.yml}"

if [ ! -f "$BACKUP_FILE" ]; then
  echo "Error: Backup file '$BACKUP_FILE' not found." >&2
  exit 1
fi

if [ -f "${BACKUP_FILE}.sha256" ]; then
  if command -v sha256sum >/dev/null 2>&1; then
    (cd "$(dirname "$BACKUP_FILE")" && sha256sum -c "$(basename "${BACKUP_FILE}.sha256")")
  elif command -v shasum >/dev/null 2>&1; then
    (cd "$(dirname "$BACKUP_FILE")" && shasum -a 256 -c "$(basename "${BACKUP_FILE}.sha256")")
  fi
fi

case "${PROVIDER,,}" in
  sqlite)
    echo "Stopping api service before SQLite restore..."
    docker compose -f "$COMPOSE_PROJECT_FILE" stop api
    docker compose -f "$COMPOSE_PROJECT_FILE" cp "$BACKUP_FILE" api:/app/data/ems.db
    echo "Starting api service..."
    docker compose -f "$COMPOSE_PROJECT_FILE" start api
    ;;

  postgres|postgresql)
    PG_USER="${POSTGRES_USER:-ems}"
    PG_DB="${POSTGRES_DB:-ems}"
    echo "Stopping api service before PostgreSQL restore..."
    docker compose -f "$COMPOSE_PROJECT_FILE" --profile postgres stop api
    docker compose -f "$COMPOSE_PROJECT_FILE" --profile postgres exec -T postgres \
      pg_restore -U "$PG_USER" -d "$PG_DB" --clean --if-exists --no-owner --no-privileges < "$BACKUP_FILE"
    echo "Starting api service..."
    docker compose -f "$COMPOSE_PROJECT_FILE" --profile postgres start api
    ;;

  *)
    echo "Unsupported database provider '$PROVIDER'. Use 'sqlite' or 'postgres'." >&2
    exit 1
    ;;
esac

echo "Restore completed. Verify /api/Auth/session health before routing traffic."
