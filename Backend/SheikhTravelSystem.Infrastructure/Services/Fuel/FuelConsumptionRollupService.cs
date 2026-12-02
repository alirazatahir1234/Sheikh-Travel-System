using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Nightly aggregation of daily fuel consumption per vehicle from FuelReadings.
/// 
/// For each vehicle with sensor data:
///   consumption = (first reading of day) - (last reading of day) + (fuel added from refill events)
///   KM/L = trip distance / consumption
/// </summary>
public sealed class FuelConsumptionRollupService(
    IDbConnectionFactory dbFactory,
    ILogger<FuelConsumptionRollupService> logger) : IFuelConsumptionRollup
{
    public async Task<int> RollupDailyConsumptionAsync(
        DateTime? targetDate = null, CancellationToken cancellationToken = default)
    {
        var date = targetDate?.Date ?? DateTime.UtcNow.AddDays(-1).Date;
        var dayStart = date;
        var dayEnd = date.AddDays(1);

        using var connection = dbFactory.CreateConnection();

        // Skip if already rolled up for this date.
        var alreadyRolled = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM FuelConsumptionRecords
            WHERE PeriodType = N'Daily' AND CAST(PeriodStart AS DATE) = @Date AND IsDeleted = 0
            """, new { Date = date }, cancellationToken: cancellationToken));

        if (alreadyRolled > 0)
        {
            logger.LogDebug("FuelConsumptionRollup: already rolled up for {Date}, skipping.", date);
            return 0;
        }

        // Get vehicles that have fuel readings on this date.
        var vehicleData = (await connection.QueryAsync<VehicleDayData>(new CommandDefinition("""
            SELECT
                fr.VehicleId,
                fr.TenantId,
                MIN(fr.CalibratedLiters) AS MinLiters,
                MAX(fr.CalibratedLiters) AS MaxLiters,
                (SELECT TOP 1 CalibratedLiters FROM FuelReadings
                 WHERE VehicleId = fr.VehicleId AND DeviceTimestamp >= @DayStart AND DeviceTimestamp < @DayEnd
                   AND CalibratedLiters IS NOT NULL AND IsDeleted = 0
                 ORDER BY DeviceTimestamp ASC) AS FirstReading,
                (SELECT TOP 1 CalibratedLiters FROM FuelReadings
                 WHERE VehicleId = fr.VehicleId AND DeviceTimestamp >= @DayStart AND DeviceTimestamp < @DayEnd
                   AND CalibratedLiters IS NOT NULL AND IsDeleted = 0
                 ORDER BY DeviceTimestamp DESC) AS LastReading,
                -- Fuel added during the day (from refill events).
                ISNULL((SELECT SUM(FuelAddedLiters) FROM FuelRefillEvents
                        WHERE VehicleId = fr.VehicleId AND EventTime >= @DayStart AND EventTime < @DayEnd
                          AND IsDeleted = 0), 0) AS FuelAddedDuringDay,
                -- Distance from GPS trips on this day.
                ISNULL((SELECT SUM(DistanceKm) FROM GpsTrips
                        WHERE VehicleId = fr.VehicleId
                          AND StartTime >= @DayStart AND StartTime < @DayEnd
                          ), 0) AS DistanceKm
            FROM FuelReadings fr
            WHERE fr.DeviceTimestamp >= @DayStart AND fr.DeviceTimestamp < @DayEnd
              AND fr.CalibratedLiters IS NOT NULL AND fr.IsDeleted = 0
            GROUP BY fr.VehicleId, fr.TenantId
            """, new { DayStart = dayStart, DayEnd = dayEnd }, cancellationToken: cancellationToken)))
            .AsList();

        var created = 0;
        foreach (var v in vehicleData)
        {
            if (v.FirstReading is null || v.LastReading is null) continue;

            // Consumption = fuel at start - fuel at end + fuel added.
            // If start > end, fuel was consumed. If end > start (net refuel day), consumption is still
            // start + added - end (net consumed = what was there + what was added - what's left).
            var consumed = v.FirstReading.Value + v.FuelAddedDuringDay - v.LastReading.Value;
            if (consumed < 0) consumed = 0;  // Can't consume negative fuel.

            var kmPerLiter = consumed > 0 && v.DistanceKm > 0
                ? Math.Round(v.DistanceKm / consumed, 2)
                : (decimal?)null;

            var litersPer100Km = consumed > 0 && v.DistanceKm > 0
                ? Math.Round(consumed / v.DistanceKm * 100, 2)
                : (decimal?)null;

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO FuelConsumptionRecords
                    (TenantId, VehicleId, PeriodType, PeriodStart, PeriodEnd,
                     StartLevelLiters, EndLevelLiters, FuelConsumedLiters,
                     DistanceKm, KmPerLiter, LitersPer100Km, FuelAddedDuringPeriod, CalculationMethod)
                VALUES
                    (@TenantId, @VehicleId, N'Daily', @PeriodStart, @PeriodEnd,
                     @StartLevel, @EndLevel, @Consumed,
                     @Distance, @KmPerLiter, @LitersPer100Km, @FuelAdded, N'SensorBased')
                """,
                new
                {
                    v.TenantId, v.VehicleId,
                    PeriodStart = dayStart, PeriodEnd = dayEnd,
                    StartLevel = v.FirstReading, EndLevel = v.LastReading,
                    Consumed = consumed,
                    Distance = v.DistanceKm > 0 ? v.DistanceKm : (decimal?)null,
                    KmPerLiter = kmPerLiter,
                    LitersPer100Km = litersPer100Km,
                    FuelAdded = v.FuelAddedDuringDay
                },
                cancellationToken: cancellationToken));

            created++;
        }

        logger.LogInformation("FuelConsumptionRollup: created {Count} daily records for {Date}.", created, date);
        return created;
    }

    private sealed record VehicleDayData(
        int VehicleId, int TenantId,
        decimal? MinLiters, decimal? MaxLiters,
        decimal? FirstReading, decimal? LastReading,
        decimal FuelAddedDuringDay, decimal DistanceKm);
}
