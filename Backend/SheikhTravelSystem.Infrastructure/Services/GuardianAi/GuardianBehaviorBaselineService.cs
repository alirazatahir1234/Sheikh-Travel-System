using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianBehaviorBaselineService(
    IDbConnectionFactory dbFactory,
    ITenantTimeZoneResolver timeZones,
    ILogger<GuardianBehaviorBaselineService> logger) : IGuardianBehaviorBaselineService
{
    public async Task<IReadOnlyList<VehicleBehaviorBaselineDto>> GetBaselinesAsync(
        int? tenantId, int? vehicleId = null, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        if (!await HasBaselineTableAsync(conn, ct))
            return [];

        var rows = await conn.QueryAsync<BaselineRow>(new CommandDefinition("""
            SELECT b.Id, b.TenantId, b.VehicleId,
                   COALESCE(v.Name, CONCAT(N'Vehicle #', b.VehicleId)) AS VehicleName,
                   COALESCE(v.RegistrationNumber, N'') AS PlateNumber,
                   b.SampleCount, b.HourlyActivityJson,
                   b.UsualParkLatitude, b.UsualParkLongitude, b.UsualParkRadiusMeters,
                   b.AvgSpeedKmh, b.StdDevSpeedKmh, b.MaxObservedSpeedKmh,
                   b.AvgDailyDistanceKm, b.StdDevDailyDistanceKm, b.LastTrainedAt
            FROM dbo.VehicleBehaviorBaselines b
            LEFT JOIN dbo.Vehicles v ON v.Id = b.VehicleId AND v.IsDeleted = 0
            WHERE (@TenantId IS NULL OR b.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR b.VehicleId = @VehicleId)
            ORDER BY b.LastTrainedAt DESC;
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.Select(MapRow).ToList();
    }

    public async Task<VehicleBehaviorBaselineDto?> RebuildBaselineAsync(
        int tenantId, int vehicleId, int lookbackDays = 30, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        if (!await HasBaselineTableAsync(conn, ct))
            return null;

        var vehicle = await conn.QueryFirstOrDefaultAsync<(string Name, string Plate)?>(new CommandDefinition("""
            SELECT COALESCE(Name, CONCAT(N'Vehicle #', Id)) AS Name,
                   COALESCE(RegistrationNumber, N'') AS Plate
            FROM dbo.Vehicles
            WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0;
            """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        if (vehicle is null)
            return null;

        var sinceUtc = DateTime.UtcNow.AddDays(-Math.Clamp(lookbackDays, 7, 90));
        var rawPoints = (await conn.QueryAsync<(double Latitude, double Longitude, decimal Speed, DateTime Timestamp)>(
            new CommandDefinition("""
                SELECT TOP 5000 Latitude, Longitude, Speed, RecordedAt AS Timestamp
                FROM dbo.GpsPositions
                WHERE VehicleId = @VehicleId AND RecordedAt >= @SinceUtc
                ORDER BY RecordedAt ASC;
                """, new { VehicleId = vehicleId, SinceUtc = sinceUtc }, cancellationToken: ct))).ToList();

        var zone = await timeZones.GetTenantTimeZoneAsync(tenantId, ct);
        var samples = rawPoints.Select(p =>
        {
            var utc = DateTime.SpecifyKind(p.Timestamp, DateTimeKind.Utc);
            var local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
            return new VehiclePositionSample(p.Latitude, p.Longitude, p.Speed, local);
        }).ToList();

        var trained = GuardianBehaviorBaselineEngine.Train(
            tenantId, vehicleId, vehicle.Value.Name, vehicle.Value.Plate, samples, DateTime.UtcNow);
        var hourlyJson = JsonSerializer.Serialize(trained.HourlyActivityShare);

        var id = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
            MERGE dbo.VehicleBehaviorBaselines WITH (HOLDLOCK) AS t
            USING (SELECT @TenantId AS TenantId, @VehicleId AS VehicleId) AS s
               ON t.TenantId = s.TenantId AND t.VehicleId = s.VehicleId
            WHEN MATCHED THEN UPDATE SET
                SampleCount = @SampleCount,
                HourlyActivityJson = @HourlyActivityJson,
                UsualParkLatitude = @UsualParkLatitude,
                UsualParkLongitude = @UsualParkLongitude,
                UsualParkRadiusMeters = @UsualParkRadiusMeters,
                AvgSpeedKmh = @AvgSpeedKmh,
                StdDevSpeedKmh = @StdDevSpeedKmh,
                MaxObservedSpeedKmh = @MaxObservedSpeedKmh,
                AvgDailyDistanceKm = @AvgDailyDistanceKm,
                StdDevDailyDistanceKm = @StdDevDailyDistanceKm,
                LastTrainedAt = @LastTrainedAt,
                UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT (
                TenantId, VehicleId, SampleCount, HourlyActivityJson,
                UsualParkLatitude, UsualParkLongitude, UsualParkRadiusMeters,
                AvgSpeedKmh, StdDevSpeedKmh, MaxObservedSpeedKmh,
                AvgDailyDistanceKm, StdDevDailyDistanceKm, LastTrainedAt, UpdatedAt)
            VALUES (
                @TenantId, @VehicleId, @SampleCount, @HourlyActivityJson,
                @UsualParkLatitude, @UsualParkLongitude, @UsualParkRadiusMeters,
                @AvgSpeedKmh, @StdDevSpeedKmh, @MaxObservedSpeedKmh,
                @AvgDailyDistanceKm, @StdDevDailyDistanceKm, @LastTrainedAt, SYSUTCDATETIME())
            OUTPUT INSERTED.Id;
            """,
            new
            {
                trained.TenantId,
                trained.VehicleId,
                trained.SampleCount,
                HourlyActivityJson = hourlyJson,
                trained.UsualParkLatitude,
                trained.UsualParkLongitude,
                trained.UsualParkRadiusMeters,
                trained.AvgSpeedKmh,
                trained.StdDevSpeedKmh,
                trained.MaxObservedSpeedKmh,
                trained.AvgDailyDistanceKm,
                trained.StdDevDailyDistanceKm,
                trained.LastTrainedAt
            },
            cancellationToken: ct));

        return trained with { Id = id };
    }

    public async Task<int> RebuildAllStaleBaselinesAsync(int maxVehicles = 50, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        if (!await HasBaselineTableAsync(conn, ct))
            return 0;

        var candidates = (await conn.QueryAsync<(int TenantId, int VehicleId)>(new CommandDefinition("""
            SELECT TOP (@Max) vsp.TenantId, vsp.VehicleId
            FROM dbo.VehicleSecurityProfiles vsp
            LEFT JOIN dbo.VehicleBehaviorBaselines b
              ON b.TenantId = vsp.TenantId AND b.VehicleId = vsp.VehicleId
            WHERE vsp.IsDeleted = 0
              AND (b.Id IS NULL OR b.LastTrainedAt < DATEADD(HOUR, -24, SYSUTCDATETIME()))
            ORDER BY ISNULL(b.LastTrainedAt, '1900-01-01') ASC;
            """, new { Max = Math.Clamp(maxVehicles, 1, 200) }, cancellationToken: ct))).ToList();

        var rebuilt = 0;
        foreach (var c in candidates)
        {
            try
            {
                if (await RebuildBaselineAsync(c.TenantId, c.VehicleId, 30, ct) is not null)
                    rebuilt++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Baseline rebuild failed for vehicle {VehicleId}.", c.VehicleId);
            }
        }
        return rebuilt;
    }

    public async Task<BehaviorAnomalyEvaluation?> EvaluatePositionAsync(
        int tenantId, int vehicleId, double latitude, double longitude, decimal speedKmh, DateTime occurredAtUtc, CancellationToken ct = default)
    {
        var baselines = await GetBaselinesAsync(tenantId, vehicleId, ct);
        var baseline = baselines.FirstOrDefault();
        if (baseline is null)
            return null;

        var zone = await timeZones.GetTenantTimeZoneAsync(tenantId, ct);
        var localHour = GuardianAlertingPolicy.LocalHour(DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc), zone);
        return GuardianBehaviorBaselineEngine.Evaluate(baseline, latitude, longitude, speedKmh, localHour);
    }

    private static async Task<bool> HasBaselineTableAsync(System.Data.IDbConnection conn, CancellationToken ct)
        => await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleBehaviorBaselines', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

    private static VehicleBehaviorBaselineDto MapRow(BaselineRow row)
    {
        double[] hours;
        try
        {
            hours = JsonSerializer.Deserialize<double[]>(row.HourlyActivityJson) ?? new double[24];
            if (hours.Length != 24) hours = new double[24];
        }
        catch
        {
            hours = new double[24];
        }

        return new VehicleBehaviorBaselineDto(
            row.Id, row.TenantId, row.VehicleId, row.VehicleName, row.PlateNumber,
            row.SampleCount,
            row.SampleCount >= GuardianBehaviorBaselineEngine.MinimumSamplesForMaturity,
            hours,
            row.UsualParkLatitude, row.UsualParkLongitude, row.UsualParkRadiusMeters,
            row.AvgSpeedKmh, row.StdDevSpeedKmh, row.MaxObservedSpeedKmh,
            row.AvgDailyDistanceKm, row.StdDevDailyDistanceKm, row.LastTrainedAt);
    }

    private sealed class BaselineRow
    {
        public long Id { get; init; }
        public int TenantId { get; init; }
        public int VehicleId { get; init; }
        public string VehicleName { get; init; } = "";
        public string PlateNumber { get; init; } = "";
        public int SampleCount { get; init; }
        public string HourlyActivityJson { get; init; } = "[]";
        public double? UsualParkLatitude { get; init; }
        public double? UsualParkLongitude { get; init; }
        public int UsualParkRadiusMeters { get; init; }
        public double AvgSpeedKmh { get; init; }
        public double StdDevSpeedKmh { get; init; }
        public double MaxObservedSpeedKmh { get; init; }
        public double AvgDailyDistanceKm { get; init; }
        public double StdDevDailyDistanceKm { get; init; }
        public DateTime LastTrainedAt { get; init; }
    }
}
