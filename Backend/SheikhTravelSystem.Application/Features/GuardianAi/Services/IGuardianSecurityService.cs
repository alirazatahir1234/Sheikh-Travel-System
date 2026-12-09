using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Application.Features.GuardianAi.Services;

public interface IGuardianRiskScorer
{
    GuardianRiskScoreOutput Evaluate(
        string eventType,
        int baseRulePoints,
        bool isArmed,
        bool isWithinAuthorizedHours,
        IReadOnlyCollection<string> recentDistinctEventTypesLast30Min);

    bool IsWithinAuthorizedHours(int utcOrLocalHour, int? startHour, int? endHour);
}

public sealed record GuardianRiskScoreOutput(
    int RiskScore,
    string RiskLevel,
    string SecurityStatus,
    string RecommendedAction);

public interface IGuardianSecurityRepository
{
    Task<GuardianOverviewDto> GetOverviewAsync(int? tenantId, CancellationToken ct = default);
    Task<VehicleSecurityProfileDto> GetOrCreateProfileAsync(int tenantId, int vehicleId, CancellationToken ct = default);
    Task<VehicleSecurityProfileDto> UpsertProfileAsync(int tenantId, int vehicleId, UpsertVehicleSecurityProfileDto dto, string actor = "system", CancellationToken ct = default);
    Task<IReadOnlyList<SecurityRuleDto>> GetRulesAsync(int? tenantId, CancellationToken ct = default);
    Task<SecurityRuleDto?> UpdateRuleAsync(int? tenantId, int ruleId, UpdateSecurityRuleRequest request, string actor = "system", CancellationToken ct = default);
    Task<IReadOnlyList<SecurityAlertDto>> GetAlertsAsync(int? tenantId, string? status, int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<DeviceTamperEventDto>> GetTamperEventsAsync(int? tenantId, int limit = 100, CancellationToken ct = default);
    Task<bool> AcknowledgeAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default);
    Task<bool> ResolveAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default);
    Task<GuardianRiskEvaluationResult> EvaluateAndRecordEventAsync(int tenantId, EvaluateSecurityEventRequest request, CancellationToken ct = default);
    Task<GuardianKpisDto> GetKpisAsync(int? tenantId, CancellationToken ct = default);
    Task<VehicleSecurityOwnerDto> GetOwnerAsync(int tenantId, int vehicleId, CancellationToken ct = default);
    Task<VehicleSecurityOwnerDto> SetOwnerAsync(int tenantId, int vehicleId, SetVehicleSecurityOwnerRequest request, string actor = "system", CancellationToken ct = default);
    Task<GuardianNotificationPreferenceDto> GetNotificationPreferenceAsync(int tenantId, int? userId, int? vehicleId = null, CancellationToken ct = default);
    Task<GuardianNotificationPreferenceDto> UpsertNotificationPreferenceAsync(int tenantId, int? userId, UpsertGuardianNotificationPreferenceRequest request, string actor = "system", CancellationToken ct = default);
    Task WriteAuditAsync(int tenantId, int? vehicleId, long? incidentId, long? alertId, string action, string actor, string details, CancellationToken ct = default);

    // --- Guardian AI tenant settings (auto-arming feature flag + defaults) ---

    Task<GuardianAiSettingsDto> GetSettingsAsync(int tenantId, CancellationToken ct = default);

    Task<GuardianAiSettingsDto> UpsertSettingsAsync(
        int tenantId, UpsertGuardianAiSettingsRequest request, string actor = "system", CancellationToken ct = default);

    // --- Guardian AI auto-arming hooks ---

    /// <summary>Starts the auto-arm countdown for a vehicle whose ignition just went off while in Automatic mode.</summary>
    Task ScheduleAutoArmAsync(int tenantId, int vehicleId, DateTime autoArmAtUtc, CancellationToken ct = default);

    /// <summary>Clears any pending auto-arm countdown (e.g. ignition came back on, or mode changed).</summary>
    Task CancelAutoArmAsync(int tenantId, int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Records an authorised ignition: disarms if armed, clears any countdown, stamps the driver.
    /// Returns true if any state actually changed (used to decide whether to publish SignalR).
    /// </summary>
    Task<bool> RecordAuthorizedIgnitionAsync(
        int tenantId, int vehicleId, int driverId, DateTime occurredAtUtc, CancellationToken ct = default);

    /// <summary>Vehicles whose auto-arm countdown has elapsed. Filtered by tenant AutoArmEnabled.</summary>
    Task<IReadOnlyList<AutoArmCandidateRow>> GetDueAutoArmCandidatesAsync(DateTime nowUtc, CancellationToken ct = default);

    /// <summary>
    /// Flips IsArmed on, snapshots the parking anchor, clears AutoArmAt. Returns true on success.
    /// </summary>
    Task<bool> MarkAutoArmedAsync(int tenantId, int vehicleId, DateTime nowUtc, CancellationToken ct = default);
}

/// <summary>Row returned by GetDueAutoArmCandidatesAsync — used by the hosted worker.</summary>
public sealed record AutoArmCandidateRow(int TenantId, int VehicleId, DateTime AutoArmAt);
