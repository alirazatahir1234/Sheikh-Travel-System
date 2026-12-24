using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// A company holds only the modules the platform assigned to it.
/// 1) CARGO_CLEARANCE leaves every subscription plan (it was put into PRO / ENTERPRISE by
///    <see cref="CargoClearancePlanGrantMigration"/>), so Cargo comes only from a per-company choice.
/// 2) A company that already has Cargo records keeps Cargo through an AddModule override.
/// 3) Every other company on a managed plan loses its CARGO_CLEARANCE module row.
/// 4) The permissions of opt-in modules (<see cref="ModulePermissionGrants"/>) are removed from every role
///    of a company that does not have the module (<see cref="CargoClearanceFoundationMigration"/> had
///    granted Cargo.* to the administrator roles of all companies). The platform tenant is never touched.
/// Idempotent.
/// </summary>
public static class ModuleAssignmentPermissionCleanupMigration
{
    private const string Cargo = TenantModuleCatalog.CargoClearanceModuleCode;

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        async Task<bool> Exists(string sql) =>
            await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, cancellationToken: cancellationToken)) == 1;

        // ── 1) Cargo out of the plans ────────────────────────────────────────
        var planVersionRows = 0;
        if (await Exists("SELECT CASE WHEN OBJECT_ID(N'dbo.SubscriptionPlanVersionModules', N'U') IS NOT NULL THEN 1 ELSE 0 END"))
        {
            planVersionRows = await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM dbo.SubscriptionPlanVersionModules WHERE ModuleCode = @Cargo AND IsAddOn = 0;",
                new { Cargo }, cancellationToken: cancellationToken));
        }

        var plansUpdated = 0;
        if (await Exists("""
                SELECT CASE WHEN OBJECT_ID(N'dbo.SubscriptionPlans', N'U') IS NOT NULL
                             AND COL_LENGTH('dbo.SubscriptionPlans', 'DefaultModuleCodesJson') IS NOT NULL
                       THEN 1 ELSE 0 END
                """))
        {
            var plans = (await connection.QueryAsync<(string Code, string? Json)>(new CommandDefinition(
                "SELECT SubscriptionCode AS Code, DefaultModuleCodesJson AS Json FROM dbo.SubscriptionPlans;",
                cancellationToken: cancellationToken))).ToList();

            foreach (var (code, json) in plans)
            {
                var modules = SubscriptionPlanCatalog.ParseModuleCodes(json);
                if (!modules.Contains(Cargo, StringComparer.OrdinalIgnoreCase)) continue;

                var kept = modules.Where(m => !string.Equals(m, Cargo, StringComparison.OrdinalIgnoreCase));
                plansUpdated += await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE dbo.SubscriptionPlans SET DefaultModuleCodesJson = @Json WHERE SubscriptionCode = @Code;",
                    new { Code = code, Json = SubscriptionPlanCatalog.SerializeModuleCodes(kept) },
                    cancellationToken: cancellationToken));
            }
        }

        var hasModuleTables = await Exists("""
            SELECT CASE WHEN OBJECT_ID(N'dbo.TenantModules', N'U') IS NOT NULL
                         AND OBJECT_ID(N'dbo.Modules', N'U') IS NOT NULL
                   THEN 1 ELSE 0 END
            """);
        var hasManagedSubscriptions = await Exists("""
            SELECT CASE WHEN OBJECT_ID(N'dbo.TenantSubscriptions', N'U') IS NOT NULL
                         AND COL_LENGTH('dbo.TenantSubscriptions', 'PlanVersionId') IS NOT NULL
                         AND OBJECT_ID(N'dbo.SubscriptionOverrides', N'U') IS NOT NULL
                   THEN 1 ELSE 0 END
            """);

        // ── 2) + 3) Company module rows ──────────────────────────────────────
        var keptByOverride = 0;
        var rowsRemoved = 0;
        if (hasModuleTables && hasManagedSubscriptions)
        {
            if (await Exists("SELECT CASE WHEN OBJECT_ID(N'Cargo.Shipments', N'U') IS NOT NULL AND OBJECT_ID(N'Cargo.Importers', N'U') IS NOT NULL THEN 1 ELSE 0 END"))
            {
                keptByOverride = await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.SubscriptionOverrides (
                        TenantId, Kind, [Key], Value, StartsOn, ExpiresOn, Status, Reason,
                        RequestedByUserId, RequestedByName, RequestedAtUtc, ApprovedByUserId, ApprovedByName, ApprovedAtUtc)
                    SELECT s.TenantId, N'AddModule', @Cargo, NULL, CAST(SYSUTCDATETIME() AS DATE), NULL, N'Active',
                           N'Kept: company already had Cargo records when Cargo left the subscription plans.',
                           NULL, N'System migration', SYSUTCDATETIME(), NULL, N'System migration', SYSUTCDATETIME()
                    FROM dbo.TenantSubscriptions s
                    WHERE s.PlanVersionId IS NOT NULL
                      AND s.TenantId <> @Platform
                      AND EXISTS (
                            SELECT 1 FROM dbo.TenantModules tm
                            INNER JOIN dbo.Modules m ON m.Id = tm.ModuleId AND m.ModuleCode = @Cargo
                            WHERE tm.TenantId = s.TenantId)
                      AND (EXISTS (SELECT 1 FROM Cargo.Shipments x WHERE x.TenantId = s.TenantId)
                           OR EXISTS (SELECT 1 FROM Cargo.Importers x WHERE x.TenantId = s.TenantId))
                      AND NOT EXISTS (
                            SELECT 1 FROM dbo.SubscriptionOverrides o
                            WHERE o.TenantId = s.TenantId AND o.[Key] = @Cargo
                              AND o.Kind IN (N'AddModule', N'RemoveModule') AND o.Status = N'Active');
                    """, new { Cargo, Platform = PlatformTenant.Id }, cancellationToken: cancellationToken));
            }

            var tenants = (await connection.QueryAsync<int>(new CommandDefinition("""
                SELECT DISTINCT s.TenantId
                FROM dbo.TenantSubscriptions s
                INNER JOIN dbo.TenantModules tm ON tm.TenantId = s.TenantId
                INNER JOIN dbo.Modules m ON m.Id = tm.ModuleId AND m.ModuleCode = @Cargo
                WHERE s.PlanVersionId IS NOT NULL
                  AND s.TenantId <> @Platform
                  AND NOT EXISTS (
                        SELECT 1 FROM dbo.SubscriptionOverrides o
                        WHERE o.TenantId = s.TenantId AND o.[Key] = @Cargo AND o.Kind = N'AddModule'
                          AND o.Status = N'Active'
                          AND o.StartsOn <= CAST(SYSUTCDATETIME() AS DATE)
                          AND (o.ExpiresOn IS NULL OR o.ExpiresOn >= CAST(SYSUTCDATETIME() AS DATE)));
                """, new { Cargo, Platform = PlatformTenant.Id }, cancellationToken: cancellationToken))).ToList();

            foreach (var tenantId in tenants)
            {
                rowsRemoved += await connection.ExecuteAsync(new CommandDefinition("""
                    DELETE tm FROM dbo.TenantModules tm
                    INNER JOIN dbo.Modules m ON m.Id = tm.ModuleId AND m.ModuleCode = @Cargo
                    WHERE tm.TenantId = @TenantId;
                    """, new { Cargo, TenantId = tenantId }, cancellationToken: cancellationToken));

                var remaining = (await connection.QueryAsync<string>(new CommandDefinition("""
                    SELECT m.ModuleCode FROM dbo.TenantModules tm
                    INNER JOIN dbo.Modules m ON m.Id = tm.ModuleId
                    WHERE tm.TenantId = @TenantId;
                    """, new { TenantId = tenantId }, cancellationToken: cancellationToken))).ToList();

                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE dbo.Tenants SET EnabledModulesJson = @Json, UpdatedAt = GETUTCDATE() WHERE Id = @TenantId;",
                    new
                    {
                        TenantId = tenantId,
                        Json = TenantModuleCatalog.SerializeLegacyKeys(TenantModuleCatalog.LegacyKeysFromCodes(remaining))
                    },
                    cancellationToken: cancellationToken));
            }
        }

        // ── 4) Opt-in module permissions only where the module is assigned ───
        var grantsRemoved = 0;
        if (hasModuleTables && await Exists("""
                SELECT CASE WHEN OBJECT_ID(N'dbo.Roles', N'U') IS NOT NULL
                             AND OBJECT_ID(N'dbo.Permissions', N'U') IS NOT NULL
                             AND OBJECT_ID(N'dbo.RolePermissions', N'U') IS NOT NULL
                       THEN 1 ELSE 0 END
                """))
        {
            foreach (var module in ModulePermissionGrants.Modules)
            {
                var codes = ModulePermissionGrants.PermissionsFor(module);
                if (codes.Count == 0) continue;

                // Companies with no module rows at all still run on the legacy JSON list; leave them alone.
                grantsRemoved += await connection.ExecuteAsync(new CommandDefinition("""
                    DELETE rp
                    FROM dbo.RolePermissions rp
                    INNER JOIN dbo.Roles r ON r.Id = rp.RoleId
                    INNER JOIN dbo.Permissions p ON p.Id = rp.PermissionId
                    WHERE p.PermissionCode IN @Codes
                      AND r.TenantId <> @Platform
                      AND EXISTS (SELECT 1 FROM dbo.TenantModules any_tm WHERE any_tm.TenantId = r.TenantId)
                      AND NOT EXISTS (
                            SELECT 1 FROM dbo.TenantModules tm
                            INNER JOIN dbo.Modules m ON m.Id = tm.ModuleId AND m.ModuleCode = @Module
                            WHERE tm.TenantId = r.TenantId);
                    """, new { Codes = codes, Module = module, Platform = PlatformTenant.Id },
                    cancellationToken: cancellationToken));
            }
        }

        logger.LogInformation(
            "ModuleAssignmentPermissionCleanupMigration applied: {PlanVersionRows} plan-version rows and {Plans} plans without Cargo; " +
            "{Kept} companies keep Cargo (have records); {RowsRemoved} company Cargo module rows removed; {GrantsRemoved} role grants removed.",
            planVersionRows, plansUpdated, keptByOverride, rowsRemoved, grantsRemoved);
    }
}
