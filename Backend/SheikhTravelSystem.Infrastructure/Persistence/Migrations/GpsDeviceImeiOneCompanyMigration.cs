using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Database backstop for <see cref="GpsDeviceImeiOwnership"/>: after the per-company IMEI index
/// (GpsDeviceImeiTenantScopeMigration), an active IMEI may still belong to one company only.
/// Company-less rows (Traccar sync imports) are exempt. Existing conflicts are never deleted here:
/// they are logged for a person to resolve, after which the index must be created by hand (the
/// migration is recorded as applied). Idempotent.
/// </summary>
public static class GpsDeviceImeiOneCompanyMigration
{
    public const string IndexName = "UQ_GpsDevices_UniqueId_OwnedActive";

    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                $"SELECT COUNT(1) FROM sys.indexes WHERE name = '{IndexName}' AND object_id = OBJECT_ID('GpsDevices')",
                cancellationToken: cancellationToken)) > 0)
            return;

        var conflicts = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM (
                SELECT UniqueId FROM GpsDevices
                WHERE IsDeleted = 0 AND TenantId IS NOT NULL
                GROUP BY UniqueId HAVING COUNT(DISTINCT TenantId) > 1 OR COUNT(1) > 1
            ) d
            """, cancellationToken: cancellationToken));
        if (conflicts > 0)
        {
            // Do not throw: startup must continue. The app-level check still blocks new conflicts.
            logger.LogError(
                "GpsDeviceImeiOneCompanyMigration: {Count} IMEI(s) are active in more than one company row. " +
                "Resolve them by hand (keep the owning company's row), then create the unique index {Index} by hand.",
                conflicts, IndexName);
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition($"""
            CREATE UNIQUE INDEX {IndexName}
                ON GpsDevices(UniqueId)
                WHERE IsDeleted = 0 AND TenantId IS NOT NULL;
            """, cancellationToken: cancellationToken));

        logger.LogInformation("GpsDeviceImeiOneCompanyMigration applied ({Index}).", IndexName);
    }
}
