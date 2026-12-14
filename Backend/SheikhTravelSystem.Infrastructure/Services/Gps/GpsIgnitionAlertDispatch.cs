using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

/// <summary>
/// Shared notification dispatch for ignition ON/OFF alerts (position ingest + Traccar event sync).
/// Whichever path sees the ACC edge first notifies; the other finds the recent alert and stays quiet.
/// </summary>
public static class GpsIgnitionAlertDispatch
{
    public const string IgnitionOn = "ignition_on";
    public const string IgnitionOff = "ignition_off";

    /// <summary>Debounce window for ACC flapping and for the two ingest paths racing each other.</summary>
    public const int DedupMinutes = 2;

    /// <summary>Events replayed after a restart (30-minute lookback) are stored but not pushed as new.</summary>
    public static readonly TimeSpan MaxNotifyAge = TimeSpan.FromMinutes(5);

    public static bool IsIgnitionEvent(string? eventType) =>
        string.Equals(eventType, IgnitionOn, StringComparison.OrdinalIgnoreCase)
        || string.Equals(eventType, IgnitionOff, StringComparison.OrdinalIgnoreCase);

    public static bool IsFreshEnough(DateTime eventTimeUtc, DateTime nowUtc) =>
        nowUtc - eventTimeUtc <= MaxNotifyAge;

    /// <summary>True when another alert of the same ignition type exists for the vehicle inside the dedup window.</summary>
    public static Task<bool> HasRecentSameAsync(
        IDbConnection connection,
        int vehicleId,
        string eventType,
        DateTime timestampUtc,
        int? excludeAlertId,
        CancellationToken cancellationToken = default) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents
                WHERE VehicleId = @VehicleId AND EventType = @EventType AND IsDeleted = 0
                  AND Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
                  AND (@ExcludeId IS NULL OR Id <> @ExcludeId)
              ) THEN 1 ELSE 0 END",
            new { VehicleId = vehicleId, EventType = eventType, Minutes = DedupMinutes, Timestamp = timestampUtc, ExcludeId = excludeAlertId },
            cancellationToken: cancellationToken));

    public static async Task DispatchAsync(
        INotificationDecisionEngine decisionEngine,
        IDbConnection connection,
        int vehicleId,
        int alertId,
        bool ignitionOn,
        CancellationToken cancellationToken = default,
        INotificationRouter? router = null,
        DateTime? eventTimeUtc = null)
    {
        var vehicle = await connection.QueryFirstOrDefaultAsync<(int? TenantId, string? PlateNumber, string? Name)>(
            new CommandDefinition(
                "SELECT TenantId, RegistrationNumber AS PlateNumber, Name FROM Vehicles WHERE Id = @Id AND IsDeleted = 0",
                new { Id = vehicleId },
                cancellationToken: cancellationToken));

        if (vehicle.TenantId is null or <= 0)
            return;

        var eventType = ignitionOn ? IgnitionOn : IgnitionOff;

        // On an armed vehicle, Guardian raises a tiered unauthorized-ignition alert that
        // supersedes this plain "Ignition ON" notification. Asking the router here keeps the
        // ERP SMS from firing alongside Guardian's. ignition_off always continues (Guardian
        // uses it only to schedule auto-arm, never to notify). The parameter is optional so
        // other callers of this static helper keep working until they wire the router too.
        var guardianSuppressed = router is not null
            && await router.ShouldSuppressErpAsync(
                connection, vehicle.TenantId.Value, vehicleId, eventType, cancellationToken);

        var label = !string.IsNullOrWhiteSpace(vehicle.PlateNumber)
            ? vehicle.PlateNumber.Trim()
            : !string.IsNullOrWhiteSpace(vehicle.Name)
                ? vehicle.Name.Trim()
                : $"#{vehicleId}";

        // Guardian handles bell/push for armed vehicles; SMS still goes through the ERP pipeline.
        var channels = guardianSuppressed
            ? [NotificationChannels.Sms]
            : new[]
            {
                NotificationChannels.InApp, NotificationChannels.Browser,
                NotificationChannels.Push, NotificationChannels.Sms
            };

        await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
            eventType,
            ignitionOn ? "Ignition ON" : "Ignition OFF",
            ignitionOn
                ? $"Vehicle {label}: ignition / ACC turned ON."
                : $"Vehicle {label}: ignition / ACC turned OFF.",
            NotificationType.EngineCommandSent,
            ReferenceId: vehicleId,
            AlertEventId: alertId,
            TenantId: vehicle.TenantId,
            SuggestedPriority: 3,
            RequestedChannels: channels,
            VehicleId: vehicleId,
            SmsEvent: ignitionOn ? "Ignition ON" : "Ignition OFF",
            EventTimeUtc: eventTimeUtc), cancellationToken);
    }
}
