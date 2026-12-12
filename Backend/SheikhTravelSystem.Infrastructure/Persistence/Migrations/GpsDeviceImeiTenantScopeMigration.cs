using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

public static class GpsDeviceImeiTenantScopeMigration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        try
        {
            if (Exists(
                    "SELECT 1 FROM sys.indexes WHERE name = 'UQ_GpsDevices_UniqueId_Active' AND object_id = OBJECT_ID('GpsDevices')",
                    connection))
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "DROP INDEX UQ_GpsDevices_UniqueId_Active ON GpsDevices",
                    cancellationToken: cancellationToken));
            }

            if (!Exists(
                    "SELECT 1 FROM sys.indexes WHERE name = 'UQ_GpsDevices_UniqueId_Tenant_Active' AND object_id = OBJECT_ID('GpsDevices')",
                    connection))
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    CREATE UNIQUE INDEX UQ_GpsDevices_UniqueId_Tenant_Active
                        ON GpsDevices(UniqueId, TenantId)
                        WHERE IsDeleted = 0
                    """, cancellationToken: cancellationToken));
            }

            logger.LogInformation("GpsDeviceImeiTenantScopeMigration applied successfully.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "GpsDeviceImeiTenantScopeMigration failed.");
        }
    }

    private static bool Exists(string sql, System.Data.IDbConnection connection) =>
        connection.ExecuteScalar<int>(sql) > 0;
}
