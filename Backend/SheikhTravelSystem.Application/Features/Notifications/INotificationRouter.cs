using System.Data;

namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Decides which notification pipeline owns a given GPS event when both the Guardian AI
/// pipeline and the ERP NotificationCenter pipeline would otherwise fire for it.
///
/// Rule the router encodes:
///   Guardian WINS for security events on an armed vehicle (unauthorized ignition,
///   geofence breach, offline) — it produces a tiered, escalating, voice-call capable
///   alert that already supersedes the ERP's single-shot notification.
///   ERP WINS for ops events on an unarmed vehicle, and for everything Guardian
///   does not touch (harsh braking, speed, trip lifecycle, fuel, maintenance, etc).
///
/// Call this from inside an ERP dispatcher BEFORE it builds the NotificationDecisionRequest.
/// Returning true means "Guardian is about to alert on this; do not also emit the ERP
/// notification, otherwise the customer gets two SMS with different wording for the same event."
///
/// The implementation reads VehicleSecurityProfiles once (using the caller's open connection
/// to avoid a second round-trip during ingest) and mirrors the exact gating that
/// GuardianInlineIngestService.EvaluateGpsAlertAsync applies. If a vehicle has no profile
/// row at all, Guardian will never alert for it and this method returns false.
/// </summary>
public interface INotificationRouter
{
    Task<bool> ShouldSuppressErpAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        string eventType,
        CancellationToken cancellationToken = default);
}
