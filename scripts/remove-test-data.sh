#!/usr/bin/env bash
# Lists, and with --apply deletes, the rows the integration tests used to leave in the development
# database. See remove-test-data.sql for what counts as test data.
#
#   scripts/remove-test-data.sh            # list only
#   scripts/remove-test-data.sh --apply    # delete, in one transaction
#
# Runs psql inside the Postgres container, with the password the container was started with.
# ARCHERY_POSTGRES_CONTAINER (default archery-postgres) and ARCHERY_DATABASE (default db) override the target.
set -euo pipefail

container="${ARCHERY_POSTGRES_CONTAINER:-archery-postgres}"
database="${ARCHERY_DATABASE:-db}"
apply=0

case "${1:-}" in
  "") ;;
  --apply) apply=1 ;;
  *) echo "usage: $0 [--apply]" >&2; exit 2 ;;
esac

engine=docker
command -v docker >/dev/null 2>&1 || engine=podman

if ! "$engine" container inspect "$container" >/dev/null 2>&1; then
  echo "Container '$container' isn't running. Start the app (aspire run) first." >&2
  exit 1
fi

echo "Database '$database' in container '$container'"
"$engine" exec -i -e PGDATABASE="$database" "$container" \
  sh -c 'PGPASSWORD="$POSTGRES_PASSWORD" psql -U postgres -X -q -v apply="$1"' sh "$apply" \
  < "$(dirname "$0")/remove-test-data.sql"
