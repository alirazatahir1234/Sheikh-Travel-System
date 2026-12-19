using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Lets <c>Vehicles.CurrentMileage</c> (the odometer a user enters) move forward with the tracker.
/// Every GPS fix adds the growth of the tracker's own distance counter since the last fix that was
/// counted; these columns remember that last counted reading:
/// <list type="bullet">
///   <item><c>OdometerTrackerKm</c>: the tracker counter already added to the odometer.</item>
///   <item><c>OdometerTrackerDeviceId</c>: the tracker it came from (a new tracker starts over).</item>
///   <item><c>OdometerTrackerAt</c>: when that fix was recorded (older, late fixes are ignored).</item>
/// </list>
/// Adds three nullable columns. Idempotent. Changes no vehicle's data.
/// </summary>
public static class VehicleOdometerTrackingMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.Vehicles', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'dbo.Vehicles', N'OdometerTrackerKm') IS NULL
                    ALTER TABLE dbo.Vehicles ADD OdometerTrackerKm DECIMAL(12,2) NULL;
                IF COL_LENGTH(N'dbo.Vehicles', N'OdometerTrackerDeviceId') IS NULL
                    ALTER TABLE dbo.Vehicles ADD OdometerTrackerDeviceId INT NULL;
                IF COL_LENGTH(N'dbo.Vehicles', N'OdometerTrackerAt') IS NULL
                    ALTER TABLE dbo.Vehicles ADD OdometerTrackerAt DATETIME2 NULL;
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("VehicleOdometerTrackingMigration applied.");
    }
}
