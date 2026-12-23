#!/usr/bin/env bash
# =============================================================================
# Pre-deployment SQL Server backup with compression + RESTORE VERIFYONLY.
# Runs against the local Docker SQL container (`sheikhgo-sql`) before any
# Production deployment so a known-good restore point always exists.
#
# Usage:
#   MSSQL_SA_PASSWORD='...' ./deploy/azure-vm/backup-db.sh
# Optional env overrides:
#   SQL_CONTAINER=sheikhgo-sql
#   DB_NAME=SheikhGo_Production
#   BACKUP_DIR=/var/opt/mssql/backups
#   HOST_BACKUP_DIR=/opt/sheikhgo-backups/sql
#   RETENTION_DAYS=7
# =============================================================================
set -euo pipefail

SQL_CONTAINER="${SQL_CONTAINER:-sheikhgo-sql}"
DB_NAME="${DB_NAME:-SheikhGo_Production}"
CONTAINER_BACKUP_DIR="${BACKUP_DIR:-/var/opt/mssql/backups}"
HOST_BACKUP_DIR="${HOST_BACKUP_DIR:-/opt/sheikhgo-backups/sql}"
RETENTION_DAYS="${RETENTION_DAYS:-7}"

if [[ -z "${MSSQL_SA_PASSWORD:-}" ]]; then
  echo "ERROR: MSSQL_SA_PASSWORD is required to run pre-deploy DB backup." >&2
  exit 1
fi

SQLCMD_BIN="$(docker exec "$SQL_CONTAINER" sh -c 'if [ -x /opt/mssql-tools18/bin/sqlcmd ]; then echo /opt/mssql-tools18/bin/sqlcmd; elif [ -x /opt/mssql-tools/bin/sqlcmd ]; then echo /opt/mssql-tools/bin/sqlcmd; fi')"
if [[ -z "$SQLCMD_BIN" ]]; then
  echo "ERROR: sqlcmd not found inside container '$SQL_CONTAINER'." >&2
  exit 1
fi

STAMP="$(date -u +%Y%m%d-%H%M%S)"
BAK_NAME="${DB_NAME}_${STAMP}.bak"
CONTAINER_BAK_PATH="${CONTAINER_BACKUP_DIR}/${BAK_NAME}"

echo "==> Backing up [${DB_NAME}] -> ${CONTAINER_BAK_PATH}"
docker exec "$SQL_CONTAINER" mkdir -p "$CONTAINER_BACKUP_DIR"

docker exec "$SQL_CONTAINER" "$SQLCMD_BIN" -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b -Q "
BACKUP DATABASE [${DB_NAME}]
TO DISK = N'${CONTAINER_BAK_PATH}'
WITH FORMAT, INIT, COMPRESSION, CHECKSUM,
     NAME = N'${DB_NAME}-PreDeploy-${STAMP}',
     STATS = 25;
"

echo "==> Verifying backup integrity (RESTORE VERIFYONLY)..."
docker exec "$SQL_CONTAINER" "$SQLCMD_BIN" -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b -Q "
RESTORE VERIFYONLY FROM DISK = N'${CONTAINER_BAK_PATH}' WITH CHECKSUM;
"

# Copy verified backup out of container to host backup directory if writable.
if mkdir -p "$HOST_BACKUP_DIR" 2>/dev/null; then
  docker cp "${SQL_CONTAINER}:${CONTAINER_BAK_PATH}" "${HOST_BACKUP_DIR}/${BAK_NAME}"
  chmod 600 "${HOST_BACKUP_DIR}/${BAK_NAME}" || true
  ls -lh "${HOST_BACKUP_DIR}/${BAK_NAME}"
  # Prune old host backups
  find "$HOST_BACKUP_DIR" -maxdepth 1 -type f -name "${DB_NAME}_*.bak" -mtime "+${RETENTION_DAYS}" -delete 2>/dev/null || true
fi

# Prune old container backups so container disk does not fill up
docker exec "$SQL_CONTAINER" sh -c "find '${CONTAINER_BACKUP_DIR}' -maxdepth 1 -type f -name '${DB_NAME}_*.bak' -mtime +${RETENTION_DAYS} -delete 2>/dev/null || true"

echo "==> Backup verified and complete: ${BAK_NAME}"
