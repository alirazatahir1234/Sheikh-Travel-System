using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Command Center schedules and automations. Every tenant method filters on TenantId; the worker
/// methods (in the .Worker partial) are platform scope and say so on each statement.
/// Dapper 2.0 cannot map DateOnly/TimeOnly, so times travel as TimeSpan and are converted here.
/// </summary>
public sealed partial class CommandJobsRepository(IDbConnectionFactory dbFactory) : ICommandJobsRepository
{
    private System.Data.IDbConnection Open()
    {
        var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        return connection;
    }

    // ── Schedules ───────────────────────────────────────────────────────────

    private const string ScheduleSelect = """
        SELECT s.Id, s.Name, s.CommandType, s.Attributes, s.Target, s.DeviceIds, s.BranchId, b.Name AS BranchName,
               s.Recurrence, s.OnceAtLocal, s.TimeOfDay, s.DaysOfWeek, s.TimeZoneId, s.NextRunUtc, s.LastRunUtc,
               s.LastResult, s.LastBatchId, s.IsEnabled, u.FullName AS CreatedByName, s.CreatedAt,
               CASE s.Target
                   WHEN N'All' THEN (SELECT COUNT(*) FROM GpsDevices d
                                     WHERE d.TenantId = s.TenantId AND d.IsDeleted = 0 AND d.IsActive = 1)
                   WHEN N'Branch' THEN (SELECT COUNT(*) FROM GpsDevices d
                                        INNER JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                                        WHERE d.TenantId = s.TenantId AND d.IsDeleted = 0 AND d.IsActive = 1
                                          AND v.BranchId = s.BranchId)
                   ELSE NULL END AS GroupCount
        FROM GpsCommandSchedules s
        LEFT JOIN Branches b ON b.Id = s.BranchId AND b.TenantId = s.TenantId
        LEFT JOIN Users u ON u.Id = s.CreatedBy AND u.TenantId = s.TenantId
        """;

    public async Task<IReadOnlyList<CommandScheduleDto>> ListSchedulesAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<ScheduleRow>(new CommandDefinition(
            ScheduleSelect + " WHERE s.TenantId = @TenantId AND s.IsDeleted = 0 ORDER BY s.IsEnabled DESC, s.NextRunUtc, s.Name",
            new { TenantId = tenantId }, cancellationToken: ct));
        return rows.Select(ToDto).ToList();
    }

    public async Task<CommandScheduleDto?> GetScheduleAsync(int tenantId, int id, CancellationToken ct = default)
    {
        using var connection = Open();
        var row = await connection.QueryFirstOrDefaultAsync<ScheduleRow>(new CommandDefinition(
            ScheduleSelect + " WHERE s.TenantId = @TenantId AND s.Id = @Id AND s.IsDeleted = 0",
            new { TenantId = tenantId, Id = id }, cancellationToken: ct));
        return row is null ? null : ToDto(row);
    }

    public async Task<int> InsertScheduleAsync(
        int tenantId, CommandScheduleRecord record, DateTime? nextRunUtc, int? userId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO GpsCommandSchedules
                (TenantId, Name, CommandType, Attributes, Target, DeviceIds, BranchId, Recurrence,
                 OnceAtLocal, TimeOfDay, DaysOfWeek, TimeZoneId, NextRunUtc, IsEnabled, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @Name, @CommandType, @Attributes, @Target, @DeviceIds, @BranchId, @Recurrence,
                 @OnceAtLocal, @TimeOfDay, @Days, @TimeZoneId, @NextRunUtc, 1, @UserId);
            """, ScheduleParameters(tenantId, record, nextRunUtc, userId), cancellationToken: ct));
    }

    public async Task<bool> UpdateScheduleAsync(
        int tenantId, int id, CommandScheduleRecord record, DateTime? nextRunUtc, CancellationToken ct = default)
    {
        using var connection = Open();
        var parameters = ScheduleParameters(tenantId, record, nextRunUtc, null);
        parameters.Add("Id", id);
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandSchedules
            SET Name = @Name, CommandType = @CommandType, Attributes = @Attributes, Target = @Target,
                DeviceIds = @DeviceIds, BranchId = @BranchId, Recurrence = @Recurrence, OnceAtLocal = @OnceAtLocal,
                TimeOfDay = @TimeOfDay, DaysOfWeek = @Days, TimeZoneId = @TimeZoneId,
                NextRunUtc = CASE WHEN IsEnabled = 1 THEN @NextRunUtc ELSE NULL END,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0;
            """, parameters, cancellationToken: ct)) > 0;
    }

    public async Task<bool> SetScheduleEnabledAsync(int tenantId, int id, bool enabled, DateTime? nextRunUtc, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandSchedules
            SET IsEnabled = @Enabled, NextRunUtc = @NextRunUtc, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0;
            """, Parameters(("Id", id), ("TenantId", tenantId), ("Enabled", enabled), ("NextRunUtc", enabled ? nextRunUtc : null)),
            cancellationToken: ct)) > 0;
    }

    public async Task<bool> DeleteScheduleAsync(int tenantId, int id, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandSchedules
            SET IsDeleted = 1, IsEnabled = 0, NextRunUtc = NULL, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0;
            """, new { Id = id, TenantId = tenantId }, cancellationToken: ct)) > 0;
    }

    public async Task<IReadOnlyList<int>> FilterTenantDevicesAsync(int tenantId, IReadOnlyCollection<int> deviceIds, CancellationToken ct = default)
    {
        if (deviceIds.Count == 0) return [];
        using var connection = Open();
        return (await connection.QueryAsync<int>(new CommandDefinition(
            "SELECT Id FROM GpsDevices WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN @Ids",
            new { TenantId = tenantId, Ids = deviceIds.ToArray() }, cancellationToken: ct))).ToList();
    }

    public async Task<bool> BranchBelongsToTenantAsync(int tenantId, int branchId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM Branches WHERE Id = @Id AND TenantId = @TenantId) THEN 1 ELSE 0 END",
            new { Id = branchId, TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<bool> GeofenceBelongsToTenantAsync(int tenantId, int geofenceId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM Geofences WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
            new { Id = geofenceId, TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<int>> ResolveScheduleDevicesAsync(
        int tenantId, ScheduleTarget target, IReadOnlyCollection<int> deviceIds, int? branchId, CancellationToken ct = default)
    {
        using var connection = Open();
        var sql = target switch
        {
            ScheduleTarget.Devices => """
                SELECT d.Id FROM GpsDevices d
                WHERE d.TenantId = @TenantId AND d.IsDeleted = 0 AND d.IsActive = 1 AND d.Id IN @Ids
                ORDER BY d.Id
                """,
            ScheduleTarget.Branch => """
                SELECT d.Id FROM GpsDevices d
                INNER JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0 AND v.TenantId = d.TenantId
                WHERE d.TenantId = @TenantId AND d.IsDeleted = 0 AND d.IsActive = 1 AND v.BranchId = @BranchId
                ORDER BY d.Id
                """,
            _ => """
                SELECT d.Id FROM GpsDevices d
                WHERE d.TenantId = @TenantId AND d.IsDeleted = 0 AND d.IsActive = 1
                ORDER BY d.Id
                """
        };
        if (target == ScheduleTarget.Devices && deviceIds.Count == 0) return [];
        return (await connection.QueryAsync<int>(new CommandDefinition(
            sql, new { TenantId = tenantId, Ids = deviceIds.DefaultIfEmpty(0).ToArray(), BranchId = branchId ?? 0 },
            cancellationToken: ct))).ToList();
    }

    private static DynamicParameters ScheduleParameters(int tenantId, CommandScheduleRecord record, DateTime? nextRunUtc, int? userId)
    {
        var p = new DynamicParameters();
        p.Add("TenantId", tenantId);
        p.Add("Name", record.Name);
        p.Add("CommandType", record.CommandType);
        p.Add("Attributes", record.AttributesJson);
        p.Add("Target", record.Target.ToString());
        p.Add("DeviceIds", record.DeviceIdsJson);
        p.Add("BranchId", record.BranchId);
        p.Add("Recurrence", record.Recurrence.ToString());
        p.Add("OnceAtLocal", record.OnceAtLocal, System.Data.DbType.DateTime2);
        p.Add("TimeOfDay", record.TimeOfDay?.ToTimeSpan());
        p.Add("Days", record.Days);
        p.Add("TimeZoneId", record.TimeZoneId);
        p.Add("NextRunUtc", nextRunUtc, System.Data.DbType.DateTime2);
        p.Add("UserId", userId);
        return p;
    }

    private static CommandScheduleDto ToDto(ScheduleRow r)
    {
        var target = Enum.TryParse<ScheduleTarget>(r.Target, out var t) ? t : ScheduleTarget.Devices;
        var deviceIds = ParseIds(r.DeviceIds);
        return new CommandScheduleDto(
            r.Id, r.Name, r.CommandType, GpsCommandCatalog.Find(r.CommandType)?.Label ?? r.CommandType,
            ParseAttributes(r.Attributes), target, deviceIds, r.BranchId, r.BranchName,
            target == ScheduleTarget.Devices ? deviceIds.Count : r.GroupCount ?? 0,
            Enum.TryParse<ScheduleRecurrence>(r.Recurrence, out var rec) ? rec : ScheduleRecurrence.Daily,
            CommandScheduleRules.FormatLocalDateTime(r.OnceAtLocal),
            CommandScheduleRules.FormatTime(r.TimeOfDay is { } time ? TimeOnly.FromTimeSpan(time) : null),
            CommandScheduleRules.ParseDays(r.DaysOfWeek).Select(d => (int)d).ToList(),
            r.TimeZoneId, Utc(r.NextRunUtc), Utc(r.LastRunUtc), r.LastResult, r.LastBatchId, r.IsEnabled,
            r.CreatedByName, Utc(r.CreatedAt) ?? DateTime.UtcNow);
    }

    // ── Automations ─────────────────────────────────────────────────────────

    private const string AutomationSelect = """
        SELECT a.Id, a.Name, a.TriggerType, a.AlertTypes, a.GeofenceId, g.Name AS GeofenceName,
               a.WindowStart, a.WindowEnd, a.OfflineHours, a.RentalGraceHours, a.BranchId, b.Name AS BranchName,
               a.CommandType, a.RepeatEveryMinutes, a.RepeatForMinutes, a.NotifySupervisors, a.IsEnabled,
               u.FullName AS CreatedByName, a.CreatedAt,
               (SELECT COUNT(*) FROM GpsCommandAutomationRuns r
                WHERE r.AutomationId = a.Id AND r.TenantId = a.TenantId
                  AND r.CreatedAt > DATEADD(HOUR, -24, SYSUTCDATETIME())) AS RunsLast24h,
               (SELECT MAX(r.ProcessedAt) FROM GpsCommandAutomationRuns r
                WHERE r.AutomationId = a.Id AND r.TenantId = a.TenantId) AS LastRunUtc
        FROM GpsCommandAutomations a
        LEFT JOIN Geofences g ON g.Id = a.GeofenceId AND g.TenantId = a.TenantId
        LEFT JOIN Branches b ON b.Id = a.BranchId AND b.TenantId = a.TenantId
        LEFT JOIN Users u ON u.Id = a.CreatedBy AND u.TenantId = a.TenantId
        """;

    public async Task<IReadOnlyList<CommandAutomationDto>> ListAutomationsAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<AutomationRow>(new CommandDefinition(
            AutomationSelect + " WHERE a.TenantId = @TenantId AND a.IsDeleted = 0 ORDER BY a.IsEnabled DESC, a.Name",
            new { TenantId = tenantId }, cancellationToken: ct));
        return rows.Select(ToDto).ToList();
    }

    public async Task<CommandAutomationDto?> GetAutomationAsync(int tenantId, int id, CancellationToken ct = default)
    {
        using var connection = Open();
        var row = await connection.QueryFirstOrDefaultAsync<AutomationRow>(new CommandDefinition(
            AutomationSelect + " WHERE a.TenantId = @TenantId AND a.Id = @Id AND a.IsDeleted = 0",
            new { TenantId = tenantId, Id = id }, cancellationToken: ct));
        return row is null ? null : ToDto(row);
    }

    public async Task<int> InsertAutomationAsync(int tenantId, CommandAutomationRecord record, int? userId, CancellationToken ct = default)
    {
        using var connection = Open();
        var p = AutomationParameters(tenantId, record);
        p.Add("UserId", userId);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO GpsCommandAutomations
                (TenantId, Name, TriggerType, AlertTypes, GeofenceId, WindowStart, WindowEnd, OfflineHours,
                 RentalGraceHours, BranchId, CommandType, RepeatEveryMinutes, RepeatForMinutes, NotifySupervisors,
                 IsEnabled, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @Name, @TriggerType, @AlertTypes, @GeofenceId, @WindowStart, @WindowEnd, @OfflineHours,
                 @RentalGraceHours, @BranchId, @CommandType, @RepeatEveryMinutes, @RepeatForMinutes, @NotifySupervisors,
                 1, @UserId);
            """, p, cancellationToken: ct));
    }

    public async Task<bool> UpdateAutomationAsync(int tenantId, int id, CommandAutomationRecord record, CancellationToken ct = default)
    {
        using var connection = Open();
        var p = AutomationParameters(tenantId, record);
        p.Add("Id", id);
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandAutomations
            SET Name = @Name, TriggerType = @TriggerType, AlertTypes = @AlertTypes, GeofenceId = @GeofenceId,
                WindowStart = @WindowStart, WindowEnd = @WindowEnd, OfflineHours = @OfflineHours,
                RentalGraceHours = @RentalGraceHours, BranchId = @BranchId, CommandType = @CommandType,
                RepeatEveryMinutes = @RepeatEveryMinutes, RepeatForMinutes = @RepeatForMinutes,
                NotifySupervisors = @NotifySupervisors, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0;
            """, p, cancellationToken: ct)) > 0;
    }

    public async Task<bool> SetAutomationEnabledAsync(int tenantId, int id, bool enabled, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandAutomations SET IsEnabled = @Enabled, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0;
            """, new { Id = id, TenantId = tenantId, Enabled = enabled }, cancellationToken: ct)) > 0;
    }

    public async Task<bool> DeleteAutomationAsync(int tenantId, int id, CancellationToken ct = default)
    {
        using var connection = Open();
        var deleted = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandAutomations SET IsDeleted = 1, IsEnabled = 0, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0;
            """, new { Id = id, TenantId = tenantId }, cancellationToken: ct));
        if (deleted == 0) return false;
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandAutomationRuns SET Status = N'Skipped', Message = N'Automation deleted', ProcessedAt = SYSUTCDATETIME()
            WHERE AutomationId = @Id AND TenantId = @TenantId AND Status = N'Due';
            """, new { Id = id, TenantId = tenantId }, cancellationToken: ct));
        return true;
    }

    public async Task<IReadOnlyList<CommandAutomationRunDto>> ListAutomationRunsAsync(int tenantId, int automationId, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<RunRow>(new CommandDefinition("""
            SELECT TOP (@Take) r.Id, r.TriggerKey, r.Sequence, r.VehicleId, v.RegistrationNumber AS PlateNumber,
                   r.DueAtUtc, r.Status, r.CommandId, r.Message, r.ProcessedAt
            FROM GpsCommandAutomationRuns r
            LEFT JOIN Vehicles v ON v.Id = r.VehicleId AND v.TenantId = r.TenantId
            WHERE r.TenantId = @TenantId AND r.AutomationId = @AutomationId
            ORDER BY r.DueAtUtc DESC, r.Id DESC
            """, new { TenantId = tenantId, AutomationId = automationId, Take = take }, cancellationToken: ct));
        return rows.Select(r => new CommandAutomationRunDto(
            r.Id, r.TriggerKey, r.Sequence, r.VehicleId, r.PlateNumber, Utc(r.DueAtUtc) ?? DateTime.UtcNow,
            Enum.TryParse<AutomationRunStatus>(r.Status, out var st) ? st : AutomationRunStatus.Due,
            r.CommandId, r.Message, Utc(r.ProcessedAt))).ToList();
    }

    private static DynamicParameters AutomationParameters(int tenantId, CommandAutomationRecord record)
    {
        var p = new DynamicParameters();
        p.Add("TenantId", tenantId);
        p.Add("Name", record.Name);
        p.Add("TriggerType", record.Trigger.ToString());
        p.Add("AlertTypes", record.AlertTypes);
        p.Add("GeofenceId", record.GeofenceId);
        p.Add("WindowStart", record.WindowStart?.ToTimeSpan());
        p.Add("WindowEnd", record.WindowEnd?.ToTimeSpan());
        p.Add("OfflineHours", record.OfflineHours);
        p.Add("RentalGraceHours", record.RentalGraceHours);
        p.Add("BranchId", record.BranchId);
        p.Add("CommandType", record.CommandType);
        p.Add("RepeatEveryMinutes", record.RepeatEveryMinutes);
        p.Add("RepeatForMinutes", record.RepeatForMinutes);
        p.Add("NotifySupervisors", record.NotifySupervisors);
        return p;
    }

    private static CommandAutomationDto ToDto(AutomationRow r) => new(
        r.Id, r.Name,
        Enum.TryParse<AutomationTrigger>(r.TriggerType, out var trig) ? trig : AutomationTrigger.Alert,
        SplitTypes(r.AlertTypes), r.GeofenceId, r.GeofenceName,
        CommandScheduleRules.FormatTime(r.WindowStart is { } ws ? TimeOnly.FromTimeSpan(ws) : null),
        CommandScheduleRules.FormatTime(r.WindowEnd is { } we ? TimeOnly.FromTimeSpan(we) : null),
        r.OfflineHours, r.RentalGraceHours, r.BranchId, r.BranchName,
        r.CommandType, GpsCommandCatalog.Find(r.CommandType)?.Label ?? r.CommandType,
        CommandAutomationRules.Guard(r.CommandType),
        r.RepeatEveryMinutes, r.RepeatForMinutes, r.NotifySupervisors, r.IsEnabled,
        r.RunsLast24h, Utc(r.LastRunUtc), r.CreatedByName, Utc(r.CreatedAt) ?? DateTime.UtcNow);

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Dapper sends a DateTime as the old <c>datetime</c> type (1/300 s steps). Schedule times are
    /// compared for equality when a worker claims a run, so they travel as <c>datetime2</c>.
    /// </summary>
    internal static DynamicParameters Parameters(params (string Name, object? Value)[] values)
    {
        var p = new DynamicParameters();
        foreach (var (name, value) in values)
        {
            if (value is DateTime) p.Add(name, value, System.Data.DbType.DateTime2);
            else p.Add(name, value);
        }
        return p;
    }

    internal static IReadOnlyList<string> SplitTypes(string? stored)
        => (stored ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    internal static IReadOnlyList<int> ParseIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<int>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    internal static IReadOnlyDictionary<string, string>? ParseAttributes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json); }
        catch (JsonException) { return null; }
    }

    internal static DateTime? Utc(DateTime? value) => value is null ? null : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);

    private sealed class ScheduleRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string CommandType { get; set; } = "";
        public string? Attributes { get; set; }
        public string Target { get; set; } = "";
        public string? DeviceIds { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string Recurrence { get; set; } = "";
        public DateTime? OnceAtLocal { get; set; }
        public TimeSpan? TimeOfDay { get; set; }
        public string? DaysOfWeek { get; set; }
        public string TimeZoneId { get; set; } = "";
        public DateTime? NextRunUtc { get; set; }
        public DateTime? LastRunUtc { get; set; }
        public string? LastResult { get; set; }
        public Guid? LastBatchId { get; set; }
        public bool IsEnabled { get; set; }
        public string? CreatedByName { get; set; }
        public DateTime CreatedAt { get; set; }
        public int? GroupCount { get; set; }
    }

    private sealed class AutomationRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string TriggerType { get; set; } = "";
        public string? AlertTypes { get; set; }
        public int? GeofenceId { get; set; }
        public string? GeofenceName { get; set; }
        public TimeSpan? WindowStart { get; set; }
        public TimeSpan? WindowEnd { get; set; }
        public int? OfflineHours { get; set; }
        public int RentalGraceHours { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string CommandType { get; set; } = "";
        public int? RepeatEveryMinutes { get; set; }
        public int? RepeatForMinutes { get; set; }
        public bool NotifySupervisors { get; set; }
        public bool IsEnabled { get; set; }
        public string? CreatedByName { get; set; }
        public DateTime CreatedAt { get; set; }
        public int RunsLast24h { get; set; }
        public DateTime? LastRunUtc { get; set; }
    }

    private sealed class RunRow
    {
        public long Id { get; set; }
        public string TriggerKey { get; set; } = "";
        public int Sequence { get; set; }
        public int? VehicleId { get; set; }
        public string? PlateNumber { get; set; }
        public DateTime DueAtUtc { get; set; }
        public string Status { get; set; } = "";
        public int? CommandId { get; set; }
        public string? Message { get; set; }
        public DateTime? ProcessedAt { get; set; }
    }
}
