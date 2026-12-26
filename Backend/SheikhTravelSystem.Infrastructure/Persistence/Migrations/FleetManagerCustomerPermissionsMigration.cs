using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Grants Customer.View / Customer.Create / Customer.Update to every tenant's
/// FLEET_MANAGER role so fleet managers can register and edit customers from
/// the ERP. Matches the FleetManager template in TenantRolePermissionTemplates.
/// </summary>
public static class FleetManagerCustomerPermissionsMigration
{
    private static readonly string[] Permissions =
    [
        "Customer.View",
        "Customer.Create",
        "Customer.Update"
    ];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection,
            "FLEET_MANAGER",
            Permissions,
            cancellationToken);

        logger.LogInformation("FleetManagerCustomerPermissionsMigration applied successfully.");
    }
}
