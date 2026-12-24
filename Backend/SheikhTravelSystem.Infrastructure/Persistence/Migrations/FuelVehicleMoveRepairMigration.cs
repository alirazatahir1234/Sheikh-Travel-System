using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Repair for vehicles moved to another company before their fuel sensor and fuel history moved with them. The sensor
/// stayed with the old company and blocked the new one from registering its own (IX_FuelSensors_Vehicle_Active).
/// Gives each row to the company that has the vehicle now, the same rule as <c>VehicleRepository.PersistVehicleAsync</c>.
/// Batched so a large table is not locked. Idempotent: a second run finds nothing.
/// </summary>
public static class FuelVehicleMoveRepairMigration
{
    private const int BatchSize = 5000;

    // Sensors first: new readings are stored under the sensor's company.
    private static readonly string[] Tables =
        ["FuelSensors", "FuelReadings", "FuelRefillEvents", "FuelTheftAlerts", "FuelConsumptionRecords"];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // Table names come from the fixed list above, never from input.
        foreach (var table in Tables)
        {
            var stranded = (await connection.QueryAsync<(int VehicleId, int FromTenantId, int ToTenantId)>(new CommandDefinition($"""
                SELECT DISTINCT r.VehicleId, r.TenantId, v.TenantId
                FROM [{table}] r
                INNER JOIN Vehicles v ON v.Id = r.VehicleId
                WHERE r.TenantId <> v.TenantId
                """, commandTimeout: 300, cancellationToken: cancellationToken))).ToList();
            if (stranded.Count == 0)
            {
                logger.LogInformation("FuelVehicleMoveRepairMigration: no stranded {Table} rows.", table);
                continue;
            }

            long moved = 0;
            while (true)
            {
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

            // The old company id is overwritten, so the log is the record of what moved.
            logger.LogWarning(
                "FuelVehicleMoveRepairMigration: moved {Rows} {Table} rows to their vehicle's company. Vehicle:from>to={Moves}",
                moved, table, string.Join(",", stranded.Select(s => $"{s.VehicleId}:{s.FromTenantId}>{s.ToTenantId}")));
        }
    }
}
