using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.SignalR;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

/// <summary>
/// One pass of the Command Center worker. Each step is separate, so one failing does not stop the
/// others, and each can be run on its own (the live tests do):
/// 1. due schedules are sent;
/// 2. new GPS alerts and overdue rentals become planned automation runs;
/// 3. due runs are sent (critical ones wait for approval);
/// 4. status changes are announced (bell + push, and SignalR to the company's open pages).
/// </summary>
public sealed class CommandJobsProcessor(
    ICommandJobsRepository repository,
    IGpsAutomatedCommandService commands,
    INotificationService notifications,
    ITenantTimeZoneResolver timeZones,
    IHubContext<NotificationHub> hub,
    ILogger<CommandJobsProcessor> logger)
{
    public const string AlertCursor = "alerts";
    public const string AnnounceCursor = "announce";

    /// <summary>An alert older than this is history, not a reason to send a command now.</summary>
    public static readonly TimeSpan StaleAlert = TimeSpan.FromHours(6);

    /// <summary>The most trackers one schedule run sends to.</summary>
    public const int MaxScheduleDevices = 500;

    private static readonly DateTime CursorEpoch = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly Dictionary<int, TimeZoneInfo> _zones = new();

    // ── 1. Schedules ────────────────────────────────────────────────────────

    public async Task<int> RunDueSchedulesAsync(DateTime nowUtc, CancellationToken ct)
    {
        var started = 0;
        foreach (var schedule in await repository.GetDueSchedulesAsync(nowUtc, 20, ct))
        {
            var zone = TenantTimeZoneHelper.Resolve(schedule.TimeZoneId, timeZones.DefaultTimeZoneId);
            var next = CommandScheduleRules.NextRunUtc(
                schedule.Recurrence, schedule.OnceAtLocal, schedule.TimeOfDay,
                CommandScheduleRules.ParseDays(schedule.Days), zone, nowUtc);

            // Another node may have taken it already.
            if (!await repository.ClaimScheduleRunAsync(schedule.TenantId, schedule.Id, schedule.NextRunUtc, next, nowUtc, ct))
                continue;

            var devices = await repository.ResolveScheduleDevicesAsync(
                schedule.TenantId, schedule.Target, CommandJobsRepositoryIds(schedule.DeviceIdsJson), schedule.BranchId, ct);
            var attributes = Infrastructure.Persistence.Repositories.CommandJobsRepository.ParseAttributes(schedule.AttributesJson);
            var batchId = Guid.NewGuid();
            var accepted = 0;
            foreach (var deviceId in devices.Take(MaxScheduleDevices))
            {
                var result = await commands.QueueAsync(new GpsAutomatedCommandRequest(
                    schedule.TenantId, deviceId, schedule.CommandType, $"Schedule \"{schedule.Name}\"",
                    "schedule", $"schedule:{schedule.Id}", attributes, null, batchId), ct);
                if (result.Success) accepted++;
            }

            var summary = devices.Count == 0
                ? "No active tracker matched."
                : $"{accepted} of {Math.Min(devices.Count, MaxScheduleDevices)} trackers queued.";
            await repository.RecordScheduleResultAsync(schedule.TenantId, schedule.Id, batchId, summary, ct);
            logger.LogInformation(
                "Command schedule {ScheduleId} of tenant {TenantId} ran: {Accepted}/{Total} queued, next run {NextRunUtc}.",
                schedule.Id, schedule.TenantId, accepted, devices.Count, next);
            started++;
        }
        return started;
    }

    private static IReadOnlyList<int> CommandJobsRepositoryIds(string? json)
        => Infrastructure.Persistence.Repositories.CommandJobsRepository.ParseIds(json);

    // ── 2a. Alerts → planned runs ───────────────────────────────────────────

    public async Task<int> PlanFromAlertsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var cursor = await repository.GetCursorAsync(AlertCursor, ct);
        var alerts = await repository.GetAlertsAfterAsync(cursor, 500, ct);
        if (alerts.Count == 0) return 0;

        var automations = (await repository.GetActiveAutomationsAsync(AutomationTrigger.Alert, ct))
            .GroupBy(a => a.TenantId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var planned = new List<PlannedAutomationRun>();
        foreach (var alert in alerts)
        {
            if (!automations.TryGetValue(alert.TenantId, out var rules) || alert.GpsDeviceId is null) continue;
            var zone = await ZoneAsync(alert.TenantId, ct);
            var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(alert.TimestampUtc, zone));

            foreach (var rule in rules)
            {
                if (rule.BranchId is { } branch && alert.BranchId != branch) continue;
                var condition = new AutomationCondition(
                    Infrastructure.Persistence.Repositories.CommandJobsRepository.SplitTypes(rule.AlertTypes),
                    rule.GeofenceId, rule.WindowStart, rule.WindowEnd, rule.OfflineHours, rule.RentalGraceHours);
                if (!CommandAutomationRules.MatchesAlert(condition, alert.EventType, alert.GeofenceId, local)) continue;

                var waitsForOffline = rule.OfflineHours is > 0
                    && string.Equals(alert.EventType, "offline", StringComparison.OrdinalIgnoreCase);
                if (!waitsForOffline && nowUtc - alert.TimestampUtc > StaleAlert) continue;

                var first = CommandAutomationRules.FirstRunUtc(alert.TimestampUtc, waitsForOffline ? rule.OfflineHours : null);
                var runs = CommandAutomationRules.NeedsApproval(rule.CommandType)
                    ? [first]
                    : CommandAutomationRules.PlannedRuns(first, rule.RepeatEveryMinutes, rule.RepeatForMinutes);
                var key = CommandAutomationRules.TriggerKey(AutomationTrigger.Alert, alert.Id);
                planned.AddRange(runs.Select((due, i) => new PlannedAutomationRun(
                    alert.TenantId, rule.Id, key, i, alert.VehicleId, alert.GpsDeviceId, due, alert.TimestampUtc)));
            }
        }

        var added = await repository.PlanRunsAsync(planned, ct);
        await repository.SetCursorAsync(AlertCursor, alerts.Max(a => a.Id), ct);
        return added;
    }

    // ── 2b. Overdue rentals → planned runs ──────────────────────────────────

    public async Task<int> PlanFromRentalsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var planned = new List<PlannedAutomationRun>();
        foreach (var rule in await repository.GetActiveAutomationsAsync(AutomationTrigger.RentalOverdue, ct))
        {
            var rentals = await repository.GetOverdueRentalsAsync(rule.TenantId, rule.RentalGraceHours, nowUtc, rule.BranchId, ct);
            foreach (var rental in rentals.Where(r => r.GpsDeviceId is not null))
            {
                var key = CommandAutomationRules.TriggerKey(AutomationTrigger.RentalOverdue, rental.RentalId);
                var runs = CommandAutomationRules.NeedsApproval(rule.CommandType)
                    ? [nowUtc]
                    : CommandAutomationRules.PlannedRuns(nowUtc, rule.RepeatEveryMinutes, rule.RepeatForMinutes);
                planned.AddRange(runs.Select((due, i) => new PlannedAutomationRun(
                    rule.TenantId, rule.Id, key, i, rental.VehicleId, rental.GpsDeviceId, due, rental.EndAtUtc)));
            }
        }
        return await repository.PlanRunsAsync(planned, ct);
    }

    // ── 3. Due runs → commands ──────────────────────────────────────────────

    public async Task<int> SendDueRunsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var sent = 0;
        foreach (var run in await repository.ClaimDueRunsAsync(nowUtc, 50, ct))
        {
            try
            {
                if (!run.AutomationEnabled)
                {
                    await repository.CompleteRunAsync(run.TenantId, run.Id, AutomationRunStatus.Skipped, null, "Automation is off.", ct);
                    continue;
                }
                if (run.GpsDeviceId is not int deviceId)
                {
                    await repository.CompleteRunAsync(run.TenantId, run.Id, AutomationRunStatus.Skipped, null, "The vehicle has no tracker.", ct);
                    continue;
                }
                if (run.OfflineHours is > 0 && run.TriggerAtUtc is { } wentOffline && run.TriggerKey.StartsWith("alert:", StringComparison.Ordinal)
                    && !await repository.IsDeviceSilentSinceAsync(run.TenantId, deviceId, wentOffline, ct))
                {
                    await repository.CompleteRunAsync(run.TenantId, run.Id, AutomationRunStatus.Skipped, null, "The tracker came back online.", ct);
                    continue;
                }

                var reason = run.TriggerKey.StartsWith("rental:", StringComparison.Ordinal)
                    ? $"Automation \"{run.AutomationName}\" · rental overdue and unpaid"
                    : $"Automation \"{run.AutomationName}\"";
                var result = await commands.QueueAsync(new GpsAutomatedCommandRequest(
                    run.TenantId, deviceId, run.CommandType, reason, "automation", $"automation:{run.AutomationId}",
                    null, run.TriggerKey), ct);

                if (result.Success)
                {
                    await repository.CompleteRunAsync(run.TenantId, run.Id, AutomationRunStatus.Queued, result.Data, result.Message, ct);
                    sent++;
                    if (run.NotifySupervisors && run.Sequence == 0)
                        await NotifySupervisorsAsync(run, ct);
                }
                else
                {
                    // "Already in flight" is not a failure: the earlier command is still on its way.
                    var inFlight = result.Message?.Contains("in flight", StringComparison.OrdinalIgnoreCase) == true;
                    await repository.CompleteRunAsync(run.TenantId, run.Id,
                        inFlight ? AutomationRunStatus.Skipped : AutomationRunStatus.Failed, null, result.Message, ct);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Automation run {RunId} of tenant {TenantId} failed.", run.Id, run.TenantId);
                await repository.CompleteRunAsync(run.TenantId, run.Id, AutomationRunStatus.Failed, null, "Unexpected error.", ct);
            }
        }
        return sent;
    }

    private async Task NotifySupervisorsAsync(DueAutomationRunRow run, CancellationToken ct)
    {
        var vehicle = string.IsNullOrWhiteSpace(run.PlateNumber) ? "a vehicle" : run.PlateNumber!;
        var title = $"Automation ran: {run.AutomationName}";
        var message = $"{CommandAnnouncementRules.Label(run.CommandType)} for {vehicle}.";
        foreach (var userId in await repository.GetUsersWithPermissionAsync(run.TenantId, Application.Common.GpsPermissions.CommandApprove, ct))
            await NotifyAsync(run.TenantId, userId, title, message, "gps.command.automation", run.VehicleId, ct);
    }

    // ── 4. Announcements ────────────────────────────────────────────────────

    public async Task<int> AnnounceChangesAsync(DateTime nowUtc, CancellationToken ct)
    {
        var cursorSeconds = await repository.GetCursorAsync(AnnounceCursor, ct);
        // Two minutes of overlap: a status written just before the cursor moved is still seen once;
        // the announced-status log stops it being told twice.
        var after = CursorEpoch.AddSeconds(cursorSeconds).AddMinutes(-2);
        var changed = await repository.GetChangedCommandsAsync(after, 200, ct);
        if (changed.Count == 0) return 0;

        var announced = 0;
        foreach (var command in changed)
        {
            await hub.Clients.Group(NotificationHub.TenantGroup(command.TenantId)).SendAsync("commandUpdated", new
            {
                id = command.Id,
                status = command.Status,
                commandType = command.CommandType,
                vehicleId = command.VehicleId
            }, ct);

            foreach (var notice in CommandAnnouncementRules.For(command))
            {
                if (!await repository.TryMarkAnnouncedAsync(command.TenantId, command.Id, command.Status, ct)) break;
                foreach (var userId in await RecipientsAsync(command, notice.Audience, ct))
                    await NotifyAsync(command.TenantId, userId, notice.Title, notice.Message, notice.TemplateKey, command.Id, ct);
                announced++;
            }
        }

        var newest = changed.Max(c => c.ChangedAtUtc);
        await repository.SetCursorAsync(AnnounceCursor, (long)(newest - CursorEpoch).TotalSeconds, ct);
        return announced;
    }

    private async Task<IReadOnlyList<int>> RecipientsAsync(ChangedCommandRow command, AnnouncementAudience audience, CancellationToken ct)
    {
        var requester = CommandAnnouncementRules.RequesterUserId(command.RequestedBy);
        switch (audience)
        {
            case AnnouncementAudience.Approvers:
                return (await repository.GetUsersWithPermissionAsync(command.TenantId, Application.Common.GpsPermissions.CommandApprove, ct))
                    .Where(id => id != requester).ToList();
            case AnnouncementAudience.Requester:
                return requester is int user ? [user] : [];
            case AnnouncementAudience.Driver:
                return command.VehicleId is int vehicleId
                       && await repository.GetCurrentDriverUserIdAsync(command.TenantId, vehicleId, ct) is int driver
                    ? [driver]
                    : [];
            default:
                return [];
        }
    }

    private async Task NotifyAsync(int tenantId, int userId, string title, string message, string templateKey, int? referenceId, CancellationToken ct)
    {
        foreach (var channel in new[] { NotificationChannels.InApp, NotificationChannels.Push })
        {
            await notifications.CreateAndDispatchAsync(new NotificationCreateOptions(
                userId, tenantId, title, message, NotificationType.EngineCommandSent, referenceId,
                Priority: templateKey == CommandAnnouncementRules.KeyApproval ? 3 : 2,
                Channel: channel,
                TemplateKey: templateKey,
                Module: CommandAnnouncementRules.Module), ct);
        }
    }

    private async Task<TimeZoneInfo> ZoneAsync(int tenantId, CancellationToken ct)
    {
        if (_zones.TryGetValue(tenantId, out var zone)) return zone;
        zone = TenantTimeZoneHelper.Resolve(await timeZones.GetTenantTimeZoneIdAsync(tenantId, ct), timeZones.DefaultTimeZoneId);
        _zones[tenantId] = zone;
        return zone;
    }
}
