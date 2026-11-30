using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;

// Command Center (design: "SheikhGo Nexus — Command Center", v1.0, 29 Nov 2026).
// One lifecycle for every remote command, whether an operator, a bulk send, an approval
// or an automation started it:
//   PendingApproval → (armed) → pending → sent → acknowledged
//   ends: failed · timeout · cancelled · expired · not_configured

/// <summary>Status values stored in <c>GpsDeviceCommands.Status</c>.</summary>
public static class GpsCommandStatuses
{
    public const string PendingApproval = "PendingApproval";
    public const string Pending = "pending";
    /// <summary>Approved (or not needing approval) but held until the vehicle is safely slow.</summary>
    public const string Armed = "armed";
    public const string Sent = "sent";
    public const string Acknowledged = "acknowledged";
    public const string Failed = "failed";
    public const string Timeout = "timeout";
    public const string Cancelled = "cancelled";
    /// <summary>Not delivered inside its window; never sent late.</summary>
    public const string Expired = "expired";
    public const string NotConfigured = "not_configured";
}

/// <summary>Per-company safety rules for remote commands. Defaults apply until a company saves its own.</summary>
public sealed record CommandCenterSettings(
    decimal EngineCutoffMaxSpeedKmh = 10m,
    int MaxPositionAgeMinutes = 10,
    bool RequireApprovalForCritical = true,
    int CriticalExpiryMinutes = 10,
    int ArmedMaxMinutes = 120,
    int ApprovalTimeoutMinutes = 60)
{
    public static CommandCenterSettings Default { get; } = new();

    /// <summary>Keeps saved values inside sane bounds so a typo cannot disable a safety rule.</summary>
    public CommandCenterSettings Normalized() => this with
    {
        EngineCutoffMaxSpeedKmh = Math.Clamp(EngineCutoffMaxSpeedKmh, 3m, 50m),
        MaxPositionAgeMinutes = Math.Clamp(MaxPositionAgeMinutes, 1, 120),
        CriticalExpiryMinutes = Math.Clamp(CriticalExpiryMinutes, 2, 120),
        ArmedMaxMinutes = Math.Clamp(ArmedMaxMinutes, 10, 1440),
        ApprovalTimeoutMinutes = Math.Clamp(ApprovalTimeoutMinutes, 5, 1440)
    };
}

public enum CommandRisk { Safe, Caution, Critical }

public enum CutoffOutcome { Allow, Arm }

public sealed record CutoffDecision(CutoffOutcome Outcome, string? Reason)
{
    public bool Allowed => Outcome == CutoffOutcome.Allow;
}

/// <summary>Pure command rules — no SQL, unit-tested.</summary>
public static class GpsCommandPolicy
{
    /// <summary>Commands that can stop a vehicle: engine cut-off, or a relay wired as the immobiliser.</summary>
    public static bool IsEngineSafetyCommand(string commandType, string? relayPurpose) =>
        string.Equals(commandType, "engineStop", StringComparison.OrdinalIgnoreCase)
        || GpsCommandSafetyRules.RelayNeedsEngineSafetyCheck(commandType, relayPurpose);

    public static CommandRisk RiskOf(string commandType) => commandType switch
    {
        "engineStop" or "relayOn" or "relayOff" => CommandRisk.Critical,
        "engineResume" or "restart" or "server" or "heartbeat" or "timezone" or "custom" or "customSms" => CommandRisk.Caution,
        _ => CommandRisk.Safe
    };

    /// <summary>Minutes a command may wait for delivery before it expires (design, page 9).</summary>
    public static int ExpiryMinutes(string commandType, CommandCenterSettings settings) => commandType switch
    {
        "engineStop" or "relayOn" or "relayOff" => settings.CriticalExpiryMinutes,
        "engineResume" or "restart" or "custom" or "customSms" => 30,
        "heartbeat" or "server" or "timezone" => 720,
        _ => 5
    };

    /// <summary>Critical commands are not offered in a tenant bulk send.</summary>
    public static bool AllowedInBulk(string commandType) => RiskOf(commandType) != CommandRisk.Critical;

    /// <summary>
    /// Speed interlock. Never cut a moving engine, and never trust an old position: when the last fix
    /// is missing or older than the company's limit, or the vehicle is at or above the speed limit,
    /// the command is armed and sent by the arming worker once a fresh fix shows it slow enough.
    /// </summary>
    public static CutoffDecision EvaluateCutoff(
        DateTime? lastPositionUtc,
        decimal? speedKmh,
        DateTime nowUtc,
        CommandCenterSettings settings)
    {
        var limit = settings.EngineCutoffMaxSpeedKmh;
        if (lastPositionUtc is null)
            return new(CutoffOutcome.Arm, $"No position yet — waits for a fix below {limit:0.#} km/h.");

        var age = nowUtc - lastPositionUtc.Value;
        if (age > TimeSpan.FromMinutes(settings.MaxPositionAgeMinutes))
            return new(CutoffOutcome.Arm,
                $"Last position is {FormatAge(age)} old — waits for a fresh fix below {limit:0.#} km/h.");

        if (speedKmh is { } speed && speed >= limit)
            return new(CutoffOutcome.Arm, $"Moving at {speed:0} km/h — sends once below {limit:0.#} km/h.");

        return new(CutoffOutcome.Allow, null);
    }

    public static string FormatAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1) return $"{Math.Max(0, (int)age.TotalSeconds)} s";
        if (age.TotalHours < 1) return $"{(int)age.TotalMinutes} min";
        if (age.TotalDays < 1) return $"{(int)age.TotalHours} h {age.Minutes} min";
        return $"{(int)age.TotalDays} d";
    }
}

// ── DTOs ────────────────────────────────────────────────────────────────────

/// <summary>A tracker as the Command Center roster shows it: vehicle first, live state, capabilities.</summary>
public sealed record CommandDeviceDto(
    int Id,
    int? VehicleId,
    string? VehicleName,
    string? PlateNumber,
    string? DriverName,
    string UniqueId,
    string Name,
    string? Model,
    string? SimNumber,
    bool SupportsEngineCutoff,
    bool SupportsRelay,
    string? RelayPurpose,
    bool IsActive,
    bool IsOnline,
    bool IsTraccarLinked,
    DateTime? LastSeenAt,
    DateTime? LastPositionAt,
    decimal? LastSpeed,
    bool? LastIgnition,
    decimal? LastBatteryLevel,
    int? LastRssi,
    // EngineState: Enabled · Immobilised · Armed · AwaitingApproval · Sending
    string EngineState,
    int OpenCommandCount);

public sealed record CommandActivityItemDto(
    int Id,
    int GpsDeviceId,
    string? DeviceName,
    int? VehicleId,
    string? VehicleName,
    string? PlateNumber,
    string CommandType,
    string Label,
    string Risk,
    string Status,
    string? Transport,
    string? Reason,
    string? Note,
    string? Source,
    string? RequestedBy,
    string? RequestedByName,
    DateTime RequestedAt,
    string? ApprovedBy,
    string? ApprovedByName,
    DateTime? ApprovedAt,
    DateTime? CompletedAt,
    DateTime? ExpiresAt,
    DateTime? ArmedAt,
    string? ArmedReason,
    string? ErrorMessage,
    string? LastResponse,
    DateTime? LastResponseAt,
    int RetryCount,
    int MaxRetries,
    Guid? BatchId);

public sealed record CommandActivityPageDto(
    List<CommandActivityItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    Dictionary<string, int> StatusCounts);

public sealed record BulkSendDeviceCommandDto(
    List<int> GpsDeviceIds,
    string CommandType,
    string? Reason = null,
    string? Note = null,
    Dictionary<string, object>? Attributes = null);

public sealed record BulkSendItemResultDto(int GpsDeviceId, bool Success, int? CommandId, string Message);

public sealed record BulkSendResultDto(
    Guid BatchId,
    int Requested,
    int Accepted,
    int Rejected,
    List<BulkSendItemResultDto> Items);

// ── Queries & commands ──────────────────────────────────────────────────────

public record GetCommandDevicesQuery : IRequest<ApiResponse<List<CommandDeviceDto>>>;

public class GetCommandDevicesQueryHandler(IGpsDeviceRepository repository)
    : IRequestHandler<GetCommandDevicesQuery, ApiResponse<List<CommandDeviceDto>>>
{
    public Task<ApiResponse<List<CommandDeviceDto>>> Handle(GetCommandDevicesQuery request, CancellationToken cancellationToken)
        => repository.GetCommandDevicesAsync(cancellationToken);
}

public record GetCommandActivityQuery(
    int? GpsDeviceId = null,
    int? VehicleId = null,
    string? Status = null,
    string? CommandType = null,
    DateTime? From = null,
    DateTime? To = null,
    int Page = 1,
    int PageSize = 50) : IRequest<ApiResponse<CommandActivityPageDto>>;

public class GetCommandActivityQueryHandler(IGpsDeviceRepository repository)
    : IRequestHandler<GetCommandActivityQuery, ApiResponse<CommandActivityPageDto>>
{
    public Task<ApiResponse<CommandActivityPageDto>> Handle(GetCommandActivityQuery request, CancellationToken cancellationToken)
        => repository.GetCommandActivityAsync(request, cancellationToken);
}

public record GetCommandCenterSettingsQuery : IRequest<ApiResponse<CommandCenterSettings>>;

public class GetCommandCenterSettingsQueryHandler(IGpsDeviceRepository repository, ITenantContext tenantContext)
    : IRequestHandler<GetCommandCenterSettingsQuery, ApiResponse<CommandCenterSettings>>
{
    public async Task<ApiResponse<CommandCenterSettings>> Handle(GetCommandCenterSettingsQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var settings = await repository.GetCommandCenterSettingsAsync(tenantId, cancellationToken);
        return ApiResponse<CommandCenterSettings>.SuccessResponse(settings);
    }
}

public record UpdateCommandCenterSettingsCommand(CommandCenterSettings Settings)
    : IRequest<ApiResponse<CommandCenterSettings>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "GpsCommandCenterSettings";
    public int? AuditEntityId => null;
}

public class UpdateCommandCenterSettingsCommandHandler(IGpsDeviceRepository repository)
    : IRequestHandler<UpdateCommandCenterSettingsCommand, ApiResponse<CommandCenterSettings>>
{
    public Task<ApiResponse<CommandCenterSettings>> Handle(UpdateCommandCenterSettingsCommand request, CancellationToken cancellationToken)
        => repository.SaveCommandCenterSettingsAsync(request.Settings.Normalized(), cancellationToken);
}

public record BulkSendDeviceCommandCommand(BulkSendDeviceCommandDto Request)
    : IRequest<ApiResponse<BulkSendResultDto>>, IAuditableCommand
{
    public string AuditAction => "BulkSend";
    public string AuditEntityName => "GpsDeviceCommand";
    public int? AuditEntityId => null;
}

/// <summary>
/// One command to many trackers. Each device goes through the normal send path (permission,
/// capability, duplicate, safety, approval), so a bulk send can never bypass a rule.
/// </summary>
public class BulkSendDeviceCommandCommandHandler(IMediator mediator, ICurrentUserService currentUser)
    : IRequestHandler<BulkSendDeviceCommandCommand, ApiResponse<BulkSendResultDto>>
{
    public const int MaxDevices = 200;

    public async Task<ApiResponse<BulkSendResultDto>> Handle(BulkSendDeviceCommandCommand request, CancellationToken cancellationToken)
    {
        var body = request.Request;
        var deviceIds = (body.GpsDeviceIds ?? []).Where(id => id > 0).Distinct().ToList();
        if (deviceIds.Count == 0)
            return ApiResponse<BulkSendResultDto>.FailResponse("Choose at least one vehicle.");
        if (deviceIds.Count > MaxDevices)
            return ApiResponse<BulkSendResultDto>.FailResponse($"A bulk send is limited to {MaxDevices} vehicles.");
        if (GpsCommandCatalog.Find(body.CommandType) is null)
            return ApiResponse<BulkSendResultDto>.FailResponse("Unknown command type.");
        if (!GpsCommandPolicy.AllowedInBulk(body.CommandType)
            && !currentUser.HasPermission(PlatformPermissions.GpsBulkExecute))
            return ApiResponse<BulkSendResultDto>.FailResponse(
                "Immobilise and relay commands are not available in a bulk send. Send them per vehicle.");

        var batchId = Guid.NewGuid();
        var items = new List<BulkSendItemResultDto>(deviceIds.Count);
        foreach (var deviceId in deviceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await mediator.Send(new SendDeviceCommandCommand(new SendDeviceCommandDto(
                deviceId,
                body.CommandType,
                body.Reason,
                body.Attributes is null ? null : new Dictionary<string, object>(body.Attributes),
                body.Note,
                "bulk",
                batchId)), cancellationToken);
            items.Add(new BulkSendItemResultDto(
                deviceId,
                result.Success,
                result.Success ? result.Data : null,
                string.IsNullOrWhiteSpace(result.Message) ? (result.Success ? "Queued." : "Failed.") : result.Message));
        }

        var accepted = items.Count(i => i.Success);
        return ApiResponse<BulkSendResultDto>.SuccessResponse(
            new BulkSendResultDto(batchId, deviceIds.Count, accepted, deviceIds.Count - accepted, items),
            $"{accepted} of {deviceIds.Count} vehicles accepted the command.");
    }
}
