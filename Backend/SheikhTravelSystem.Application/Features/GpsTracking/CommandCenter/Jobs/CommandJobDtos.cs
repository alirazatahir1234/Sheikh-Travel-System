namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;

// Wire types of schedules and automations. Enums are sent as their names; the ERP has a matching
// union for each in core/models/gps-command-jobs.model.ts.

/// <summary>One recurring (or one-off) command for a set of vehicles.</summary>
public sealed record CommandScheduleDto(
    int Id,
    string Name,
    string CommandType,
    string CommandLabel,
    IReadOnlyDictionary<string, string>? Attributes,
    ScheduleTarget Target,
    IReadOnlyList<int> DeviceIds,
    int? BranchId,
    string? BranchName,
    int VehicleCount,
    ScheduleRecurrence Recurrence,
    /// <summary>Company-local date and time of a one-off run, "yyyy-MM-ddTHH:mm".</summary>
    string? OnceAtLocal,
    /// <summary>Company-local time of a daily or weekly run, "HH:mm".</summary>
    string? TimeOfDay,
    /// <summary>Weekdays of a weekly run, Sunday = 0.</summary>
    IReadOnlyList<int> Days,
    string TimeZoneId,
    DateTime? NextRunUtc,
    DateTime? LastRunUtc,
    string? LastResult,
    Guid? LastBatchId,
    bool IsEnabled,
    string? CreatedByName,
    DateTime CreatedAtUtc);

public sealed record SaveCommandScheduleDto(
    string Name,
    string CommandType,
    Dictionary<string, string>? Attributes,
    ScheduleTarget Target,
    List<int>? DeviceIds,
    int? BranchId,
    ScheduleRecurrence Recurrence,
    string? OnceAtLocal,
    string? TimeOfDay,
    List<int>? Days,
    string? Reason);

/// <summary>"When this happens, send that command."</summary>
public sealed record CommandAutomationDto(
    int Id,
    string Name,
    AutomationTrigger Trigger,
    IReadOnlyList<string> AlertTypes,
    int? GeofenceId,
    string? GeofenceName,
    /// <summary>Company-local window start and end, "HH:mm"; null means all day.</summary>
    string? WindowStart,
    string? WindowEnd,
    int? OfflineHours,
    int RentalGraceHours,
    int? BranchId,
    string? BranchName,
    string CommandType,
    string CommandLabel,
    /// <summary>NeedsApproval or Auto.</summary>
    string Guard,
    int? RepeatEveryMinutes,
    int? RepeatForMinutes,
    bool NotifySupervisors,
    bool IsEnabled,
    int RunsLast24h,
    DateTime? LastRunUtc,
    string? CreatedByName,
    DateTime CreatedAtUtc);

public sealed record SaveCommandAutomationDto(
    string Name,
    AutomationTrigger Trigger,
    List<string>? AlertTypes,
    int? GeofenceId,
    string? WindowStart,
    string? WindowEnd,
    int? OfflineHours,
    int? RentalGraceHours,
    int? BranchId,
    string CommandType,
    int? RepeatEveryMinutes,
    int? RepeatForMinutes,
    bool NotifySupervisors,
    string? Reason);

public sealed record CommandAutomationRunDto(
    long Id,
    string TriggerKey,
    int Sequence,
    int? VehicleId,
    string? PlateNumber,
    DateTime DueAtUtc,
    AutomationRunStatus Status,
    int? CommandId,
    string? Message,
    DateTime? ProcessedAtUtc);

/// <summary>A schedule as stored, for saving: the rules have already checked it.</summary>
public sealed record CommandScheduleRecord(
    string Name,
    string CommandType,
    string? AttributesJson,
    ScheduleTarget Target,
    string? DeviceIdsJson,
    int? BranchId,
    ScheduleRecurrence Recurrence,
    DateTime? OnceAtLocal,
    TimeOnly? TimeOfDay,
    string? Days,
    string TimeZoneId);

/// <summary>An automation as stored, for saving.</summary>
public sealed record CommandAutomationRecord(
    string Name,
    AutomationTrigger Trigger,
    string? AlertTypes,
    int? GeofenceId,
    TimeOnly? WindowStart,
    TimeOnly? WindowEnd,
    int? OfflineHours,
    int RentalGraceHours,
    int? BranchId,
    string CommandType,
    int? RepeatEveryMinutes,
    int? RepeatForMinutes,
    bool NotifySupervisors);

// ── Worker rows ─────────────────────────────────────────────────────────────

public sealed record DueScheduleRow(
    int Id,
    int TenantId,
    string Name,
    string CommandType,
    string? AttributesJson,
    ScheduleTarget Target,
    string? DeviceIdsJson,
    int? BranchId,
    ScheduleRecurrence Recurrence,
    DateTime? OnceAtLocal,
    TimeOnly? TimeOfDay,
    string? Days,
    string TimeZoneId,
    DateTime NextRunUtc);

public sealed record NewAlertRow(
    long Id,
    int TenantId,
    int VehicleId,
    int? GpsDeviceId,
    int? BranchId,
    string EventType,
    int? GeofenceId,
    DateTime TimestampUtc);

public sealed record ActiveAutomationRow(
    int Id,
    int TenantId,
    string Name,
    AutomationTrigger Trigger,
    string? AlertTypes,
    int? GeofenceId,
    TimeOnly? WindowStart,
    TimeOnly? WindowEnd,
    int? OfflineHours,
    int RentalGraceHours,
    int? BranchId,
    string CommandType,
    int? RepeatEveryMinutes,
    int? RepeatForMinutes,
    bool NotifySupervisors);

public sealed record OverdueRentalRow(
    int RentalId,
    int TenantId,
    string RentalNumber,
    int VehicleId,
    int? GpsDeviceId,
    int? BranchId,
    DateTime EndAtUtc);

public sealed record PlannedAutomationRun(
    int TenantId,
    int AutomationId,
    string TriggerKey,
    int Sequence,
    int VehicleId,
    int? GpsDeviceId,
    DateTime DueAtUtc,
    DateTime? TriggerAtUtc);

public sealed record DueAutomationRunRow(
    long Id,
    int TenantId,
    int AutomationId,
    string AutomationName,
    string TriggerKey,
    int Sequence,
    int VehicleId,
    string? PlateNumber,
    int? GpsDeviceId,
    DateTime? TriggerAtUtc,
    string CommandType,
    int? OfflineHours,
    bool NotifySupervisors,
    bool AutomationEnabled);

/// <summary>A command whose status changed, for the notifier.</summary>
public sealed record ChangedCommandRow(
    int Id,
    int TenantId,
    string CommandType,
    string Status,
    string? RequestedBy,
    string? Reason,
    string? ErrorMessage,
    int? VehicleId,
    string? PlateNumber,
    string? Source,
    DateTime ChangedAtUtc);
