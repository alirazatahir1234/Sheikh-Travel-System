using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

/// <summary>
/// Announces the tracker alerts that used to be written to the Alerts list and sent to nobody
/// (power cut, tow, tamper, low battery, low fuel, GPS lost, back online, device alarms).
/// Position ingest and Traccar event sync both call it; the decision engine's cooldown and its
/// per-recipient history check keep one event from being announced twice.
/// What each type says, and whether it goes by SMS, is in <see cref="VehicleAlertCatalog"/>.
/// </summary>
public static class GpsAlertNotifyDispatch
{
    /// <summary>
    /// A tracker that was out of coverage uploads its stored positions later. An old "low fuel" is
    /// noise by then; an old power cut or tow alarm still matters, so critical alerts are always sent.
    /// </summary>
    public static readonly TimeSpan MaxNotifyAge = TimeSpan.FromMinutes(30);

    public static bool Handles(string? eventType) => VehicleAlertCatalog.TryGet(eventType, out _);

    /// <summary>The inbox type; alerts without a type of their own keep the one they always had.</summary>
    public static NotificationType TypeFor(string eventType) => eventType.Trim().ToLowerInvariant() switch
    {
        "power_cut" => NotificationType.PowerCut,
        "low_battery" => NotificationType.LowBattery,
        _ => NotificationType.TripDelayed
    };

    public static bool IsFreshEnough(string eventType, DateTime eventTimeUtc, DateTime nowUtc) =>
        VehicleAlertCatalog.TryGet(eventType, out var profile)
        && (profile.Priority >= 4 || nowUtc - eventTimeUtc <= MaxNotifyAge);

    public static async Task DispatchAsync(
        INotificationDecisionEngine decisionEngine,
        IDbConnection connection,
        int? tenantId,
        int vehicleId,
        int alertId,
        string eventType,
        string detail,
        DateTime eventTimeUtc,
        CancellationToken cancellationToken = default,
        string? smsEvent = null)
    {
        if (alertId <= 0 || !VehicleAlertCatalog.TryGet(eventType, out var profile))
            return;

        if (!IsFreshEnough(eventType, eventTimeUtc, DateTime.UtcNow))
            return;

        // The vehicle decides the company; a caller's tenant id is only used to make sure the vehicle is its own.
        var vehicle = await connection.QueryFirstOrDefaultAsync<(int? TenantId, string? PlateNumber, string? Name)>(
            new CommandDefinition(
                """
                SELECT TenantId, RegistrationNumber AS PlateNumber, Name
                FROM Vehicles
                WHERE Id = @Id AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
                """,
                new { Id = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (vehicle.TenantId is not int vehicleTenantId || vehicleTenantId <= 0)
            return;

        var label = !string.IsNullOrWhiteSpace(vehicle.PlateNumber)
            ? vehicle.PlateNumber.Trim()
            : !string.IsNullOrWhiteSpace(vehicle.Name)
                ? vehicle.Name.Trim()
                : $"#{vehicleId}";

        var text = string.IsNullOrWhiteSpace(detail) ? profile.Title : detail.Trim().TrimEnd('.');

        IReadOnlyList<string> channels = profile.Sms
            ? [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push, NotificationChannels.Sms]
            : [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push];

        await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
            eventType.Trim().ToLowerInvariant(),
            profile.Title,
            $"Vehicle {label}: {text}.",
            TypeFor(eventType),
            ReferenceId: vehicleId,
            AlertEventId: alertId,
            TenantId: vehicleTenantId,
            SuggestedPriority: profile.Priority,
            RequestedChannels: channels,
            VehicleId: vehicleId,
            SmsEvent: string.IsNullOrWhiteSpace(smsEvent) ? profile.SmsEvent : smsEvent.Trim(),
            EventTimeUtc: eventTimeUtc), cancellationToken);
    }
}
