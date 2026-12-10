namespace SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

public sealed record SecurityRiskAssessmentDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    long? SecurityEventId,
    int RiskScore,
    string RiskLevel,
    string? CorrelatedFactorsJson,
    string AssessmentSummary,
    DateTime AssessedAt);

public sealed record EmergencyContactDto(
    int Id,
    int TenantId,
    int VehicleId,
    string Name,
    string? Relationship,
    string PhoneNumber,
    string? WhatsAppNumber,
    string? Email,
    int PriorityOrder,
    bool ReceiveSms,
    bool ReceiveWhatsApp,
    bool ReceiveVoiceCall,
    bool IsActive);

public sealed record UpsertEmergencyContactDto(
    string Name,
    string? Relationship,
    string PhoneNumber,
    string? WhatsAppNumber,
    string? Email,
    int PriorityOrder = 1,
    bool ReceiveSms = true,
    bool ReceiveWhatsApp = true,
    bool ReceiveVoiceCall = true);

public sealed record NotificationDeliveryDto(
    long Id,
    int TenantId,
    long? SecurityAlertId,
    long? TheftIncidentId,
    string Channel,
    int EscalationLevel,
    string Recipient,
    string Status,
    int AttemptCount,
    string? ProviderReference,
    DateTime? LastAttemptAt,
    DateTime CreatedAt);

public sealed record TheftIncidentDto(
    long Id,
    int TenantId,
    string IncidentNumber,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    string? ReportedByName,
    string? DeviceImei,
    double? LastKnownLatitude,
    double? LastKnownLongitude,
    string? LastKnownAddress,
    DateTime ReportedAt,
    string Status,
    string? AssignedOperatorName,
    string? LiveShareToken,
    DateTime? LiveShareExpiresAt,
    string? PoliceReportReference,
    string? RecoveryNotes,
    DateTime? ClosedAt,
    string? CompanyName = null);

public sealed record TheftIncidentReportDto(
    TheftIncidentDto Incident,
    IReadOnlyList<SecurityAuditLogDto> Timeline,
    IReadOnlyList<IncidentLocationDto> Locations,
    DateTime GeneratedAtUtc);

/// <summary>
/// Minimal public view returned by the anonymous live-share link.
/// Intentionally omits tracker IMEI, TenantId, reporter/operator names, and internal notes.
/// </summary>
public sealed record PublicSharedIncidentDto(
    string IncidentNumber,
    string VehicleName,
    string PlateNumber,
    string Status,
    DateTime ReportedAt,
    double? LastKnownLatitude,
    double? LastKnownLongitude,
    string? LastKnownAddress,
    DateTime? LiveShareExpiresAt);

public sealed record ReportVehicleStolenRequest(
    int VehicleId,
    string? Notes = null,
    string? PoliceReportReference = null,
    int? LiveShareTtlHours = null);

public sealed record UpdateTheftIncidentRequest(
    string Status,
    string? AssignedOperatorName = null,
    string? PoliceReportReference = null,
    string? RecoveryNotes = null);

public sealed record IncidentLocationDto(
    long Id,
    long TheftIncidentId,
    double Latitude,
    double Longitude,
    decimal? Speed,
    decimal? Heading,
    bool? Ignition,
    DateTime RecordedAt);

public sealed record SecurityAuditLogDto(
    long Id,
    int TenantId,
    int? VehicleId,
    long? TheftIncidentId,
    long? SecurityAlertId,
    string Action,
    string Actor,
    string? Details,
    DateTime CreatedAt);
