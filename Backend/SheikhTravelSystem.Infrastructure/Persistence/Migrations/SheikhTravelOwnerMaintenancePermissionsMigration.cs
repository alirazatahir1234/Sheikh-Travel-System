using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SG-25: gives the Sheikh Travel company owner (tenant slug "default", role OWNER) full maintenance access for the
/// Fleet v2 Service screens: report and approve issues, run work orders, manage workshops, vendors and PM programs.
/// Only this one tenant's OWNER role is touched; the OWNER template for other companies stays view + reports.
/// Idempotent and additive (INSERT … NOT EXISTS); it never removes a grant.
/// </summary>
public static class SheikhTravelOwnerMaintenancePermissionsMigration
{
    private const string TenantSlug = "default";
    private const string RoleCode = "OWNER";

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var tenantId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TOP 1 Id FROM Tenants WHERE Slug = @Slug",
            new { Slug = TenantSlug },
            cancellationToken: cancellationToken));

        if (tenantId is null or 0)
        {
            logger.LogWarning("Sheikh Travel tenant (slug={Slug}) not found — owner maintenance grant skipped.", TenantSlug);
            return;
        }

        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, tenantId.Value, RoleCode, MaintenancePermissions.All, cancellationToken);

        logger.LogInformation(
            "Sheikh Travel OWNER role (TenantId={TenantId}) holds all {Count} maintenance permissions.",
            tenantId.Value, MaintenancePermissions.All.Length);
    }
}
