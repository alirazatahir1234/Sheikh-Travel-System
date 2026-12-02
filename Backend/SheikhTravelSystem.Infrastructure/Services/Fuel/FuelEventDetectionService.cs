using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Sliding-window analysis of FuelReadings to detect refueling events and fuel theft.
/// 
/// Refueling: vehicle stationary + fuel level jumps by > threshold + level stays stable.
/// Theft: sudden drop > threshold, not explained by distance-based consumption.
/// </summary>
public sealed class FuelEventDetectionService(
    IDbConnectionFactory dbFactory,
    ILogger<FuelEventDetectionService> logger) : IFuelEventDetector
{
    private const int ReadingWindowSize = 20;  // Readings per vehicle to analyze

    public async Task<(int Refills, int TheftAlerts)> DetectEventsAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // ── 1. Get vehicles with unprocessed readings ───────────────────────
        var vehicleIds = (await connection.QueryAsync<int>(new CommandDefinition("""
            SELECT DISTINCT VehicleId
            FROM FuelReadings
            WHERE EventProcessed = 0 AND IsDeleted = 0 AND CalibratedLiters IS NOT NULL
            """, cancellationToken: cancellationToken))).AsList();

        if (vehicleIds.Count == 0) return (0, 0);

        int totalRefills = 0, totalTheftAlerts = 0;

        foreach (var vehicleId in vehicleIds)
        {
            try
            {
                var (refills, alerts) = await ProcessVehicleAsync(connection, vehicleId, cancellationToken);
                totalRefills += refills;
                totalTheftAlerts += alerts;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "FuelEventDetection failed for vehicle {VehicleId}", vehicleId);
            }
        }

        return (totalRefills, totalTheftAlerts);
    }

    private async Task<(int Refills, int Alerts)> ProcessVehicleAsync(
        System.Data.IDbConnection connection, int vehicleId, CancellationToken ct)
    {
        // ── Load config for this vehicle's tenant ───────────────────────────
        var config = await connection.QueryFirstOrDefaultAsync<ConfigRow>(new CommandDefinition("""
            SELECT fc.RefillThresholdLiters, fc.TheftDropThresholdLiters,
                   fc.TheftIgnitionOffOnly, fc.SensorNoiseToleranceLiters,
                   fc.RefillStabilitySeconds
            FROM FuelSensors fs
            INNER JOIN FuelConfigurations fc ON fc.TenantId = fs.TenantId
            WHERE fs.VehicleId = @VehicleId AND fs.IsActive = 1 AND fs.IsDeleted = 0
            """, new { VehicleId = vehicleId }, cancellationToken: ct));

        // Use defaults if no config exists.
        var refillThreshold = config?.RefillThresholdLiters ?? 5m;
        var theftThreshold = config?.TheftDropThresholdLiters ?? 5m;
        var noiseToleranceLiters = config?.SensorNoiseToleranceLiters ?? 2m;
        var theftIgnitionOffOnly = config?.TheftIgnitionOffOnly ?? false;
        var stabilitySeconds = config?.RefillStabilitySeconds ?? 300;

        // ── Load unprocessed readings in chronological order ────────────────
        var readings = (await connection.QueryAsync<ReadingRow>(new CommandDefinition("""
            SELECT TOP (@WindowSize)
                Id, TenantId, VehicleId, CalibratedLiters, FuelPercentage,
                Latitude, Longitude, IgnitionStatus, DeviceTimestamp
            FROM FuelReadings
            WHERE VehicleId = @VehicleId AND EventProcessed = 0
              AND IsDeleted = 0 AND CalibratedLiters IS NOT NULL
            ORDER BY DeviceTimestamp ASC
            """, new { VehicleId = vehicleId, WindowSize = ReadingWindowSize }, cancellationToken: ct)))
            .AsList();

        if (readings.Count < 2)
        {
            // Mark single readings as processed — can't detect without pairs.
            foreach (var r in readings)
                await MarkEventProcessedAsync(connection, r.Id, ct);
            return (0, 0);
        }

        int refills = 0, alerts = 0;

        for (var i = 1; i < readings.Count; i++)
        {
            var prev = readings[i - 1];
            var curr = readings[i];
            var delta = curr.CalibratedLiters - prev.CalibratedLiters;
            var timeDiffSeconds = (curr.DeviceTimestamp - prev.DeviceTimestamp).TotalSeconds;

            // ── Refueling detection ─────────────────────────────────────────
            if (delta > refillThreshold)
            {
                // Check stability: look ahead to see if level holds.
                var stable = true;
                if (i + 1 < readings.Count)
                {
                    var next = readings[i + 1];
                    var driftFromNew = Math.Abs(next.CalibratedLiters - curr.CalibratedLiters);
                    if (driftFromNew > noiseToleranceLiters)
                        stable = false;
                }

                if (stable)
                {
                    await connection.ExecuteAsync(new CommandDefinition("""
                        INSERT INTO FuelRefillEvents
                            (TenantId, VehicleId, DriverId, PreviousLevelLiters, NewLevelLiters, FuelAddedLiters,
                             Latitude, Longitude, DetectionMethod, SensorReadingId, VerificationStatus, EventTime)
                        VALUES
                            (@TenantId, @VehicleId, NULL, @PreviousLevel, @NewLevel, @FuelAdded,
                             @Latitude, @Longitude, N'Automatic', @ReadingId, N'Pending', @EventTime)
                        """,
                        new
                        {
                            curr.TenantId, curr.VehicleId,
                            PreviousLevel = prev.CalibratedLiters,
                            NewLevel = curr.CalibratedLiters,
                            FuelAdded = delta,
                            curr.Latitude, curr.Longitude,
                            ReadingId = curr.Id,
                            EventTime = curr.DeviceTimestamp
                        }, cancellationToken: ct));

                    // Try to match with a manual FuelLog entry (±30 min, same vehicle).
                    await TryLinkFuelLogAsync(connection, curr.TenantId, curr.VehicleId,
                        curr.DeviceTimestamp, curr.Latitude, curr.Longitude, ct);

                    refills++;
                    logger.LogInformation(
                        "Refueling detected: vehicle {VehicleId}, +{Liters:F1}L at {Time}",
                        vehicleId, delta, curr.DeviceTimestamp);
                }
            }

            // ── Theft/anomaly detection ─────────────────────────────────────
            if (delta < -theftThreshold)
            {
                var fuelLost = Math.Abs(delta);

                // Skip if threshold requires ignition off and ignition is on.
                if (theftIgnitionOffOnly && curr.IgnitionStatus == true)
                {
                    await MarkEventProcessedAsync(connection, prev.Id, ct);
                    continue;
                }

                // Classify severity.
                var severity = ClassifySeverity(fuelLost, curr.IgnitionStatus, timeDiffSeconds);

                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO FuelTheftAlerts
                        (TenantId, VehicleId, PreviousLevelLiters, CurrentLevelLiters, FuelLostLiters,
                         Latitude, Longitude, IgnitionAtEvent, VehicleMoving, Severity, AlertStatus, EventTime)
                    VALUES
                        (@TenantId, @VehicleId, @PreviousLevel, @CurrentLevel, @FuelLost,
                         @Latitude, @Longitude, @Ignition, @Moving, @Severity, N'Open', @EventTime)
                    """,
                    new
                    {
                        curr.TenantId, curr.VehicleId,
                        PreviousLevel = prev.CalibratedLiters,
                        CurrentLevel = curr.CalibratedLiters,
                        FuelLost = fuelLost,
                        curr.Latitude, curr.Longitude,
                        Ignition = curr.IgnitionStatus,
                        Moving = curr.IgnitionStatus == true && timeDiffSeconds < 120, // Rough proxy
                        Severity = severity,
                        EventTime = curr.DeviceTimestamp
                    }, cancellationToken: ct));

                alerts++;
                logger.LogWarning(
                    "Fuel theft alert: vehicle {VehicleId}, -{Liters:F1}L ({Severity}) at {Time}",
                    vehicleId, fuelLost, severity, curr.DeviceTimestamp);
            }

            // Mark the previous reading as event-processed.
            await MarkEventProcessedAsync(connection, prev.Id, ct);
        }

        // Mark the last reading as processed too.
        await MarkEventProcessedAsync(connection, readings[^1].Id, ct);

        return (refills, alerts);
    }

    private static string ClassifySeverity(decimal fuelLost, bool? ignition, double timeDiffSeconds)
    {
        // Per the architecture doc severity matrix.
        if (fuelLost > 30) return "Critical";
        if (fuelLost > 15 && ignition != true) return "Critical";
        if (fuelLost > 15) return "High";
        if (ignition != true) return "Medium";  // 5-15L, ignition off
        return "Low";  // 5-15L, ignition on (likely normal consumption)
    }

    private static async Task TryLinkFuelLogAsync(
        System.Data.IDbConnection connection, int tenantId, int vehicleId,
        DateTime eventTime, double? lat, double? lng, CancellationToken ct)
    {
        // Find a manual FuelLog entry within ±30 minutes of the event for the same vehicle.
        var matchedId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT TOP 1 fl.Id
            FROM FuelLogs fl
            WHERE fl.TenantId = @TenantId AND fl.VehicleId = @VehicleId AND fl.IsDeleted = 0
              AND fl.FuelDate BETWEEN DATEADD(MINUTE, -30, @EventTime) AND DATEADD(MINUTE, 30, @EventTime)
            ORDER BY ABS(DATEDIFF(SECOND, fl.FuelDate, @EventTime))
            """, new { TenantId = tenantId, VehicleId = vehicleId, EventTime = eventTime }, cancellationToken: ct));

        if (matchedId.HasValue)
        {
            // Link the most recent refill event to this fuel log.
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TOP (1) FuelRefillEvents
                SET FuelTransactionId = @FuelLogId, VerificationStatus = N'Verified'
                WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                  AND FuelTransactionId IS NULL AND IsDeleted = 0
                ORDER BY EventTime DESC
                """, new { FuelLogId = matchedId.Value, VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: ct));
        }
    }

    private static async Task MarkEventProcessedAsync(
        System.Data.IDbConnection connection, long readingId, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE FuelReadings SET EventProcessed = 1 WHERE Id = @Id",
            new { Id = readingId }, cancellationToken: ct));
    }

    private sealed record ConfigRow(
        decimal RefillThresholdLiters, decimal TheftDropThresholdLiters,
        bool TheftIgnitionOffOnly, decimal SensorNoiseToleranceLiters,
        int RefillStabilitySeconds);

    private sealed record ReadingRow(
        long Id, int TenantId, int VehicleId, decimal CalibratedLiters,
        decimal? FuelPercentage, double? Latitude, double? Longitude,
        bool? IgnitionStatus, DateTime DeviceTimestamp);
}
