using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Scans GpsPositions with unprocessed fuel data, looks up the vehicle's active FuelSensor,
/// applies ADC-to-liters calibration, writes to FuelReadings, and updates VehicleCurrentLocation.
/// </summary>
public sealed class FuelReadingProcessor(
    IDbConnectionFactory dbFactory,
    IFuelCalibrationService calibrationService,
    ILogger<FuelReadingProcessor> logger) : IFuelReadingProcessor
{
    private const int BatchSize = 200;

    public async Task<int> ProcessPendingFuelReadingsAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // ── 1. Load all active fuel sensors (cached per cycle) ──────────────
        var sensors = (await connection.QueryAsync<SensorRow>(new CommandDefinition("""
            SELECT fs.Id, fs.TenantId, fs.VehicleId, fs.SensorType,
                   fs.TankCapacityLiters, fs.CalibrationJson, fs.MinVoltage, fs.MaxVoltage
            FROM FuelSensors fs
            WHERE fs.IsActive = 1 AND fs.IsDeleted = 0
            """, cancellationToken: cancellationToken)))
            .ToDictionary(s => s.VehicleId);

        if (sensors.Count == 0)
        {
            logger.LogDebug("FuelReadingProcessor: no active fuel sensors, skipping.");
            return 0;
        }

        // ── 2. Fetch unprocessed positions with fuel data ───────────────────
        var positions = (await connection.QueryAsync<PositionRow>(new CommandDefinition("""
            SELECT TOP (@BatchSize)
                p.Id, p.VehicleId, v.TenantId, p.FuelLevel, p.Latitude, p.Longitude,
                p.RecordedAt, p.Ignition
            FROM GpsPositions p
            INNER JOIN Vehicles v ON v.Id = p.VehicleId
            WHERE p.FuelLevel IS NOT NULL
              AND p.FuelReadingProcessed = 0
            ORDER BY p.RecordedAt ASC
            """, new { BatchSize }, cancellationToken: cancellationToken)))
            .AsList();

        if (positions.Count == 0)
            return 0;

        var processed = 0;
        var vclUpdates = new Dictionary<int, VclUpdate>();

        foreach (var pos in positions)
        {
            if (!sensors.TryGetValue(pos.VehicleId, out var sensor))
            {
                // No sensor for this vehicle — mark as processed so we don't retry.
                await MarkProcessedAsync(connection, pos.Id, cancellationToken);
                continue;
            }

            // ── 3. Calibrate ────────────────────────────────────────────────
            var rawValue = pos.FuelLevel;
            var calibratedLiters = calibrationService.VoltageToLiters(
                rawValue, sensor.MinVoltage, sensor.MaxVoltage,
                sensor.TankCapacityLiters, sensor.CalibrationJson);

            // For digital/CAN sensors, the value is already in liters/percentage —
            // use it directly if calibration returns null.
            if (calibratedLiters is null && sensor.SensorType != "Analog")
            {
                calibratedLiters = rawValue; // Already in liters or %
            }

            var percentage = sensor.TankCapacityLiters > 0 && calibratedLiters.HasValue
                ? Math.Round(calibratedLiters.Value / sensor.TankCapacityLiters * 100m, 2)
                : (decimal?)null;

            // Clamp percentage to 0-100.
            if (percentage.HasValue)
                percentage = Math.Clamp(percentage.Value, 0, 100);

            // ── 4. Insert FuelReading ────────────────────────────────────────
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO FuelReadings
                    (TenantId, VehicleId, FuelSensorId, RawValue, CalibratedLiters, FuelPercentage,
                     Latitude, Longitude, IgnitionStatus, GpsPositionId, ReadingSource, DeviceTimestamp)
                VALUES
                    (@TenantId, @VehicleId, @FuelSensorId, @RawValue, @CalibratedLiters, @FuelPercentage,
                     @Latitude, @Longitude, @IgnitionStatus, @GpsPositionId, N'Traccar', @DeviceTimestamp)
                """,
                new
                {
                    sensor.TenantId,
                    pos.VehicleId,
                    FuelSensorId = sensor.Id,
                    RawValue = rawValue,
                    CalibratedLiters = calibratedLiters,
                    FuelPercentage = percentage,
                    pos.Latitude,
                    pos.Longitude,
                    IgnitionStatus = pos.Ignition,
                    GpsPositionId = pos.Id,
                    DeviceTimestamp = pos.RecordedAt
                },
                cancellationToken: cancellationToken));

            // ── 5. Mark position as processed ───────────────────────────────
            await MarkProcessedAsync(connection, pos.Id, cancellationToken);

            // ── 6. Track latest reading per vehicle for VCL update ──────────
            if (!vclUpdates.TryGetValue(pos.VehicleId, out var existing) || pos.RecordedAt > existing.RecordedAt)
            {
                vclUpdates[pos.VehicleId] = new VclUpdate(calibratedLiters, percentage, pos.RecordedAt);
            }

            processed++;
        }

        // ── 7. Batch-update VehicleCurrentLocation ──────────────────────────
        foreach (var (vehicleId, update) in vclUpdates)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE VehicleCurrentLocation SET
                    CalibratedFuelLiters = @CalibratedLiters,
                    FuelPercentage = @FuelPercentage,
                    LastFuelReadingAt = @ReadingAt
                WHERE VehicleId = @VehicleId
                """,
                new
                {
                    VehicleId = vehicleId,
                    CalibratedLiters = update.CalibratedLiters,
                    FuelPercentage = update.Percentage,
                    ReadingAt = update.RecordedAt
                },
                cancellationToken: cancellationToken));
        }

        logger.LogInformation(
            "FuelReadingProcessor: processed {Count} positions, updated {VclCount} vehicles.",
            processed, vclUpdates.Count);

        return processed;
    }

    private static async Task MarkProcessedAsync(
        System.Data.IDbConnection connection, long positionId, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE GpsPositions SET FuelReadingProcessed = 1 WHERE Id = @Id",
            new { Id = positionId },
            cancellationToken: ct));
    }

    private sealed record SensorRow(
        int Id, int TenantId, int VehicleId, string SensorType,
        decimal TankCapacityLiters, string? CalibrationJson,
        decimal? MinVoltage, decimal? MaxVoltage);

    private sealed record PositionRow(
        long Id, int VehicleId, int TenantId, decimal FuelLevel,
        double? Latitude, double? Longitude, DateTime RecordedAt, bool? Ignition);

    private sealed record VclUpdate(decimal? CalibratedLiters, decimal? Percentage, DateTime RecordedAt);
}
