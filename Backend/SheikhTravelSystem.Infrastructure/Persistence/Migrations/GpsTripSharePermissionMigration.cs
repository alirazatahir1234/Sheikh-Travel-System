using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Adds Gps.TripShare (create a public trip playback link) and grants it to the roles that run the
/// fleet: OWNER / TENANT_ADMIN / SUPER_ADMIN / FLEET_MANAGER / DISPATCHER / GPS_OPERATOR.
/// GPS.View alone (PLATFORM_AUDITOR, DRIVER, ACCOUNTANT…) no longer creates links. Idempotent.
/// </summary>
public static class GpsTripSharePermissionMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT CASE WHEN OBJECT_ID(N'Permissions', N'U') IS NOT NULL AND OBJECT_ID(N'RolePermissions', N'U') IS NOT NULL THEN 1 ELSE 0 END",
                cancellationToken: cancellationToken)) != 1)
            return;

        var granted = await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
                INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                VALUES (N'GPS', @Code, N'Create a signed, time-limited public link to one trip''s playback');

            INSERT INTO RolePermissions (RoleId, PermissionId)
            SELECT DISTINCT r.Id, p.Id
            FROM Roles r
            CROSS JOIN Permissions p
            WHERE p.PermissionCode = @Code
              AND UPPER(r.Code) IN (N'OWNER', N'TENANT_ADMIN', N'SUPER_ADMIN', N'FLEET_MANAGER', N'DISPATCHER', N'GPS_OPERATOR')
              AND NOT EXISTS (SELECT 1 FROM RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = p.Id);
            """,
            new { Code = GpsPermissions.TripShare },
            cancellationToken: cancellationToken));

        logger.LogInformation("GpsTripSharePermissionMigration applied ({Rows} row(s) affected).", granted);
    }
}
