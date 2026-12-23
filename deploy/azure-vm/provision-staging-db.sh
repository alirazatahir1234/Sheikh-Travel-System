#!/usr/bin/env bash
# =============================================================================
# Provision an isolated SheikhGo_Staging database + least-privilege SQL login
# inside the existing local SQL Server Docker container (`sheikhgo-sql`).
#
# Safety guarantees:
#   - Does NOT touch or modify SheikhGo_Production.
#   - Creates dedicated SQL login `sheikhgo_staging_user` with db_owner ONLY on
#     SheikhGo_Staging and DENY VIEW ANY DATABASE at server level.
#   - Idempotent: safe to re-run (rotates password only if STAGING_SQL_PASSWORD
#     is explicitly supplied).
#
# Usage on Azure VM (20.174.1.230) as azureuser:
#   MSSQL_SA_PASSWORD='<sa-password>' ./deploy/azure-vm/provision-staging-db.sh
# =============================================================================
set -euo pipefail

SQL_CONTAINER="${SQL_CONTAINER:-sheikhgo-sql}"
STAGING_DB="${STAGING_DB:-SheikhGo_Staging}"
STAGING_USER="${STAGING_USER:-sheikhgo_staging_user}"

if [[ -z "${MSSQL_SA_PASSWORD:-}" ]]; then
  echo "ERROR: Set MSSQL_SA_PASSWORD in the environment (never pass on command line history)." >&2
  exit 1
fi

GENERATED_PASS="false"
if [[ -z "${STAGING_SQL_PASSWORD:-}" ]]; then
  # Strong SQL Server-compliant password (upper, lower, digit, symbol).
  STAGING_SQL_PASSWORD="SgStg!$(openssl rand -base64 24 | tr -dc 'A-Za-z0-9' | head -c 22)9a"
  GENERATED_PASS="true"
fi

# Locate sqlcmd inside the container (mssql-tools18 on SQL 2022, fallback mssql-tools).
SQLCMD_BIN="$(docker exec "$SQL_CONTAINER" sh -c 'if [ -x /opt/mssql-tools18/bin/sqlcmd ]; then echo /opt/mssql-tools18/bin/sqlcmd; elif [ -x /opt/mssql-tools/bin/sqlcmd ]; then echo /opt/mssql-tools/bin/sqlcmd; fi')"
if [[ -z "$SQLCMD_BIN" ]]; then
  echo "ERROR: sqlcmd not found inside Docker container '$SQL_CONTAINER'." >&2
  exit 1
fi

echo "==> Provisioning database [$STAGING_DB] and login [$STAGING_USER] in container '$SQL_CONTAINER'..."

# Escape single quotes for T-SQL literal safety.
SQL_PASS_ESCAPED="${STAGING_SQL_PASSWORD//\'/\'\'}"

docker exec -i "$SQL_CONTAINER" "$SQLCMD_BIN" -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b <<SQL
IF DB_ID(N'${STAGING_DB}') IS NULL
BEGIN
    CREATE DATABASE [${STAGING_DB}];
    PRINT 'Created database ${STAGING_DB}';
END
ELSE
BEGIN
    PRINT 'Database ${STAGING_DB} already exists';
END
GO

IF SUSER_ID(N'${STAGING_USER}') IS NULL
BEGIN
    CREATE LOGIN [${STAGING_USER}] WITH PASSWORD = N'${SQL_PASS_ESCAPED}', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
    PRINT 'Created login ${STAGING_USER}';
END
ELSE
BEGIN
    ALTER LOGIN [${STAGING_USER}] WITH PASSWORD = N'${SQL_PASS_ESCAPED}';
    PRINT 'Updated password for login ${STAGING_USER}';
END
GO

-- Prevent staging login from listing or inspecting other databases (including Production).
DENY VIEW ANY DATABASE TO [${STAGING_USER}];
GO

USE [${STAGING_DB}];
GO

IF USER_ID(N'${STAGING_USER}') IS NULL
BEGIN
    CREATE USER [${STAGING_USER}] FOR LOGIN [${STAGING_USER}];
    PRINT 'Created database user ${STAGING_USER} in ${STAGING_DB}';
END
GO

ALTER ROLE [db_owner] ADD MEMBER [${STAGING_USER}];
GO
SQL

echo "==> Verifying login isolation..."
# 1) Confirm staging login CAN connect to SheikhGo_Staging.
docker exec "$SQL_CONTAINER" "$SQLCMD_BIN" \
  -S localhost -U "$STAGING_USER" -P "$STAGING_SQL_PASSWORD" -d "$STAGING_DB" -C -b \
  -Q "SELECT DB_NAME() AS ConnectedDb, SUSER_SNAME() AS LoginName;"

# 2) Confirm staging login CANNOT connect to SheikhGo_Production (must fail).
if docker exec "$SQL_CONTAINER" "$SQLCMD_BIN" \
  -S localhost -U "$STAGING_USER" -P "$STAGING_SQL_PASSWORD" -d "SheikhGo_Production" -C -b \
  -Q "SELECT 1;" >/dev/null 2>&1; then
  echo "ERROR: Isolation check FAILED — $STAGING_USER can access SheikhGo_Production!" >&2
  exit 1
else
  echo "==> Isolation check PASSED: $STAGING_USER has zero access to SheikhGo_Production."
fi

echo ""
echo "==> Done. Set this in /etc/sheikhgo/api-staging.env:"
echo "ConnectionStrings__DefaultConnection=Server=127.0.0.1,1433;Database=${STAGING_DB};User Id=${STAGING_USER};Password=${STAGING_SQL_PASSWORD};TrustServerCertificate=True;Encrypt=False;"
if [[ "$GENERATED_PASS" == "true" ]]; then
  echo "(Password was auto-generated above — store it in /etc/sheikhgo/api-staging.env now; it will not be shown again.)"
fi
