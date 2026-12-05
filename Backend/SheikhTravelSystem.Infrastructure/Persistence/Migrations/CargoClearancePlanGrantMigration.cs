using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Includes CARGO_CLEARANCE inside PRO and ENTERPRISE subscription plans
/// (removing the "Outside plan" badge) and backfills Cargo.* permissions for enabled tenants.
/// </summary>
public static class CargoClearancePlanGrantMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var hasPlans = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID(N'dbo.SubscriptionPlans', N'U') IS NOT NULL
                         AND COL_LENGTH('dbo.SubscriptionPlans', 'DefaultModuleCodesJson') IS NOT NULL
                   THEN 1 ELSE 0 END
            """, cancellationToken: cancellationToken)) == 1;

        if (hasPlans)
        {
            var plans = (await connection.QueryAsync<(string Code, string? Json)>(new CommandDefinition("""
                SELECT SubscriptionCode AS Code, DefaultModuleCodesJson AS Json
                FROM dbo.SubscriptionPlans
                WHERE SubscriptionCode IN (N'PRO', N'ENTERPRISE');
                """, cancellationToken: cancellationToken))).ToList();

            foreach (var (code, existingJson) in plans)
            {
                var modules = SubscriptionPlanCatalog.ParseModuleCodes(existingJson).ToList();
                if (!modules.Any(m => string.Equals(m, TenantModuleCatalog.CargoClearanceModuleCode, StringComparison.OrdinalIgnoreCase)))
                {
                    modules.Add(TenantModuleCatalog.CargoClearanceModuleCode);
                    var updatedJson = SubscriptionPlanCatalog.SerializeModuleCodes(modules);
                    await connection.ExecuteAsync(new CommandDefinition("""
                        UPDATE dbo.SubscriptionPlans
                        SET DefaultModuleCodesJson = @Json
                        WHERE SubscriptionCode = @Code;
                        """, new { Code = code, Json = updatedJson }, cancellationToken: cancellationToken));
                }
            }
        }

        // Backfill Cargo.* permissions for TENANT_ADMIN / OWNER on any tenant with CARGO_CLEARANCE enabled.
        var hasRolePerms = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID(N'dbo.TenantModules', N'U') IS NOT NULL
                         AND OBJECT_ID(N'dbo.Modules', N'U') IS NOT NULL
                         AND OBJECT_ID(N'dbo.Roles', N'U') IS NOT NULL
                         AND OBJECT_ID(N'dbo.Permissions', N'U') IS NOT NULL
                         AND OBJECT_ID(N'dbo.RolePermissions', N'U') IS NOT NULL
                   THEN 1 ELSE 0 END
            """, cancellationToken: cancellationToken)) == 1;

        if (hasRolePerms)
        {
            foreach (var roleCode in ModulePermissionGrants.Roles)
            {
                foreach (var perm in CargoClearancePermissions.All)
                {
                    await connection.ExecuteAsync(new CommandDefinition("""
                        INSERT INTO RolePermissions (RoleId, PermissionId)
                        SELECT r.Id, p.Id
                        FROM TenantModules tm
                        INNER JOIN Modules m ON m.Id = tm.ModuleId AND m.ModuleCode = N'CARGO_CLEARANCE'
                        INNER JOIN Roles r ON r.TenantId = tm.TenantId AND r.Code = @RoleCode
                        INNER JOIN Permissions p ON p.PermissionCode = @Perm
                        WHERE NOT EXISTS (
                            SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id);
                        """, new { RoleCode = roleCode, Perm = perm }, cancellationToken: cancellationToken));
                }
            }
        }

        logger.LogInformation("CargoClearancePlanGrantMigration applied.");
    }
}
