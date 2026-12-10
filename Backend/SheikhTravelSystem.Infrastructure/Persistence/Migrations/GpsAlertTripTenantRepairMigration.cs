using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SG-01 repair: GPS alerts and GPS trips were inserted without <c>TenantId</c>, so the column default
/// (the platform company) was stored for every company. Moves each row to its vehicle's company.
/// Rows whose vehicle no longer exists are left as they are. Batched so a large table is not locked.
/// </summary>
public static class GpsAlertTripTenantRepairMigration
{
    private const int BatchSize = 5000;

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        foreach (var table in new[] { "GpsAlertEvents", "GpsTrips" })
        {
            var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT CASE WHEN COL_LENGTH(@Table, 'TenantId') IS NOT NULL AND COL_LENGTH(@Table, 'VehicleId') IS NOT NULL THEN 1 ELSE 0 END",
                new { Table = table }, cancellationToken: cancellationToken));
            if (exists == 0) continue;

            long moved = 0;
            while (true)
            {
                // Table name comes from the fixed list above, never from input.
                var n = await connection.ExecuteAsync(new CommandDefinition($"""
                    UPDATE TOP ({BatchSize}) r
                    SET r.TenantId = v.TenantId
                    FROM [{table}] r
                    INNER JOIN Vehicles v ON v.Id = r.VehicleId
                    WHERE r.TenantId <> v.TenantId
                    """, commandTimeout: 300, cancellationToken: cancellationToken));
                moved += n;
                if (n < BatchSize) break;
            }

            logger.LogInformation("GpsAlertTripTenantRepairMigration: moved {Rows} {Table} rows to their vehicle's company.", moved, table);
        }
    }
}
