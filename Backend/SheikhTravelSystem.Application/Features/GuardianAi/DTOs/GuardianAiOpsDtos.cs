namespace SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

public sealed record SecurityOperatorDto(
    int Id,
    int TenantId,
    int? UserId,
    string FullName,
    string? Email,
    string? Phone,
    bool IsOnDuty,
    int ActiveIncidentCount,
    DateTime CreatedAt);

public sealed record CreateSecurityOperatorRequest(
    string FullName,
    string? Email = null,
    string? Phone = null,
    int? UserId = null,
    bool IsOnDuty = true);

public sealed record UpdateOperatorDutyRequest(bool IsOnDuty);

public sealed record AssignIncidentOperatorRequest(int OperatorId);
