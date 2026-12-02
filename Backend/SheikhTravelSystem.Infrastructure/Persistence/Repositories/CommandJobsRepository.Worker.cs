using Dapper;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// The background worker's reads and writes. Statements marked "Platform scope" make one pass over
/// every company; every row they return carries its own TenantId, and every write back to a row
/// filters on that TenantId again.
/// </summary>
public sealed partial class CommandJobsRepository
{
    public async Task<IReadOnlyList<DueScheduleRow>> GetDueSchedulesAsync(DateTime nowUtc, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: due schedules of every company.
        var rows = await connection.QueryAsync<DueScheduleData>(new CommandDefinition("""
            SELECT TOP (@Take) Id, TenantId, Name, CommandType, Attributes, Target, DeviceIds, BranchId, Recurrence,
                   OnceAtLocal, TimeOfDay, DaysOfWeek, TimeZoneId, NextRunUtc
            FROM GpsCommandSchedules
            WHERE IsEnabled = 1 AND IsDeleted = 0 AND NextRunUtc IS NOT NULL AND NextRunUtc <= @Now
            ORDER BY NextRunUtc
            """, new { Now = nowUtc, Take = take }, cancellationToken: ct));
        return rows.Select(r => new DueScheduleRow(
            r.Id, r.TenantId, r.Name, r.CommandType, r.Attributes,
            Enum.TryParse<ScheduleTarget>(r.Target, out var t) ? t : ScheduleTarget.Devices,
            r.DeviceIds, r.BranchId,
            Enum.TryParse<ScheduleRecurrence>(r.Recurrence, out var rec) ? rec : ScheduleRecurrence.Daily,
            r.OnceAtLocal, r.TimeOfDay is { } time ? TimeOnly.FromTimeSpan(time) : null, r.DaysOfWeek,
            r.TimeZoneId, DateTime.SpecifyKind(r.NextRunUtc, DateTimeKind.Utc))).ToList();
    }

    public async Task<bool> ClaimScheduleRunAsync(
        int tenantId, int id, DateTime expectedNextRunUtc, DateTime? newNextRunUtc, DateTime nowUtc, CancellationToken ct = default)
    {
        using var connection = Open();
        // Compare-and-set on NextRunUtc: of two API nodes, exactly one moves it on and runs the schedule.
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandSchedules
            SET NextRunUtc = @NewNext, LastRunUtc = @Now,
                IsEnabled = CASE WHEN @NewNext IS NULL THEN 0 ELSE IsEnabled END,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND IsEnabled = 1 AND NextRunUtc = @Expected;
            """, Parameters(("Id", id), ("TenantId", tenantId), ("Expected", expectedNextRunUtc), ("NewNext", newNextRunUtc), ("Now", nowUtc)),
            cancellationToken: ct)) == 1;
    }

    public async Task RecordScheduleResultAsync(int tenantId, int id, Guid batchId, string result, CancellationToken ct = default)
    {
        using var connection = Open();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandSchedules SET LastBatchId = @BatchId, LastResult = @Result, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new { Id = id, TenantId = tenantId, BatchId = batchId, Result = Cut(result, 200) }, cancellationToken: ct));
    }

    public async Task<long> GetCursorAsync(string name, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: worker bookkeeping, no company data.
        return await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT Value FROM GpsCommandJobCursors WHERE Name = @Name", new { Name = name }, cancellationToken: ct)) ?? 0;
    }

    public async Task SetCursorAsync(string name, long value, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: worker bookkeeping. Never moves backwards (two nodes may both advance it).
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandJobCursors SET Value = @Value, UpdatedAt = SYSUTCDATETIME()
            WHERE Name = @Name AND Value < @Value;
            IF @@ROWCOUNT = 0 AND NOT EXISTS (SELECT 1 FROM GpsCommandJobCursors WHERE Name = @Name)
                INSERT INTO GpsCommandJobCursors (Name, Value) VALUES (@Name, @Value);
            """, new { Name = name, Value = value }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<NewAlertRow>> GetAlertsAfterAsync(long afterId, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: new alerts of every company; the company is the vehicle's.
        var rows = await connection.QueryAsync<AlertData>(new CommandDefinition("""
            SELECT TOP (@Take) a.Id, v.TenantId, a.VehicleId, dev.Id AS GpsDeviceId, v.BranchId,
                   a.EventType, a.GeofenceId, a.Timestamp
            FROM GpsAlertEvents a
            INNER JOIN Vehicles v ON v.Id = a.VehicleId AND v.IsDeleted = 0
            OUTER APPLY (
                SELECT TOP 1 d.Id FROM GpsDevices d
                WHERE d.VehicleId = a.VehicleId AND d.TenantId = v.TenantId AND d.IsDeleted = 0
                ORDER BY d.IsActive DESC, d.Id DESC
            ) dev
            WHERE a.Id > @After AND a.IsDeleted = 0
            ORDER BY a.Id
            """, new { After = afterId, Take = take }, cancellationToken: ct));
        return rows.Select(r => new NewAlertRow(
            r.Id, r.TenantId, r.VehicleId, r.GpsDeviceId, r.BranchId, r.EventType ?? "", r.GeofenceId,
            DateTime.SpecifyKind(r.Timestamp, DateTimeKind.Utc))).ToList();
    }

    public async Task<IReadOnlyList<ActiveAutomationRow>> GetActiveAutomationsAsync(AutomationTrigger trigger, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: switched-on automations of every company, each with its TenantId.
        var rows = await connection.QueryAsync<ActiveData>(new CommandDefinition("""
            SELECT Id, TenantId, Name, TriggerType, AlertTypes, GeofenceId, WindowStart, WindowEnd, OfflineHours,
                   RentalGraceHours, BranchId, CommandType, RepeatEveryMinutes, RepeatForMinutes, NotifySupervisors
            FROM GpsCommandAutomations
            WHERE IsEnabled = 1 AND IsDeleted = 0 AND TriggerType = @Trigger
            """, new { Trigger = trigger.ToString() }, cancellationToken: ct));
        return rows.Select(r => new ActiveAutomationRow(
            r.Id, r.TenantId, r.Name, trigger, r.AlertTypes, r.GeofenceId,
            r.WindowStart is { } ws ? TimeOnly.FromTimeSpan(ws) : null,
            r.WindowEnd is { } we ? TimeOnly.FromTimeSpan(we) : null,
            r.OfflineHours, r.RentalGraceHours, r.BranchId, r.CommandType,
            r.RepeatEveryMinutes, r.RepeatForMinutes, r.NotifySupervisors)).ToList();
    }

    public async Task<IReadOnlyList<OverdueRentalRow>> GetOverdueRentalsAsync(
        int tenantId, int graceHours, DateTime nowUtc, int? branchId, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<RentalData>(new CommandDefinition("""
            SELECT b.Id AS RentalId, b.TenantId, b.RentalNumber, b.VehicleId, dev.Id AS GpsDeviceId, v.BranchId, b.EndAt
            FROM RentalBookings b
            INNER JOIN Vehicles v ON v.Id = b.VehicleId AND v.TenantId = b.TenantId AND v.IsDeleted = 0
            OUTER APPLY (
                SELECT TOP 1 d.Id FROM GpsDevices d
                WHERE d.VehicleId = b.VehicleId AND d.TenantId = b.TenantId AND d.IsDeleted = 0
                ORDER BY d.IsActive DESC, d.Id DESC
            ) dev
            WHERE b.TenantId = @TenantId AND b.IsDeleted = 0
              AND b.Status = N'PickedUp' AND b.ReturnedAt IS NULL AND b.PaymentStatus <> N'Paid'
              AND b.EndAt <= DATEADD(HOUR, -@Grace, @Now)
              AND (@BranchId IS NULL OR v.BranchId = @BranchId)
            """, new { TenantId = tenantId, Grace = Math.Max(0, graceHours), Now = nowUtc, BranchId = branchId }, cancellationToken: ct));
        return rows.Select(r => new OverdueRentalRow(
            r.RentalId, r.TenantId, r.RentalNumber, r.VehicleId, r.GpsDeviceId, r.BranchId,
            DateTime.SpecifyKind(r.EndAt, DateTimeKind.Utc))).ToList();
    }

    public async Task<int> PlanRunsAsync(IReadOnlyList<PlannedAutomationRun> runs, CancellationToken ct = default)
    {
        if (runs.Count == 0) return 0;
        using var connection = Open();
        var added = 0;
        foreach (var run in runs)
        {
            // The unique key (automation, trigger, sequence) makes a second node's insert a no-op.
            added += await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO GpsCommandAutomationRuns
                    (TenantId, AutomationId, TriggerKey, Sequence, VehicleId, GpsDeviceId, TriggerAtUtc, DueAtUtc, Status)
                SELECT @TenantId, @AutomationId, @TriggerKey, @Sequence, @VehicleId, @GpsDeviceId, @TriggerAtUtc, @DueAtUtc, N'Due'
                WHERE EXISTS (SELECT 1 FROM GpsCommandAutomations a
                              WHERE a.Id = @AutomationId AND a.TenantId = @TenantId AND a.IsDeleted = 0)
                  AND NOT EXISTS (SELECT 1 FROM GpsCommandAutomationRuns r WITH (UPDLOCK, HOLDLOCK)
                                  WHERE r.AutomationId = @AutomationId AND r.TriggerKey = @TriggerKey AND r.Sequence = @Sequence);
                """, run, cancellationToken: ct));
        }
        return added;
    }

    public async Task<IReadOnlyList<DueAutomationRunRow>> ClaimDueRunsAsync(DateTime nowUtc, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: claims due runs of every company in one statement (READPAST: two nodes
        // take different rows), then reads what each run needs.
        var ids = (await connection.QueryAsync<long>(new CommandDefinition("""
            UPDATE r SET Status = N'Running'
            OUTPUT inserted.Id
            FROM GpsCommandAutomationRuns r
            WHERE r.Id IN (
                SELECT TOP (@Take) x.Id FROM GpsCommandAutomationRuns x WITH (UPDLOCK, READPAST)
                WHERE x.Status = N'Due' AND x.DueAtUtc <= @Now
                ORDER BY x.DueAtUtc)
            """, new { Now = nowUtc, Take = take }, cancellationToken: ct))).ToList();
        if (ids.Count == 0) return [];

        var rows = await connection.QueryAsync<DueRunData>(new CommandDefinition("""
            SELECT r.Id, r.TenantId, r.AutomationId, a.Name AS AutomationName, r.TriggerKey, r.Sequence, r.VehicleId,
                   v.RegistrationNumber AS PlateNumber, r.GpsDeviceId, r.TriggerAtUtc, a.CommandType, a.OfflineHours,
                   a.NotifySupervisors,
                   CAST(CASE WHEN a.IsEnabled = 1 AND a.IsDeleted = 0 THEN 1 ELSE 0 END AS BIT) AS AutomationEnabled
            FROM GpsCommandAutomationRuns r
            INNER JOIN GpsCommandAutomations a ON a.Id = r.AutomationId AND a.TenantId = r.TenantId
            LEFT JOIN Vehicles v ON v.Id = r.VehicleId AND v.TenantId = r.TenantId
            WHERE r.Id IN @Ids
            ORDER BY r.DueAtUtc
            """, new { Ids = ids }, cancellationToken: ct));
        return rows.Select(r => new DueAutomationRunRow(
            r.Id, r.TenantId, r.AutomationId, r.AutomationName, r.TriggerKey, r.Sequence, r.VehicleId, r.PlateNumber, r.GpsDeviceId,
            r.TriggerAtUtc is { } t ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : null,
            r.CommandType, r.OfflineHours, r.NotifySupervisors, r.AutomationEnabled)).ToList();
    }

    public async Task CompleteRunAsync(
        int tenantId, long runId, AutomationRunStatus status, int? commandId, string? message, CancellationToken ct = default)
    {
        using var connection = Open();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandAutomationRuns
            SET Status = @Status, CommandId = @CommandId, Message = @Message, ProcessedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new { Id = runId, TenantId = tenantId, Status = status.ToString(), CommandId = commandId, Message = Cut(message, 300) },
            cancellationToken: ct));
    }

    public async Task<bool> IsDeviceSilentSinceAsync(int tenantId, int gpsDeviceId, DateTime sinceUtc, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM GpsDevices
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                  AND (LastSeenAt IS NULL OR LastSeenAt <= @Since)
            ) THEN 1 ELSE 0 END
            """, new { Id = gpsDeviceId, TenantId = tenantId, Since = sinceUtc }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ChangedCommandRow>> GetChangedCommandsAsync(DateTime afterUtc, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: commands of every company whose status changed; each row carries its TenantId.
        var rows = await connection.QueryAsync<ChangedData>(new CommandDefinition("""
            SELECT TOP (@Take) c.Id, COALESCE(c.TenantId, d.TenantId) AS TenantId, c.CommandType, c.Status, c.RequestedBy,
                   c.Reason, c.ErrorMessage, d.VehicleId, v.RegistrationNumber AS PlateNumber, c.Source,
                   COALESCE(c.UpdatedAt, c.CreatedAt) AS ChangedAt
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.TenantId = d.TenantId
            WHERE c.IsDeleted = 0 AND COALESCE(c.UpdatedAt, c.CreatedAt) > @After
              AND COALESCE(c.TenantId, d.TenantId) IS NOT NULL
            ORDER BY COALESCE(c.UpdatedAt, c.CreatedAt), c.Id
            """, new { After = afterUtc, Take = take }, cancellationToken: ct));
        return rows.Select(r => new ChangedCommandRow(
            r.Id, r.TenantId, r.CommandType, r.Status, r.RequestedBy, r.Reason, r.ErrorMessage, r.VehicleId,
            r.PlateNumber, r.Source, DateTime.SpecifyKind(r.ChangedAt, DateTimeKind.Utc))).ToList();
    }

    public async Task<bool> TryMarkAnnouncedAsync(int tenantId, int commandId, string status, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO GpsCommandAnnouncements (CommandId, Status, TenantId)
            SELECT @CommandId, @Status, @TenantId
            WHERE NOT EXISTS (SELECT 1 FROM GpsCommandAnnouncements WITH (UPDLOCK, HOLDLOCK)
                              WHERE CommandId = @CommandId AND Status = @Status);
            """, new { CommandId = commandId, Status = Cut(status, 30), TenantId = tenantId }, cancellationToken: ct)) == 1;
    }

    public async Task<IReadOnlyList<int>> GetUsersWithPermissionAsync(int tenantId, string permission, CancellationToken ct = default)
    {
        using var connection = Open();
        return (await connection.QueryAsync<int>(new CommandDefinition("""
            SELECT DISTINCT u.Id
            FROM Users u
            INNER JOIN UserRoles ur ON ur.UserId = u.Id
            INNER JOIN Roles r ON r.Id = ur.RoleId AND r.TenantId = u.TenantId AND r.IsActive = 1
            INNER JOIN RolePermissions rp ON rp.RoleId = r.Id
            INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE u.TenantId = @TenantId AND u.IsDeleted = 0 AND u.IsActive = 1
              AND p.PermissionCode = @Permission
            """, new { TenantId = tenantId, Permission = permission }, cancellationToken: ct))).ToList();
    }

    public async Task<int?> GetCurrentDriverUserIdAsync(int tenantId, int vehicleId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT TOP 1 dr.UserId
            FROM Drivers dr
            WHERE dr.TenantId = @TenantId AND dr.IsDeleted = 0 AND dr.UserId IS NOT NULL
              AND dr.Id = COALESCE(
                  (SELECT DriverId FROM VehicleCurrentLocation WHERE VehicleId = @VehicleId),
                  (SELECT TOP 1 a.DriverId FROM AssignmentHistory a
                   WHERE a.VehicleId = @VehicleId AND a.IsDeleted = 0 AND a.Status = N'Active' AND a.DriverId IS NOT NULL
                   ORDER BY a.StartAt DESC))
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));
    }

    private static string? Cut(string? value, int max)
        => string.IsNullOrEmpty(value) ? value : value.Length <= max ? value : value[..max];

    private sealed class DueScheduleData
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string Name { get; set; } = "";
        public string CommandType { get; set; } = "";
        public string? Attributes { get; set; }
        public string Target { get; set; } = "";
        public string? DeviceIds { get; set; }
        public int? BranchId { get; set; }
        public string Recurrence { get; set; } = "";
        public DateTime? OnceAtLocal { get; set; }
        public TimeSpan? TimeOfDay { get; set; }
        public string? DaysOfWeek { get; set; }
        public string TimeZoneId { get; set; } = "";
        public DateTime NextRunUtc { get; set; }
    }

    private sealed class AlertData
    {
        public long Id { get; set; }
        public int TenantId { get; set; }
        public int VehicleId { get; set; }
        public int? GpsDeviceId { get; set; }
        public int? BranchId { get; set; }
        public string? EventType { get; set; }
        public int? GeofenceId { get; set; }
        public DateTime Timestamp { get; set; }
    }

    private sealed class ActiveData
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string Name { get; set; } = "";
        public string? AlertTypes { get; set; }
        public int? GeofenceId { get; set; }
        public TimeSpan? WindowStart { get; set; }
        public TimeSpan? WindowEnd { get; set; }
        public int? OfflineHours { get; set; }
        public int RentalGraceHours { get; set; }
        public int? BranchId { get; set; }
        public string CommandType { get; set; } = "";
        public int? RepeatEveryMinutes { get; set; }
        public int? RepeatForMinutes { get; set; }
        public bool NotifySupervisors { get; set; }
    }

    private sealed class RentalData
    {
        public int RentalId { get; set; }
        public int TenantId { get; set; }
        public string RentalNumber { get; set; } = "";
        public int VehicleId { get; set; }
        public int? GpsDeviceId { get; set; }
        public int? BranchId { get; set; }
        public DateTime EndAt { get; set; }
    }

    private sealed class DueRunData
    {
        public long Id { get; set; }
        public int TenantId { get; set; }
        public int AutomationId { get; set; }
        public string AutomationName { get; set; } = "";
        public string TriggerKey { get; set; } = "";
        public int Sequence { get; set; }
        public int VehicleId { get; set; }
        public string? PlateNumber { get; set; }
        public int? GpsDeviceId { get; set; }
        public DateTime? TriggerAtUtc { get; set; }
        public string CommandType { get; set; } = "";
        public int? OfflineHours { get; set; }
        public bool NotifySupervisors { get; set; }
        public bool AutomationEnabled { get; set; }
    }

    private sealed class ChangedData
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string CommandType { get; set; } = "";
        public string Status { get; set; } = "";
        public string? RequestedBy { get; set; }
        public string? Reason { get; set; }
        public string? ErrorMessage { get; set; }
        public int? VehicleId { get; set; }
        public string? PlateNumber { get; set; }
        public string? Source { get; set; }
        public DateTime ChangedAt { get; set; }
    }
}
