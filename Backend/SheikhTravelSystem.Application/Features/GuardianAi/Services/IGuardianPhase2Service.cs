using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Application.Features.GuardianAi.Services;

public interface IGuardianEscalationPlanner
{
    IReadOnlyList<PlannedEscalationStep> BuildEscalationPlan(
        int riskScore,
        string? ownerPhone,
        string? ownerEmail,
        IReadOnlyList<EmergencyContactDto> emergencyContacts);
}

public sealed record PlannedEscalationStep(
    int EscalationLevel,
    string Channel,
    string Recipient,
    string Summary);

public interface IGuardianPhase2Repository
{
    Task<IReadOnlyList<SecurityRiskAssessmentDto>> GetRiskAssessmentsAsync(int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<EmergencyContactDto>> GetEmergencyContactsAsync(int tenantId, int vehicleId, CancellationToken ct = default);
    Task<EmergencyContactDto> AddEmergencyContactAsync(int tenantId, int vehicleId, UpsertEmergencyContactDto dto, string actor = "operator", CancellationToken ct = default);
    Task<bool> DeleteEmergencyContactAsync(int tenantId, int contactId, string actor = "operator", CancellationToken ct = default);
    Task<IReadOnlyList<NotificationDeliveryDto>> GetDeliveriesAsync(int? tenantId, long? alertId = null, long? incidentId = null, int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<NotificationDeliveryDto>> EscalateAlertAsync(int? tenantId, long alertId, int targetLevel, string actor, CancellationToken ct = default);
    Task<IReadOnlyList<TheftIncidentDto>> GetTheftIncidentsAsync(int? tenantId, string? status = null, int limit = 100, CancellationToken ct = default);
    Task<TheftIncidentDto> ReportVehicleStolenAsync(int tenantId, int? userId, string actorName, ReportVehicleStolenRequest request, CancellationToken ct = default);
    Task<TheftIncidentDto?> OpenIncidentFromAlertAsync(long alertId, string actor, string? notes = null, CancellationToken ct = default);
    Task<bool> HandleVoiceCallStatusAsync(long alertId, string? callSid, string? callStatus, CancellationToken ct = default);
    Task<TheftIncidentDto?> UpdateTheftIncidentAsync(int? tenantId, long incidentId, UpdateTheftIncidentRequest request, string actor, CancellationToken ct = default);
    Task<IReadOnlyList<IncidentLocationDto>> GetIncidentLocationsAsync(int? tenantId, long incidentId, int limit = 200, CancellationToken ct = default);
    Task<TheftIncidentReportDto?> GetIncidentReportAsync(int? tenantId, long incidentId, CancellationToken ct = default);
    Task<PublicSharedIncidentDto?> GetLiveSharedIncidentAsync(string token, CancellationToken ct = default);
    Task<bool> RevokeLiveShareTokenAsync(int? tenantId, long incidentId, string actor, CancellationToken ct = default);
    Task<IReadOnlyList<SecurityAuditLogDto>> GetAuditLogsAsync(int? tenantId, int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<SecurityOperatorDto>> GetOperatorsAsync(int? tenantId, CancellationToken ct = default);
    Task<SecurityOperatorDto> AddOperatorAsync(int tenantId, CreateSecurityOperatorRequest request, CancellationToken ct = default);
    Task<bool> SetOperatorDutyAsync(int? tenantId, int operatorId, bool isOnDuty, CancellationToken ct = default);
    Task<TheftIncidentDto?> AssignOperatorToIncidentAsync(int? tenantId, long incidentId, int operatorId, string actor, CancellationToken ct = default);
}
