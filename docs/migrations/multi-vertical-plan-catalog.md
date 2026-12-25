# Multi-Vertical Plan Catalog — Migration Review

Review-only SQL script for `MultiVerticalPlanCatalogMigration`
(`Backend/SheikhTravelSystem.Infrastructure/Persistence/Migrations/MultiVerticalPlanCatalogMigration.cs`).
This document is for inspection; **nothing runs until the migration host executes the registered
step**, and the user has not authorised that execution yet.

## What the migration does

1. Adds two nullable columns to `SubscriptionPlanVersions` (`VerticalCode`, `IncludedVerticalsJson`)
   and two to `Modules` (`OwningVerticalCode`, `Band`). `Band` carries a non-null default
   (`'VerticalOwned'`) so existing rows read as vertical-owned and the backfill step reclassifies
   Platform / Shared modules.
2. Backfills the four seeded plans (STARTER, RENTAL, PRO, ENTERPRISE) with their vertical codes.
   STARTER → Fleet Tracking; RENTAL → Vehicle Rental; PRO → Enterprise (composes
   Fleet Tracking + Rental + Travel & Visa, which matches its existing module set); ENTERPRISE →
   Enterprise composing all four verticals.
3. Backfills every known module in `TenantModuleCatalog.All` with its `Band` and
   `OwningVerticalCode`. Alert-type modules (`ALERT_*`) are matched by a `LIKE` pattern and routed
   to Fleet Tracking.

## Non-destructive guarantees

- Every schema change uses `ALTER TABLE ... ADD` guarded by `INFORMATION_SCHEMA.COLUMNS`. No
  `DROP`, no `ALTER COLUMN`, no `CREATE INDEX` that could rebuild data.
- Every backfill `UPDATE` targets only rows where the new column is still NULL (or still carries
  the default `'VerticalOwned'`). A Super Admin's manual tag is never overwritten.
- No existing column is altered; no existing row is removed; no FK or unique constraint is added.
- Re-running the migration is a no-op. Safe inside the host's idempotent migration pipeline.

## Exact SQL emitted

```sql
-- 1. Schema additions
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'SubscriptionPlanVersions' AND COLUMN_NAME = 'VerticalCode')
    ALTER TABLE [SubscriptionPlanVersions] ADD [VerticalCode] NVARCHAR(32) NULL;

IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'SubscriptionPlanVersions' AND COLUMN_NAME = 'IncludedVerticalsJson')
    ALTER TABLE [SubscriptionPlanVersions] ADD [IncludedVerticalsJson] NVARCHAR(512) NULL;

IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'Modules' AND COLUMN_NAME = 'OwningVerticalCode')
    ALTER TABLE [Modules] ADD [OwningVerticalCode] NVARCHAR(32) NULL;

IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'Modules' AND COLUMN_NAME = 'Band')
    ALTER TABLE [Modules] ADD [Band] NVARCHAR(16) NOT NULL
        CONSTRAINT DF_Modules_Band DEFAULT N'VerticalOwned';

-- 2. Plan-version backfill (per PlanCode, only when VerticalCode IS NULL)
UPDATE dbo.SubscriptionPlanVersions
SET VerticalCode = N'FLEET_TRACKING',
    IncludedVerticalsJson = NULL
WHERE PlanCode = N'STARTER' AND VerticalCode IS NULL;

UPDATE dbo.SubscriptionPlanVersions
SET VerticalCode = N'RENTAL',
    IncludedVerticalsJson = NULL
WHERE PlanCode = N'RENTAL' AND VerticalCode IS NULL;

UPDATE dbo.SubscriptionPlanVersions
SET VerticalCode = N'ENTERPRISE',
    IncludedVerticalsJson = N'["FLEET_TRACKING","RENTAL","TRAVEL_VISA"]'
WHERE PlanCode = N'PRO' AND VerticalCode IS NULL;

UPDATE dbo.SubscriptionPlanVersions
SET VerticalCode = N'ENTERPRISE',
    IncludedVerticalsJson = N'["FLEET_TRACKING","RENTAL","TRAVEL_VISA","CARGO"]'
WHERE PlanCode = N'ENTERPRISE' AND VerticalCode IS NULL;

-- 3. Module backfill (per module code, only when still unclassified)
-- Platform shell
UPDATE dbo.Modules SET Band = N'Platform', OwningVerticalCode = NULL
WHERE ModuleCode = N'DASHBOARD' AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;

UPDATE dbo.Modules SET Band = N'Platform', OwningVerticalCode = NULL
WHERE ModuleCode = N'ACCESS'    AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;

-- Shared
UPDATE dbo.Modules SET Band = N'Shared', OwningVerticalCode = NULL
WHERE ModuleCode IN (N'CRM', N'FINANCE', N'HR', N'ANALYTICS', N'AI')
  AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;
-- (One statement per module; see migration source. Grouped here for brevity.)

-- Fleet Tracking vertical
UPDATE dbo.Modules SET Band = N'VerticalOwned', OwningVerticalCode = N'FLEET_TRACKING'
WHERE ModuleCode IN (N'GPS', N'FLEET', N'ALERTS')
  AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;

-- Vehicle Rental vertical
UPDATE dbo.Modules SET Band = N'VerticalOwned', OwningVerticalCode = N'RENTAL'
WHERE ModuleCode = N'RENTAL'
  AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;

-- Travel & Visa vertical
UPDATE dbo.Modules SET Band = N'VerticalOwned', OwningVerticalCode = N'TRAVEL_VISA'
WHERE ModuleCode IN (N'TRAVEL_AGENCY', N'TRAVEL', N'BOOKINGS')
  AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;

-- Cargo & Logistics vertical
UPDATE dbo.Modules SET Band = N'VerticalOwned', OwningVerticalCode = N'CARGO'
WHERE ModuleCode = N'CARGO_CLEARANCE'
  AND Band = N'VerticalOwned' AND OwningVerticalCode IS NULL;

-- Every ALERT_* module belongs to Fleet Tracking (child of ALERTS)
UPDATE dbo.Modules
SET Band = N'VerticalOwned', OwningVerticalCode = N'FLEET_TRACKING'
WHERE ModuleCode LIKE N'ALERT[_]%'
  AND OwningVerticalCode IS NULL;
```

> Note: for brevity the Shared-module block above groups five codes into one `IN` list. The migration
> emits one `UPDATE` per module code with the same guard — functionally identical, easier to read in
> the C# source.

## Upgrade

1. Merge Chunk B.2 (this commit) and Chunk B.1 (`dc013551`) to the branch you want to deploy.
2. Start the API against the target database. The host's migration runner picks up
   `MultiVerticalPlanCatalogMigration` by name from `DatabaseMigrationRegistry` and applies it
   between `VehicleRentalPlanAndSidebarMigration` and `FleetAssignmentRepairMigration`.
3. Verify (any of):
   - `SELECT PlanCode, VerticalCode, IncludedVerticalsJson FROM SubscriptionPlanVersions ORDER BY PlanCode, Version;`
   - `SELECT ModuleCode, Band, OwningVerticalCode FROM Modules ORDER BY Band, OwningVerticalCode, ModuleCode;`
   - API log line: `MultiVerticalPlanCatalogMigration applied ({Plans} plan versions tagged, {Modules} modules tagged).`

## Rollback

The new columns are not yet read by any entitlement / endpoint path (B.3 and B.4 are not landed),
so dropping them is safe as long as neither of those is in production.

```sql
-- Only the SELECTs in Chunk B.2 depend on these; no code outside the migration writes them yet.
ALTER TABLE SubscriptionPlanVersions DROP COLUMN VerticalCode;
ALTER TABLE SubscriptionPlanVersions DROP COLUMN IncludedVerticalsJson;
ALTER TABLE Modules DROP COLUMN OwningVerticalCode;
ALTER TABLE Modules DROP CONSTRAINT DF_Modules_Band;
ALTER TABLE Modules DROP COLUMN Band;
```

Also remove the `M("MultiVerticalPlanCatalogMigration", …)` line in
`Backend/SheikhTravelSystem.Infrastructure/Persistence/Migrations/DatabaseMigrationRegistry.cs`
so the host does not re-apply it on the next boot.

## Risks and mitigations

| Risk | Mitigation |
|---|---|
| A Super Admin created a plan whose `PlanCode` is unknown to the backfill map. | Row is left with `VerticalCode = NULL`; the Super Admin picks a vertical in the Plan Editor once Chunk C lands. |
| The `Modules` table already had `Band` / `OwningVerticalCode` added by another branch. | `IF NOT EXISTS` guards skip the `ALTER` on both. |
| Backfill is re-run after a Super Admin's manual override. | `UPDATE` is guarded by `VerticalCode IS NULL` / `OwningVerticalCode IS NULL`, so manual edits are preserved. |
| Live DB touched accidentally. | Migration is registered but runs only when the API starts against that DB. Chunk B.2 landing does not itself trigger execution. |
