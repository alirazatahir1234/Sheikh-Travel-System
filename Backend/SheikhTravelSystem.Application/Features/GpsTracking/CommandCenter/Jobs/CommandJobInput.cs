using System.Text.Json;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;

/// <summary>
/// Turns what the page sends into the stored shape and checks it against the company's own data
/// (its trackers, branches, geofences). Shared by the create and update handlers.
/// </summary>
public sealed class CommandJobInput(
    ICommandJobsRepository repository,
    ITenantContext tenantContext,
    ITenantTimeZoneResolver timeZones,
    ICurrentUserService currentUser)
{
    public int TenantId => tenantContext.GetRequiredTenantId();
    public int? UserId => currentUser.UserId;

    public async Task<TimeZoneInfo> ZoneAsync(CancellationToken ct)
        => TenantTimeZoneHelper.Resolve(await ZoneIdAsync(ct), timeZones.DefaultTimeZoneId);

    public Task<string> ZoneIdAsync(CancellationToken ct) => timeZones.GetTenantTimeZoneIdAsync(TenantId, ct);

    /// <summary>The person saving a job must be allowed to send its command themselves.</summary>
    public string? PermissionProblem(string commandType)
    {
        var definition = GpsCommandCatalog.Find(commandType);
        if (definition is null) return "Unknown command.";
        return currentUser.HasPermission(definition.Permission)
            ? null
            : $"You are not allowed to send {definition.Label}, so you cannot schedule or automate it.";
    }

    public async Task<(CommandScheduleRecord? Record, DateTime? NextRunUtc, string? Error)> ScheduleAsync(
        SaveCommandScheduleDto dto, CancellationToken ct)
    {
        var tenantId = TenantId;
        var deviceIds = (dto.DeviceIds ?? []).Where(id => id > 0).Distinct().ToList();

        if (dto.Target == ScheduleTarget.Devices)
        {
            if (deviceIds.Count == 0) return (null, null, "Choose at least one vehicle.");
            var own = await repository.FilterTenantDevicesAsync(tenantId, deviceIds, ct);
            if (own.Count != deviceIds.Count) return (null, null, "One of the chosen vehicles was not found.");
        }
        if (dto.Target == ScheduleTarget.Branch
            && (dto.BranchId is not > 0 || !await repository.BranchBelongsToTenantAsync(tenantId, dto.BranchId.Value, ct)))
            return (null, null, "Choose a branch of this company.");

        var zoneId = await ZoneIdAsync(ct);
        var zone = TenantTimeZoneHelper.Resolve(zoneId, timeZones.DefaultTimeZoneId);
        var onceAt = CommandScheduleRules.ParseLocalDateTime(dto.OnceAtLocal);
        var time = CommandScheduleRules.ParseTime(dto.TimeOfDay);
        var days = CommandScheduleRules.ParseDays(string.Join(',', dto.Days ?? []));

        var next = CommandScheduleRules.NextRunUtc(dto.Recurrence, onceAt, time, days, zone, DateTime.UtcNow);
        if (next is null)
            return (null, null, dto.Recurrence == ScheduleRecurrence.Once
                ? "Choose a date and time in the future."
                : "Choose the time (and for weekly, the days) the command is sent.");

        var record = new CommandScheduleRecord(
            dto.Name.Trim(),
            dto.CommandType,
            dto.Attributes is { Count: > 0 } ? JsonSerializer.Serialize(dto.Attributes) : null,
            dto.Target,
            dto.Target == ScheduleTarget.Devices ? JsonSerializer.Serialize(deviceIds) : null,
            dto.Target == ScheduleTarget.Branch ? dto.BranchId : null,
            dto.Recurrence,
            dto.Recurrence == ScheduleRecurrence.Once ? onceAt : null,
            dto.Recurrence == ScheduleRecurrence.Once ? null : time,
            dto.Recurrence == ScheduleRecurrence.Weekly ? CommandScheduleRules.FormatDays(days) : null,
            zone.Id);
        return (record, next, null);
    }

    public async Task<(CommandAutomationRecord? Record, string? Error)> AutomationAsync(
        SaveCommandAutomationDto dto, CancellationToken ct)
    {
        var tenantId = TenantId;
        var types = (dto.AlertTypes ?? [])
            .Select(t => t.Trim().ToLowerInvariant())
            .Where(t => t.Length > 0)
            .Distinct()
            .ToList();

        if (dto.Trigger == AutomationTrigger.Alert)
        {
            if (types.Count == 0) return (null, "Choose at least one alert.");
            if (types.Any(t => !CommandAutomationRules.AlertTypes.Contains(t))) return (null, "Unknown alert type.");
        }

        if (dto.GeofenceId is > 0 && !await repository.GeofenceBelongsToTenantAsync(tenantId, dto.GeofenceId.Value, ct))
            return (null, "Choose a geofence of this company.");
        if (dto.BranchId is > 0 && !await repository.BranchBelongsToTenantAsync(tenantId, dto.BranchId.Value, ct))
            return (null, "Choose a branch of this company.");

        var start = CommandScheduleRules.ParseTime(dto.WindowStart);
        var end = CommandScheduleRules.ParseTime(dto.WindowEnd);
        if ((start is null) != (end is null)) return (null, "Give both ends of the time window, or neither.");

        var alertTrigger = dto.Trigger == AutomationTrigger.Alert;
        var record = new CommandAutomationRecord(
            dto.Name.Trim(),
            dto.Trigger,
            alertTrigger ? string.Join(',', types) : null,
            alertTrigger && dto.GeofenceId is > 0 ? dto.GeofenceId : null,
            alertTrigger ? start : null,
            alertTrigger ? end : null,
            alertTrigger && types.Contains("offline") && dto.OfflineHours is > 0 ? dto.OfflineHours : null,
            alertTrigger ? 0 : Math.Clamp(dto.RentalGraceHours ?? 24, 0, 24 * 30),
            dto.BranchId is > 0 ? dto.BranchId : null,
            dto.CommandType,
            dto.RepeatEveryMinutes is > 0 && dto.RepeatForMinutes is > 0 ? dto.RepeatEveryMinutes : null,
            dto.RepeatEveryMinutes is > 0 && dto.RepeatForMinutes is > 0 ? dto.RepeatForMinutes : null,
            dto.NotifySupervisors);
        return (record, null);
    }
}
