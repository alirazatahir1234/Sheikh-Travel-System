using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Gives the fuel sensor and fuel config permissions to the roles that hold them in
/// <see cref="TenantRolePermissionTemplates"/>, in every existing company, and to SUPER_ADMIN in the platform company.
/// <see cref="FuelManagementFoundationMigration"/> created the permissions but granted them to nobody.
/// Idempotent and additive; it never removes a grant.
/// </summary>
public static class FuelPermissionGrantsMigration
{
    private static readonly string[] Codes =
    [
        FinancePermissions.FuelSensorView,
        FinancePermissions.FuelSensorManage,
        FinancePermissions.FuelConfigManage
    ];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        foreach (var (roleCode, permissions) in TenantRolePermissionTemplates.StandardRoles)
        {
            await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
                connection, roleCode, Codes.Intersect(permissions), cancellationToken);
        }

        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, PlatformRoles.SuperAdmin, Codes, cancellationToken);

        logger.LogInformation("FuelPermissionGrantsMigration applied (fuel sensor and fuel config grants per role template).");
    }
}
