using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>Command Center: roster, activity log, per-company safety settings, arming and expiry.</summary>
public sealed partial class GpsDeviceRepository
{
    private static readonly string[] EngineStopTypes = ["engineStop"];

    // ── Roster ──────────────────────────────────────────────────────────────

    public async Task<ApiResponse<List<CommandDeviceDto>>> GetCommandDevicesAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.QueryAsync<CommandDeviceRow>(new CommandDefinition(
            $"""
            SELECT d.Id, d.VehicleId,
                   CASE WHEN v.Status = 5 THEN NULL ELSE v.Name END AS VehicleName,
                   CASE WHEN v.Status = 5 OR v.RegistrationNumber LIKE 'DRAFT-%' THEN NULL
                        ELSE v.RegistrationNumber END AS PlateNumber,
                   COALESCE(assignDrv.DriverName, drVcl.FullName) AS DriverName,
                   d.UniqueId, d.Name, d.Model, d.SimNumber,
                   d.SupportsEngineCutoff, d.SupportsRelay, d.RelayPurpose, d.IsActive,
                   CASE WHEN d.LastSeenAt IS NOT NULL AND d.LastSeenAt > DATEADD(minute, -30, GETUTCDATE())
                        THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsOnline,
                   CASE WHEN d.TraccarDeviceId IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsTraccarLinked,
                   d.LastSeenAt,
                   vcl.LastUpdate AS LastPositionAt,
                   CAST(COALESCE(vcl.Speed, d.LastSpeed) AS DECIMAL(9,2)) AS LastSpeed,
                   d.LastIgnition,
                   CAST(d.LastBatteryLevel AS DECIMAL(9,2)) AS LastBatteryLevel,
                   CAST(d.LastRssi AS INT) AS LastRssi,
                   openStop.Status AS OpenStopStatus,
                   lastEngine.CommandType AS LastEngineCommandType,
                   CAST(ISNULL(openCount.Cnt, 0) AS INT) AS OpenCommandCount
            FROM GpsDevices d
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = d.VehicleId
            LEFT JOIN Drivers drVcl ON drVcl.Id = vcl.DriverId AND drVcl.IsDeleted = 0
            OUTER APPLY (
                SELECT TOP 1 dr.FullName AS DriverName
                FROM AssignmentHistory a
                INNER JOIN Drivers dr ON dr.Id = a.DriverId AND dr.IsDeleted = 0
                WHERE a.VehicleId = d.VehicleId AND a.IsDeleted = 0
                  AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
                ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC
            ) assignDrv
            OUTER APPLY (
                SELECT TOP 1 c.Status
                FROM GpsDeviceCommands c
                WHERE c.GpsDeviceId = d.Id AND c.IsDeleted = 0 AND c.CommandType = N'engineStop'
                  AND c.Status IN (N'PendingApproval', N'armed', N'pending')
                ORDER BY c.RequestedAt DESC
            ) openStop
            OUTER APPLY (
                SELECT TOP 1 c.CommandType
                FROM GpsDeviceCommands c
                WHERE c.GpsDeviceId = d.Id AND c.IsDeleted = 0
                  AND c.CommandType IN (N'engineStop', N'engineResume')
                  AND c.Status IN (N'sent', N'acknowledged')
                ORDER BY COALESCE(c.CompletedAt, c.UpdatedAt, c.RequestedAt) DESC
            ) lastEngine
            OUTER APPLY (
                SELECT COUNT(*) AS Cnt
                FROM GpsDeviceCommands c
                WHERE c.GpsDeviceId = d.Id AND c.IsDeleted = 0
                  AND c.Status IN (N'PendingApproval', N'armed', N'pending')
            ) openCount
            WHERE d.IsDeleted = 0
              {TrackerTenantSql.DeviceScopeFilter}
            ORDER BY CASE WHEN v.Name IS NULL THEN 1 ELSE 0 END, v.Name, d.Name
            """,
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));

        var items = rows.Select(r => new CommandDeviceDto(
            r.Id, r.VehicleId, r.VehicleName, r.PlateNumber, r.DriverName,
            r.UniqueId ?? "", r.Name ?? "", r.Model, r.SimNumber,
            r.SupportsEngineCutoff, r.SupportsRelay, r.RelayPurpose,
            r.IsActive, r.IsOnline, r.IsTraccarLinked,
            GpsUtcDateTime.AsUtc(r.LastSeenAt), GpsUtcDateTime.AsUtc(r.LastPositionAt),
            r.LastSpeed, r.LastIgnition, r.LastBatteryLevel, r.LastRssi,
            EngineStateOf(r.OpenStopStatus, r.LastEngineCommandType),
            r.OpenCommandCount)).ToList();

        return ApiResponse<List<CommandDeviceDto>>.SuccessResponse(items);
    }

    internal static string EngineStateOf(string? openStopStatus, string? lastDeliveredEngineCommand) => openStopStatus switch
    {
        GpsCommandStatuses.PendingApproval => "AwaitingApproval",
        GpsCommandStatuses.Armed => "Armed",
        GpsCommandStatuses.Pending => "Sending",
        _ => string.Equals(lastDeliveredEngineCommand, "engineStop", StringComparison.OrdinalIgnoreCase)
            ? "Immobilised"
            : "Enabled"
    };

    // ── Activity ────────────────────────────────────────────────────────────

    public async Task<ApiResponse<CommandActivityPageDto>> GetCommandActivityAsync(
        GetCommandActivityQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 10, 200);

        const string baseFrom = """
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            """;
        var where = $"""

            WHERE c.IsDeleted = 0
              {TrackerTenantSql.DeviceScopeFilter}
            """;
        if (request.GpsDeviceId is > 0) where += " AND c.GpsDeviceId = @GpsDeviceId";
        if (request.VehicleId is > 0) where += " AND d.VehicleId = @VehicleId";
        if (!string.IsNullOrWhiteSpace(request.CommandType)) where += " AND c.CommandType = @CommandType";
        if (request.From.HasValue) where += " AND c.RequestedAt >= @From";
        if (request.To.HasValue) where += " AND c.RequestedAt <= @To";
        var filter = baseFrom + where;

        var statusFilter = "";
        string[]? statuses = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            statuses = request.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (statuses.Length > 0) statusFilter = " AND c.Status IN @Statuses";
        }

        var args = new
        {
            TenantId = tenantId,
            request.GpsDeviceId,
            request.VehicleId,
            request.CommandType,
            request.From,
            request.To,
            Statuses = statuses,
            Offset = (page - 1) * pageSize,
            PageSize = pageSize
        };

        var rows = (await connection.QueryAsync<CommandActivityRow>(new CommandDefinition(
            $"""
            SELECT c.Id, c.GpsDeviceId, d.Name AS DeviceName, d.VehicleId,
                   v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                   c.CommandType, c.Status, c.Transport, c.Reason, c.Note, c.Source,
                   c.RequestedBy, ru.FullName AS RequestedByName, c.RequestedAt,
                   c.ApprovedBy, au.FullName AS ApprovedByName, c.ApprovedAt,
                   c.CompletedAt, c.ExpiresAt, c.ArmedAt, c.ArmedReason, c.ErrorMessage,
                   resp.ResponseText AS LastResponse, resp.ReceivedAt AS LastResponseAt,
                   c.RetryCount, c.MaxRetries, c.BatchId
            {baseFrom}
            OUTER APPLY (
                SELECT TOP 1 r.ResponseText, r.ReceivedAt
                FROM GpsCommandResponses r
                WHERE r.CommandId = c.Id
                ORDER BY r.ReceivedAt DESC
            ) resp
            LEFT JOIN Users ru ON CAST(ru.Id AS NVARCHAR(50)) = c.RequestedBy
            LEFT JOIN Users au ON CAST(au.Id AS NVARCHAR(50)) = c.ApprovedBy
            {where}{statusFilter}
            ORDER BY c.RequestedAt DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            args,
            cancellationToken: cancellationToken))).ToList();

        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(*) {filter}{statusFilter}", args, cancellationToken: cancellationToken));

        var counts = (await connection.QueryAsync<(string Status, int Cnt)>(new CommandDefinition(
            $"SELECT c.Status, COUNT(*) AS Cnt {filter} GROUP BY c.Status", args, cancellationToken: cancellationToken)))
            .ToDictionary(x => x.Status, x => x.Cnt, StringComparer.OrdinalIgnoreCase);

        var items = rows.Select(r => new CommandActivityItemDto(
            r.Id, r.GpsDeviceId, r.DeviceName, r.VehicleId, r.VehicleName, r.PlateNumber,
            r.CommandType ?? "", GpsCommandCatalog.Find(r.CommandType ?? "")?.Label ?? r.CommandType ?? "",
            GpsCommandPolicy.RiskOf(r.CommandType ?? "").ToString(),
            r.Status ?? "", r.Transport, r.Reason, r.Note, r.Source,
            r.RequestedBy, r.RequestedByName, GpsUtcDateTime.AsUtc(r.RequestedAt),
            r.ApprovedBy, r.ApprovedByName, GpsUtcDateTime.AsUtc(r.ApprovedAt),
            GpsUtcDateTime.AsUtc(r.CompletedAt), GpsUtcDateTime.AsUtc(r.ExpiresAt),
            GpsUtcDateTime.AsUtc(r.ArmedAt), r.ArmedReason, r.ErrorMessage,
            r.LastResponse, GpsUtcDateTime.AsUtc(r.LastResponseAt),
            r.RetryCount, r.MaxRetries, r.BatchId)).ToList();

        return ApiResponse<CommandActivityPageDto>.SuccessResponse(
            new CommandActivityPageDto(items, total, page, pageSize, counts));
    }

    // ── Settings ────────────────────────────────────────────────────────────

    public async Task<CommandCenterSettings> GetCommandCenterSettingsAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await LoadCommandCenterSettingsAsync(connection, tenantId, cancellationToken);
    }

    private static async Task<CommandCenterSettings> LoadCommandCenterSettingsAsync(
        IDbConnection connection, int? tenantId, CancellationToken cancellationToken)
    {
        if (tenantId is null or <= 0)
            return CommandCenterSettings.Default;

        var row = await connection.QueryFirstOrDefaultAsync<SettingsRow>(new CommandDefinition(
            """
            SELECT EngineCutoffMaxSpeedKmh, MaxPositionAgeMinutes, RequireApprovalForCritical,
                   CriticalExpiryMinutes, ArmedMaxMinutes, ApprovalTimeoutMinutes
            FROM GpsCommandCenterSettings
            WHERE TenantId = @TenantId
            """,
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));

        return row is null ? CommandCenterSettings.Default : row.ToSettings();
    }

    public async Task<ApiResponse<CommandCenterSettings>> SaveCommandCenterSettingsAsync(
        CommandCenterSettings settings, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var s = settings.Normalized();
        await connection.ExecuteAsync(new CommandDefinition(
            """
            MERGE GpsCommandCenterSettings AS t
            USING (SELECT @TenantId AS TenantId) AS src ON t.TenantId = src.TenantId
            WHEN MATCHED THEN UPDATE SET
                EngineCutoffMaxSpeedKmh = @EngineCutoffMaxSpeedKmh,
                MaxPositionAgeMinutes = @MaxPositionAgeMinutes,
                RequireApprovalForCritical = @RequireApprovalForCritical,
                CriticalExpiryMinutes = @CriticalExpiryMinutes,
                ArmedMaxMinutes = @ArmedMaxMinutes,
                ApprovalTimeoutMinutes = @ApprovalTimeoutMinutes,
                UpdatedBy = @UpdatedBy,
                UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (TenantId, EngineCutoffMaxSpeedKmh, MaxPositionAgeMinutes, RequireApprovalForCritical,
                 CriticalExpiryMinutes, ArmedMaxMinutes, ApprovalTimeoutMinutes, UpdatedBy, UpdatedAt)
            VALUES
                (@TenantId, @EngineCutoffMaxSpeedKmh, @MaxPositionAgeMinutes, @RequireApprovalForCritical,
                 @CriticalExpiryMinutes, @ArmedMaxMinutes, @ApprovalTimeoutMinutes, @UpdatedBy, SYSUTCDATETIME());
            """,
            new
            {
                TenantId = tenantId,
                s.EngineCutoffMaxSpeedKmh,
                s.MaxPositionAgeMinutes,
                s.RequireApprovalForCritical,
                s.CriticalExpiryMinutes,
                s.ArmedMaxMinutes,
                s.ApprovalTimeoutMinutes,
                UpdatedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<CommandCenterSettings>.SuccessResponse(s, "Command safety settings saved.");
    }

    // ── Safety interlock ────────────────────────────────────────────────────

    /// <summary>Speed/position interlock for one vehicle, using the company's own limits.</summary>
    private static async Task<CutoffDecision> EvaluateCutoffForVehicleAsync(
        IDbConnection connection, int? vehicleId, CommandCenterSettings settings, CancellationToken cancellationToken)
    {
        if (vehicleId is null or <= 0)
            return GpsCommandPolicy.EvaluateCutoff(null, null, DateTime.UtcNow, settings);

        var state = await connection.QueryFirstOrDefaultAsync<PositionRow>(new CommandDefinition(
            "SELECT CAST(Speed AS DECIMAL(9,2)) AS Speed, LastUpdate FROM VehicleCurrentLocation WHERE VehicleId = @VehicleId",
            new { VehicleId = vehicleId },
            cancellationToken: cancellationToken));

        return GpsCommandPolicy.EvaluateCutoff(
            GpsUtcDateTime.AsUtc(state?.LastUpdate), state?.Speed, DateTime.UtcNow, settings);
    }

    /// <summary>
    /// Restore wins: an engine-resume request cancels any engine cut-off for the same tracker that
    /// is still waiting (approval, armed or queued), so a vehicle is never stopped after the operator
    /// decided to let it go.
    /// </summary>
    private async Task<int> CancelOpenEngineStopsAsync(
        IDbConnection connection, int gpsDeviceId, int tenantId, CancellationToken cancellationToken)
    {
        return await connection.ExecuteAsync(new CommandDefinition(
            $"""
            UPDATE c
            SET Status = N'cancelled',
                ApprovalStatus = CASE WHEN c.Status = N'PendingApproval' THEN N'Cancelled' ELSE c.ApprovalStatus END,
                ErrorMessage = N'Superseded by Restore engine',
                CancelledAt = GETUTCDATE(),
                CancelledBy = @CancelledBy,
                UpdatedAt = GETUTCDATE()
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE c.GpsDeviceId = @GpsDeviceId AND c.IsDeleted = 0
              AND c.CommandType IN @Types
              AND c.Status IN (N'PendingApproval', N'armed', N'pending')
              {TrackerTenantSql.DeviceScopeFilter}
            """,
            new
            {
                GpsDeviceId = gpsDeviceId,
                Types = EngineStopTypes,
                TenantId = tenantId,
                CancelledBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));
    }

    // ── Background: arming and expiry ───────────────────────────────────────

    /// <summary>Ends commands that were not delivered in their window. Never sends anything late.</summary>
    public async Task<int> ExpireStaleCommandsAsync(CancellationToken cancellationToken = default)
    {
        // PLATFORM-SCOPE: background worker sweeps every tenant's queue by expiry time only.
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDeviceCommands
            SET Status = N'expired',
                ApprovalStatus = CASE WHEN Status = N'PendingApproval' THEN N'Expired' ELSE ApprovalStatus END,
                ErrorMessage = CASE
                    WHEN Status = N'PendingApproval' THEN N'No one approved it in time.'
                    WHEN Status = N'armed' THEN COALESCE(N'Never became safe to send: ' + ArmedReason, N'Never became safe to send.')
                    ELSE COALESCE(ErrorMessage, N'Not delivered in time.') END,
                UpdatedAt = GETUTCDATE()
            WHERE IsDeleted = 0
              AND Status IN (N'PendingApproval', N'armed', N'pending')
              AND ExpiresAt IS NOT NULL AND ExpiresAt <= GETUTCDATE()
            """,
            cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Sends armed commands whose vehicle is now safely slow on a fresh fix; refreshes the waiting
    /// reason on the rest so operators see live state.
    /// </summary>
    public async Task<int> DispatchArmedCommandsAsync(CancellationToken cancellationToken = default)
    {
        // PLATFORM-SCOPE: background worker; each row carries its own c.TenantId for settings and notifications.
        using var connection = dbFactory.CreateConnection();
        var armed = (await connection.QueryAsync<ArmedRow>(new CommandDefinition(
            """
            SELECT TOP 200 c.Id, c.CommandType, c.CommandKey, c.Transport, c.RenderedPayload, c.Attributes,
                   c.Status, c.Reason, COALESCE(c.TenantId, d.TenantId) AS TenantId, d.Name AS DeviceName,
                   d.TraccarDeviceId, d.VehicleId, c.ArmedReason, d.SimNumber,
                   CAST(vcl.Speed AS DECIMAL(9,2)) AS Speed, vcl.LastUpdate
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId AND d.IsDeleted = 0
            LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = d.VehicleId
            WHERE c.Status = N'armed' AND c.IsDeleted = 0
              AND (c.ExpiresAt IS NULL OR c.ExpiresAt > GETUTCDATE())
            ORDER BY c.ArmedAt
            """,
            cancellationToken: cancellationToken))).ToList();

        if (armed.Count == 0)
            return 0;

        var settingsByTenant = new Dictionary<int, CommandCenterSettings>();
        var dispatched = 0;
        foreach (var row in armed)
        {
            var tenantKey = row.TenantId ?? 0;
            if (!settingsByTenant.TryGetValue(tenantKey, out var settings))
            {
                settings = await LoadCommandCenterSettingsAsync(connection, row.TenantId, cancellationToken);
                settingsByTenant[tenantKey] = settings;
            }

            var decision = GpsCommandPolicy.EvaluateCutoff(
                GpsUtcDateTime.AsUtc(row.LastUpdate), row.Speed, DateTime.UtcNow, settings);

            if (!decision.Allowed)
            {
                if (!string.Equals(decision.Reason, row.ArmedReason, StringComparison.Ordinal))
                {
                    await connection.ExecuteAsync(new CommandDefinition(
                        "UPDATE GpsDeviceCommands SET ArmedReason = @Reason, UpdatedAt = GETUTCDATE() WHERE Id = @Id AND Status = N'armed' AND TenantId = @TenantId",
                        new { row.Id, Reason = Trim(decision.Reason, 200), row.TenantId },
                        cancellationToken: cancellationToken));
                }
                continue;
            }

            // Claim the row first so two workers can never send it twice.
            var claimed = await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE GpsDeviceCommands SET Status = N'pending', ArmedReason = NULL, UpdatedAt = GETUTCDATE() WHERE Id = @Id AND Status = N'armed'",
                new { row.Id },
                cancellationToken: cancellationToken));
            if (claimed == 0)
                continue;

            var (sent, message) = await DispatchStoredCommandAsync(connection, row.ToPending(), cancellationToken);
            logger.LogInformation(
                "Armed GPS command {CommandId} ({CommandType}) released after safety check: {Outcome} — {Message}",
                row.Id, row.CommandType, sent ? "sent" : "not sent", message);
            if (sent) dispatched++;
        }

        return dispatched;
    }

    private static string? Trim(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];

    // ── Dapper rows ─────────────────────────────────────────────────────────

    private sealed class CommandDeviceRow
    {
        public int Id { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleName { get; set; }
        public string? PlateNumber { get; set; }
        public string? DriverName { get; set; }
        public string? UniqueId { get; set; }
        public string? Name { get; set; }
        public string? Model { get; set; }
        public string? SimNumber { get; set; }
        public bool SupportsEngineCutoff { get; set; }
        public bool SupportsRelay { get; set; }
        public string? RelayPurpose { get; set; }
        public bool IsActive { get; set; }
        public bool IsOnline { get; set; }
        public bool IsTraccarLinked { get; set; }
        public DateTime? LastSeenAt { get; set; }
        public DateTime? LastPositionAt { get; set; }
        public decimal? LastSpeed { get; set; }
        public bool? LastIgnition { get; set; }
        public decimal? LastBatteryLevel { get; set; }
        public int? LastRssi { get; set; }
        public string? OpenStopStatus { get; set; }
        public string? LastEngineCommandType { get; set; }
        public int OpenCommandCount { get; set; }
    }

    private sealed class CommandActivityRow
    {
        public int Id { get; set; }
        public int GpsDeviceId { get; set; }
        public string? DeviceName { get; set; }
        public int? VehicleId { get; set; }
        public string? VehicleName { get; set; }
        public string? PlateNumber { get; set; }
        public string? CommandType { get; set; }
        public string? Status { get; set; }
        public string? Transport { get; set; }
        public string? Reason { get; set; }
        public string? Note { get; set; }
        public string? Source { get; set; }
        public string? RequestedBy { get; set; }
        public string? RequestedByName { get; set; }
        public DateTime RequestedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public string? ApprovedByName { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public DateTime? ArmedAt { get; set; }
        public string? ArmedReason { get; set; }
        public string? ErrorMessage { get; set; }
        public string? LastResponse { get; set; }
        public DateTime? LastResponseAt { get; set; }
        public int RetryCount { get; set; }
        public int MaxRetries { get; set; }
        public Guid? BatchId { get; set; }
    }

    private sealed class SettingsRow
    {
        public decimal EngineCutoffMaxSpeedKmh { get; set; }
        public int MaxPositionAgeMinutes { get; set; }
        public bool RequireApprovalForCritical { get; set; }
        public int CriticalExpiryMinutes { get; set; }
        public int ArmedMaxMinutes { get; set; }
        public int ApprovalTimeoutMinutes { get; set; }

        public CommandCenterSettings ToSettings() => new CommandCenterSettings(
            EngineCutoffMaxSpeedKmh, MaxPositionAgeMinutes, RequireApprovalForCritical,
            CriticalExpiryMinutes, ArmedMaxMinutes, ApprovalTimeoutMinutes).Normalized();
    }

    private sealed class PositionRow
    {
        public decimal? Speed { get; set; }
        public DateTime? LastUpdate { get; set; }
    }

    private sealed class ArmedRow
    {
        public int Id { get; set; }
        public string CommandType { get; set; } = "";
        public string? CommandKey { get; set; }
        public string? Transport { get; set; }
        public string? RenderedPayload { get; set; }
        public string? Attributes { get; set; }
        public string Status { get; set; } = "";
        public string? Reason { get; set; }
        public int? TenantId { get; set; }
        public string? DeviceName { get; set; }
        public int? TraccarDeviceId { get; set; }
        public int? VehicleId { get; set; }
        public string? ArmedReason { get; set; }
        public string? SimNumber { get; set; }
        public decimal? Speed { get; set; }
        public DateTime? LastUpdate { get; set; }

        public PendingCommandRow ToPending() => new()
        {
            Id = Id,
            CommandType = CommandType,
            CommandKey = CommandKey,
            Transport = Transport,
            RenderedPayload = RenderedPayload,
            Attributes = Attributes,
            Status = GpsCommandStatuses.Pending,
            Reason = Reason,
            TenantId = TenantId,
            DeviceName = DeviceName,
            TraccarDeviceId = TraccarDeviceId,
            VehicleId = VehicleId,
            SimNumber = SimNumber
        };
    }
}
