namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;

/// <summary>
/// Storage of Command Center schedules and automations. Methods that take a tenant id read and
/// write that company's rows only. The worker methods are platform scope (one background pass over
/// every company); each row they return carries its own tenant id.
/// </summary>
public interface ICommandJobsRepository
{
    // ── Schedules (tenant scope) ────────────────────────────────────────────
    Task<IReadOnlyList<CommandScheduleDto>> ListSchedulesAsync(int tenantId, CancellationToken ct = default);
    Task<CommandScheduleDto?> GetScheduleAsync(int tenantId, int id, CancellationToken ct = default);
    Task<int> InsertScheduleAsync(int tenantId, CommandScheduleRecord record, DateTime? nextRunUtc, int? userId, CancellationToken ct = default);
    Task<bool> UpdateScheduleAsync(int tenantId, int id, CommandScheduleRecord record, DateTime? nextRunUtc, CancellationToken ct = default);
    Task<bool> SetScheduleEnabledAsync(int tenantId, int id, bool enabled, DateTime? nextRunUtc, CancellationToken ct = default);
    Task<bool> DeleteScheduleAsync(int tenantId, int id, CancellationToken ct = default);

    /// <summary>The devices of the list that belong to the company (and are not deleted).</summary>
    Task<IReadOnlyList<int>> FilterTenantDevicesAsync(int tenantId, IReadOnlyCollection<int> deviceIds, CancellationToken ct = default);
    Task<bool> BranchBelongsToTenantAsync(int tenantId, int branchId, CancellationToken ct = default);
    Task<bool> GeofenceBelongsToTenantAsync(int tenantId, int geofenceId, CancellationToken ct = default);

    /// <summary>The company's active trackers a schedule targets.</summary>
    Task<IReadOnlyList<int>> ResolveScheduleDevicesAsync(
        int tenantId, ScheduleTarget target, IReadOnlyCollection<int> deviceIds, int? branchId, CancellationToken ct = default);

    // ── Automations (tenant scope) ──────────────────────────────────────────
    Task<IReadOnlyList<CommandAutomationDto>> ListAutomationsAsync(int tenantId, CancellationToken ct = default);
    Task<CommandAutomationDto?> GetAutomationAsync(int tenantId, int id, CancellationToken ct = default);
    Task<int> InsertAutomationAsync(int tenantId, CommandAutomationRecord record, int? userId, CancellationToken ct = default);
    Task<bool> UpdateAutomationAsync(int tenantId, int id, CommandAutomationRecord record, CancellationToken ct = default);
    Task<bool> SetAutomationEnabledAsync(int tenantId, int id, bool enabled, CancellationToken ct = default);
    Task<bool> DeleteAutomationAsync(int tenantId, int id, CancellationToken ct = default);
    Task<IReadOnlyList<CommandAutomationRunDto>> ListAutomationRunsAsync(int tenantId, int automationId, int take, CancellationToken ct = default);

    // ── Worker (platform scope) ─────────────────────────────────────────────

    /// <summary>Schedules whose next run is due, oldest first.</summary>
    Task<IReadOnlyList<DueScheduleRow>> GetDueSchedulesAsync(DateTime nowUtc, int take, CancellationToken ct = default);

    /// <summary>
    /// Takes a due schedule for this worker: moves its next run on only if nobody else has.
    /// False means another API node already took it.
    /// </summary>
    Task<bool> ClaimScheduleRunAsync(int tenantId, int id, DateTime expectedNextRunUtc, DateTime? newNextRunUtc, DateTime nowUtc, CancellationToken ct = default);

    Task RecordScheduleResultAsync(int tenantId, int id, Guid batchId, string result, CancellationToken ct = default);

    Task<long> GetCursorAsync(string name, CancellationToken ct = default);
    Task SetCursorAsync(string name, long value, CancellationToken ct = default);

    /// <summary>GPS alerts stored after the given id, with the company and tracker of each vehicle.</summary>
    Task<IReadOnlyList<NewAlertRow>> GetAlertsAfterAsync(long afterId, int take, CancellationToken ct = default);

    Task<IReadOnlyList<ActiveAutomationRow>> GetActiveAutomationsAsync(AutomationTrigger trigger, CancellationToken ct = default);

    /// <summary>Rentals of one company that are out past their end by the grace hours and not paid in full.</summary>
    Task<IReadOnlyList<OverdueRentalRow>> GetOverdueRentalsAsync(int tenantId, int graceHours, DateTime nowUtc, int? branchId, CancellationToken ct = default);

    /// <summary>Adds planned runs; a run already planned for the same trigger is left alone. Returns how many were new.</summary>
    Task<int> PlanRunsAsync(IReadOnlyList<PlannedAutomationRun> runs, CancellationToken ct = default);

    /// <summary>Takes due runs for this worker (marks them running) so no other node sends them.</summary>
    Task<IReadOnlyList<DueAutomationRunRow>> ClaimDueRunsAsync(DateTime nowUtc, int take, CancellationToken ct = default);

    Task CompleteRunAsync(int tenantId, long runId, AutomationRunStatus status, int? commandId, string? message, CancellationToken ct = default);

    /// <summary>True when the tracker has sent nothing since the given time.</summary>
    Task<bool> IsDeviceSilentSinceAsync(int tenantId, int gpsDeviceId, DateTime sinceUtc, CancellationToken ct = default);

    /// <summary>Commands whose status changed after the given time (oldest first).</summary>
    Task<IReadOnlyList<ChangedCommandRow>> GetChangedCommandsAsync(DateTime afterUtc, int take, CancellationToken ct = default);

    /// <summary>Records that one status of one command was announced; false when it already was.</summary>
    Task<bool> TryMarkAnnouncedAsync(int tenantId, int commandId, string status, CancellationToken ct = default);

    /// <summary>Active users of the company who hold the permission.</summary>
    Task<IReadOnlyList<int>> GetUsersWithPermissionAsync(int tenantId, string permission, CancellationToken ct = default);

    /// <summary>The user account of the vehicle's current driver, if the driver has one.</summary>
    Task<int?> GetCurrentDriverUserIdAsync(int tenantId, int vehicleId, CancellationToken ct = default);
}
