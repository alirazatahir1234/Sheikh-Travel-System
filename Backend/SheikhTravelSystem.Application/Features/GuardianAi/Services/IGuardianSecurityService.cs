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
    Task<VehicleSecurityProfileDto> UpsertProfileAsync(int tenantId, int vehicleId, UpsertVehicleSecurityProfileDto dto, CancellationToken ct = default);
    Task<IReadOnlyList<SecurityRuleDto>> GetRulesAsync(int? tenantId, CancellationToken ct = default);
    Task<SecurityRuleDto?> UpdateRuleAsync(int? tenantId, int ruleId, UpdateSecurityRuleRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<SecurityAlertDto>> GetAlertsAsync(int? tenantId, string? status, int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<DeviceTamperEventDto>> GetTamperEventsAsync(int? tenantId, int limit = 100, CancellationToken ct = default);
    Task<bool> AcknowledgeAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default);
    Task<bool> ResolveAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default);
    Task<GuardianRiskEvaluationResult> EvaluateAndRecordEventAsync(int tenantId, EvaluateSecurityEventRequest request, CancellationToken ct = default);
    Task<GuardianKpisDto> GetKpisAsync(int? tenantId, CancellationToken ct = default);
    Task<VehicleSecurityOwnerDto> GetOwnerAsync(int tenantId, int vehicleId, CancellationToken ct = default);
    Task<VehicleSecurityOwnerDto> SetOwnerAsync(int tenantId, int vehicleId, SetVehicleSecurityOwnerRequest request, CancellationToken ct = default);
}
