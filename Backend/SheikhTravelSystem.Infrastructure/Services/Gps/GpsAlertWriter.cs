using System.Collections.Concurrent;
using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

public sealed class GpsAlertWriter(
    IAlertModuleGate alertModuleGate,
    ILogger<GpsAlertWriter> logger) : IGpsAlertWriter
{
    private static readonly TimeSpan GateWarningEvery = TimeSpan.FromHours(1);
    private static readonly ConcurrentDictionary<string, DateTime> LastGateWarningUtc = new();

    public async Task<int> InsertAsync(
        IDbConnection connection,
        int vehicleId,
        double latitude,
        double longitude,
        decimal speed,
        string eventType,
        string message,
        DateTime timestamp,
        int? ruleId = null,
        int? geofenceId = null,
        int? driverId = null,
        string? externalEventId = null,
        CancellationToken cancellationToken = default)
    {
        var tenantId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TenantId FROM Vehicles WHERE Id = @Id AND IsDeleted = 0",
            new { Id = vehicleId },
            cancellationToken: cancellationToken));

        if (tenantId is null or <= 0)
            return 0;

        if (!await alertModuleGate.IsAlertTypeEnabledAsync(tenantId.Value, eventType, cancellationToken))
        {
            WarnGateDrop(tenantId.Value, eventType);
            return 0;
        }

        driverId ??= await ResolveDriverIdAsync(connection, vehicleId, cancellationToken);

        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            INSERT INTO GpsAlertEvents
              (TenantId, RuleId, VehicleId, GeofenceId, DriverId, EventType, Severity, Status,
               Latitude, Longitude, Speed, Message, Timestamp, ExternalEventId, CreatedAt, IsDeleted)
            OUTPUT INSERTED.Id
            VALUES
              (@TenantId, @RuleId, @VehicleId, @GeofenceId, @DriverId, @EventType, @Severity, 'active',
               @Latitude, @Longitude, @Speed, @Message, @Timestamp, @ExternalEventId, GETUTCDATE(), 0)
            """,
            new
            {
                // SG-01: the column defaults to the platform company; the alert belongs to the vehicle's company.
                TenantId = tenantId.Value,
                RuleId = ruleId,
                VehicleId = vehicleId,
                GeofenceId = geofenceId,
                DriverId = driverId,
                EventType = eventType,
                Severity = GpsAlertSeverity.SeverityFor(eventType),
                Latitude = latitude,
                Longitude = longitude,
                Speed = speed,
                Message = message,
                Timestamp = timestamp,
                ExternalEventId = externalEventId
            },
            cancellationToken: cancellationToken));
    }

    /// <summary>
    /// The company's plan, status or add-ons switched this alert type off. Say so (once an hour per company and type)
    /// instead of dropping it silently — this is why "geofence alerts never arrive" was hard to find.
    /// </summary>
    private void WarnGateDrop(int tenantId, string eventType)
    {
        var key = $"{tenantId}:{eventType}";
        var now = DateTime.UtcNow;
        if (LastGateWarningUtc.TryGetValue(key, out var last) && now - last < GateWarningEvery)
            return;
        LastGateWarningUtc[key] = now;
        logger.LogWarning(
            "Alert {EventType} for tenant {TenantId} not saved: the Alerts module, the alert type or its add-on is off for this company (plan, subscription status or feature flag)",
            eventType, tenantId);
    }

    private static async Task<int?> ResolveDriverIdAsync(
        IDbConnection connection, int vehicleId, CancellationToken cancellationToken)
    {
        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            """
            SELECT COALESCE(
                (SELECT DriverId FROM VehicleCurrentLocation WHERE VehicleId = @VehicleId),
                (SELECT TOP 1 a.DriverId
                 FROM AssignmentHistory a
                 WHERE a.VehicleId = @VehicleId AND a.IsDeleted = 0
                   AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
                 ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC)
            )
            """,
            new { VehicleId = vehicleId },
            cancellationToken: cancellationToken));
    }
}
