using System.Collections.Concurrent;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

/// <summary>
/// Upserts <c>VehicleSignalDaily</c>. Positions arrive every few seconds, so a signal is written at most every five
/// minutes per vehicle — except a fault code the day has not seen yet, which is written at once. Only aggregates are
/// stored; no position or coordinate.
/// </summary>
public sealed class VehicleSignalRecorder(IDbConnectionFactory dbFactory) : IVehicleSignalRecorder
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(5);
    private static readonly ConcurrentDictionary<(int VehicleId, string Signal), (DateTime At, string? Codes)> LastWrite = new();

    public async Task RecordAsync(int vehicleId, IReadOnlyList<SignalReading> readings, DateTime atUtc, CancellationToken ct = default)
    {
        var due = readings.Where(r => ShouldWrite(vehicleId, r, atUtc)).ToList();
        if (due.Count == 0) return;

        using var connection = dbFactory.CreateConnection();
        foreach (var r in due)
        {
            var existingCodes = r.Codes is null ? null : await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT Codes FROM VehicleSignalDaily WHERE VehicleId = @VehicleId AND Day = @Day AND Signal = @Signal",
                new { VehicleId = vehicleId, Day = atUtc.Date, r.Signal }, cancellationToken: ct));
            var codes = r.Codes is null ? null : VehicleSignalRules.MergeCodes(existingCodes, r.Codes);

            await connection.ExecuteAsync(new CommandDefinition("""
                MERGE VehicleSignalDaily WITH (HOLDLOCK) AS t
                USING (SELECT v.TenantId, v.Id AS VehicleId FROM Vehicles v WHERE v.Id = @VehicleId AND v.TenantId IS NOT NULL AND v.IsDeleted = 0) AS s
                    ON t.VehicleId = s.VehicleId AND t.Day = @Day AND t.Signal = @Signal
                WHEN MATCHED THEN UPDATE SET
                    MinValue = CASE WHEN @Value IS NULL THEN t.MinValue WHEN t.MinValue IS NULL OR @Value < t.MinValue THEN @Value ELSE t.MinValue END,
                    MaxValue = CASE WHEN @Value IS NULL THEN t.MaxValue WHEN t.MaxValue IS NULL OR @Value > t.MaxValue THEN @Value ELSE t.MaxValue END,
                    LastValue = COALESCE(@Value, t.LastValue), Codes = COALESCE(@Codes, t.Codes),
                    Samples = t.Samples + 1, LastAt = @At
                WHEN NOT MATCHED THEN INSERT (TenantId, VehicleId, Day, Signal, MinValue, MaxValue, LastValue, Codes, Samples, LastAt)
                    VALUES (s.TenantId, s.VehicleId, @Day, @Signal, @Value, @Value, @Value, @Codes, 1, @At);
                """, new { VehicleId = vehicleId, Day = atUtc.Date, r.Signal, r.Value, Codes = codes, At = atUtc }, cancellationToken: ct));

            if (r.Signal == SignalNames.EngineHours && r.Value is > 0)
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE Vehicles SET CurrentEngineHours = @Hours WHERE Id = @VehicleId AND CurrentEngineHours < @Hours",
                    new { Hours = r.Value, VehicleId = vehicleId }, cancellationToken: ct));
        }
    }

    private static bool ShouldWrite(int vehicleId, SignalReading r, DateTime atUtc)
    {
        var key = (vehicleId, r.Signal);
        if (LastWrite.TryGetValue(key, out var last) && last.At.Date == atUtc.Date && atUtc - last.At < Every
            && (r.Codes is null || last.Codes == r.Codes))
            return false;
        LastWrite[key] = (atUtc, r.Codes);
        return true;
    }
}
