using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianPhase3Repository(
    IDbConnectionFactory dbFactory,
    IGuardianAnomalyDetector anomalyDetector,
    IGuardianSecurityRepository phase1Repo) : IGuardianPhase3Repository
{
    private const decimal MaxStationarySpeedKmh = 2.0m;

    public async Task<IReadOnlyList<DeviceHealthSnapshotDto>> GetDeviceHealthHistoryAsync(
        int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<DeviceHealthSnapshotDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                dh.Id, dh.TenantId, dh.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(dh.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                dh.GpsDeviceId, dh.IsOnline, dh.GpsSignalValid, dh.SatelliteCount,
                dh.GsmSignal, dh.ExternalPowerConnected, dh.BackupBatteryPercent, dh.RecordedAt
            FROM dbo.DeviceHealthHistory dh
            LEFT JOIN dbo.Vehicles v ON v.Id = dh.VehicleId
            WHERE (@TenantId IS NULL OR dh.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR dh.VehicleId = @VehicleId)
            ORDER BY dh.RecordedAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<DeviceHealthSnapshotDto> RecordDeviceHealthAsync(
        int tenantId, RecordDeviceHealthRequest request, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var recordedAt = request.RecordedAtUtc ?? DateTime.UtcNow;

        var vehicle = await connection.QueryFirstOrDefaultAsync<VehicleLookupRow>(new CommandDefinition("""
            SELECT Name, RegistrationNumber, GpsDeviceId
            FROM dbo.Vehicles
            WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { request.VehicleId, TenantId = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException($"Vehicle {request.VehicleId} not found for tenant {tenantId}.");

        var id = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO dbo.DeviceHealthHistory
                (TenantId, VehicleId, GpsDeviceId, IsOnline, GpsSignalValid, SatelliteCount,
                 GsmSignal, ExternalPowerConnected, BackupBatteryPercent, RecordedAt)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @VehicleId, @GpsDeviceId, @IsOnline, @GpsSignalValid, @SatelliteCount,
                 @GsmSignal, @ExternalPowerConnected, @BackupBatteryPercent, @RecordedAt)
            """,
            new
            {
                TenantId = tenantId,
                request.VehicleId,
                vehicle.GpsDeviceId,
                request.IsOnline,
                request.GpsSignalValid,
                request.SatelliteCount,
                request.GsmSignal,
                request.ExternalPowerConnected,
                request.BackupBatteryPercent,
                RecordedAt = recordedAt
            },
            cancellationToken: ct));

        return new DeviceHealthSnapshotDto(
            id, tenantId, request.VehicleId, vehicle.Name, vehicle.RegistrationNumber, vehicle.GpsDeviceId,
            request.IsOnline, request.GpsSignalValid, request.SatelliteCount, request.GsmSignal,
            request.ExternalPowerConnected, request.BackupBatteryPercent, recordedAt);
    }

    public async Task<GpsAnomalyAssessmentResult> AnalyzeAndRecordAnomalyAsync(
        int tenantId, GpsAnomalyCheckRequest request, CancellationToken ct = default)
    {
        var result = anomalyDetector.EvaluateTelemetry(request);

        if (result.IsAnomaly)
        {
            var eventType = result.AnomalyType == "ProlongedSignalLoss"
                ? "gps_signal_loss"
                : "gps_spoofing_anomaly";

            await phase1Repo.EvaluateAndRecordEventAsync(tenantId, new EvaluateSecurityEventRequest(
                request.VehicleId,
                eventType,
                request.CurrentLatitude,
                request.CurrentLongitude,
                (decimal)result.ImpliedSpeedKmh,
                result.Summary,
                OccurredAtUtc: request.CurrentTimestampUtc), ct);
        }

        return result;
    }

    public async Task<IReadOnlyList<ImmobilizationCommandDto>> GetImmobilizationCommandsAsync(
        int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var hasOpsCols = await HasColumnAsync(connection, "ImmobilizationCommands", "ApprovedAt", ct);
        var extraCols = hasOpsCols
            ? "ic.ApprovedAt, ic.DeviceResultText"
            : "CAST(NULL AS DATETIME2) AS ApprovedAt, CAST(NULL AS NVARCHAR(500)) AS DeviceResultText";

        var rows = await connection.QueryAsync<ImmobilizationCommandDto>(new CommandDefinition($"""
            SELECT TOP (@Limit)
                ic.Id, ic.TenantId, ic.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(ic.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ic.GpsDeviceId, ic.CommandType, ic.Status, ic.RequestedBy, ic.AuthorizedBy,
                ic.Reason, ic.VerifiedStationary, ic.SpeedAtRequest, ic.IgnitionAtRequest,
                ic.RejectionReason, ic.RequestedAt, ic.ExecutedAt, ic.AcknowledgedAt,
                {extraCols}
            FROM dbo.ImmobilizationCommands ic
            LEFT JOIN dbo.Vehicles v ON v.Id = ic.VehicleId
            WHERE ic.IsDeleted = 0
              AND (@TenantId IS NULL OR ic.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR ic.VehicleId = @VehicleId)
            ORDER BY ic.RequestedAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<ImmobilizationCommandDto> RequestImmobilizationAsync(
        int tenantId, RequestImmobilizationDto request, string actor, CancellationToken ct = default)
    {
        var commandType = string.Equals(request.CommandType, "engineResume", StringComparison.OrdinalIgnoreCase)
            ? "engineResume"
            : "engineStop";

        using var connection = dbFactory.CreateConnection();
        var live = await connection.QueryFirstOrDefaultAsync<LiveVehicleRow>(new CommandDefinition("""
            SELECT TOP 1
                v.Id AS VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                v.GpsDeviceId, vcl.Speed, vcl.Ignition, vcl.LastUpdate
            FROM dbo.Vehicles v
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """, new { request.VehicleId, TenantId = tenantId }, cancellationToken: ct))
            ?? throw new KeyNotFoundException($"Vehicle {request.VehicleId} not found for tenant {tenantId}.");

        var (isStationary, hasFreshTelemetry, allowedMinutes) = EvaluateStationaryTelemetry(live.Speed, live.Ignition, live.LastUpdate, DateTime.UtcNow);
        var blockedForSafety = commandType == "engineStop" && !isStationary;

        // T2.6: engineStop requires two-person approval (RequestedBy != AuthorizedBy) before dispatch.
        // engineResume restores safe mobility and queues immediately.
        var status = blockedForSafety
            ? (!hasFreshTelemetry ? "BlockedUnverified" : "BlockedMoving")
            : (commandType == "engineStop" ? "PendingApproval" : "Queued");

        string? authorizedBy = !blockedForSafety && commandType == "engineResume" ? actor : null;

        string? rejectionReason = !blockedForSafety
            ? null
            : (!hasFreshTelemetry
                ? $"Safety block: no fresh GPS speed telemetry within the last {allowedMinutes} minutes. Remote engine cutoff requires verified stationary status."
                : $"Safety block: vehicle is currently moving at {live.Speed:F1} km/h. Remote engine cutoff is only permitted when stationary (<= {MaxStationarySpeedKmh} km/h).");

        var cmdId = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO dbo.ImmobilizationCommands
                (TenantId, VehicleId, GpsDeviceId, CommandType, Status, RequestedBy, AuthorizedBy,
                 Reason, VerifiedStationary, SpeedAtRequest, IgnitionAtRequest, RejectionReason, RequestedAt)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @VehicleId, @GpsDeviceId, @CommandType, @Status, @Actor, @AuthorizedBy,
                 @Reason, @VerifiedStationary, @Speed, @Ignition, @RejectionReason, SYSUTCDATETIME())
            """,
            new
            {
                TenantId = tenantId,
                request.VehicleId,
                live.GpsDeviceId,
                CommandType = commandType,
                Status = status,
                Actor = actor,
                AuthorizedBy = authorizedBy,
                request.Reason,
                VerifiedStationary = isStationary,
                live.Speed,
                live.Ignition,
                RejectionReason = rejectionReason
            },
            cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
            VALUES (@TenantId, @VehicleId, @Action, @Actor, @Details)
            """,
            new
            {
                TenantId = tenantId,
                request.VehicleId,
                Action = blockedForSafety ? "ImmobilizationBlockedMoving" : $"Immobilization{status}:{commandType}",
                Actor = actor,
                Details = rejectionReason ?? (status == "PendingApproval"
                    ? $"Command #{cmdId} ({commandType}) awaiting second-person approval (stationary={isStationary})."
                    : $"Command #{cmdId} ({commandType}) queued safely (stationary={isStationary}).")
            },
            cancellationToken: ct));

        return new ImmobilizationCommandDto(
            cmdId, tenantId, request.VehicleId, live.VehicleName, live.PlateNumber, live.GpsDeviceId,
            commandType, status, actor, authorizedBy, request.Reason,
            isStationary, live.Speed, live.Ignition, rejectionReason, DateTime.UtcNow, null, null, null, null);
    }

    public async Task<ImmobilizationCommandDto?> ApproveImmobilizationCommandAsync(
        int? tenantId, long commandId, string approver, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var existing = await connection.QueryFirstOrDefaultAsync<PendingCommandRow>(new CommandDefinition("""
            SELECT ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, ic.Status, ic.RequestedBy,
                   vcl.Speed, vcl.Ignition, vcl.LastUpdate
            FROM dbo.ImmobilizationCommands ic
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ic.VehicleId
            WHERE ic.Id = @Id AND ic.IsDeleted = 0
              AND (@TenantId IS NULL OR ic.TenantId = @TenantId)
            """, new { Id = commandId, TenantId = tenantId }, cancellationToken: ct));

        if (existing is null)
            return null;

        if (!string.Equals(existing.Status, "PendingApproval", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Command #{commandId} is in status '{existing.Status}' and cannot be approved.");

        if (string.Equals(existing.RequestedBy?.Trim(), approver.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Two-person authorization required: the approver must be different from the requester.");

        var (isStationary, hasFreshTelemetry, allowedMinutes) = EvaluateStationaryTelemetry(
            existing.Speed, existing.Ignition, existing.LastUpdate, DateTime.UtcNow);

        var hasApprovedCol = await HasColumnAsync(connection, "ImmobilizationCommands", "ApprovedAt", ct);
        if (!isStationary)
        {
            var reason = !hasFreshTelemetry
                ? $"Safety block at approval: no fresh GPS speed telemetry within the last {allowedMinutes} minutes."
                : $"Safety block at approval: vehicle is moving at {existing.Speed:F1} km/h.";
            var blockedStatus = !hasFreshTelemetry ? "BlockedUnverified" : "BlockedMoving";

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.ImmobilizationCommands
                SET Status = @Status,
                    RejectionReason = @Reason,
                    VerifiedStationary = 0
                WHERE Id = @Id AND TenantId = @TenantId AND Status = N'PendingApproval'
                """, new { Id = commandId, existing.TenantId, Status = blockedStatus, Reason = reason }, cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
                VALUES (@TenantId, @VehicleId, N'ImmobilizationBlockedAtApproval', @Actor, @Details)
                """, new { existing.TenantId, existing.VehicleId, Actor = approver, Details = reason }, cancellationToken: ct));
        }
        else
        {
            var approveSql = hasApprovedCol
                ? """
                  UPDATE dbo.ImmobilizationCommands
                  SET Status = N'Queued',
                      AuthorizedBy = @Approver,
                      ApprovedAt = SYSUTCDATETIME(),
                      RequestedAt = SYSUTCDATETIME(),
                      VerifiedStationary = 1,
                      SpeedAtRequest = @Speed,
                      IgnitionAtRequest = @Ignition
                  WHERE Id = @Id AND TenantId = @TenantId AND Status = N'PendingApproval'
                  """
                : """
                  UPDATE dbo.ImmobilizationCommands
                  SET Status = N'Queued',
                      AuthorizedBy = @Approver,
                      RequestedAt = SYSUTCDATETIME(),
                      VerifiedStationary = 1,
                      SpeedAtRequest = @Speed,
                      IgnitionAtRequest = @Ignition
                  WHERE Id = @Id AND TenantId = @TenantId AND Status = N'PendingApproval'
                  """;

            await connection.ExecuteAsync(new CommandDefinition(
                approveSql,
                new { Id = commandId, existing.TenantId, Approver = approver, existing.Speed, existing.Ignition },
                cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
                VALUES (@TenantId, @VehicleId, N'ImmobilizationApproved', @Actor, @Details)
                """,
                new
                {
                    existing.TenantId,
                    existing.VehicleId,
                    Actor = approver,
                    Details = $"Command #{commandId} ({existing.CommandType}) approved by {approver} (requested by {existing.RequestedBy}) and queued for dispatch."
                },
                cancellationToken: ct));
        }

        return (await GetImmobilizationCommandsAsync(existing.TenantId, existing.VehicleId, 50, ct))
            .FirstOrDefault(c => c.Id == commandId);
    }

    public async Task<bool> AcknowledgeImmobilizationCommandAsync(
        int? tenantId, long commandId, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.ImmobilizationCommands
            SET Status = N'Acknowledged',
                ExecutedAt = COALESCE(ExecutedAt, SYSUTCDATETIME()),
                AcknowledgedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND IsDeleted = 0
              AND Status IN (N'Queued', N'Sent', N'QueuedOffline', N'Executed', N'Confirmed', N'DeviceRejected', N'NoAck')
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { Id = commandId, TenantId = tenantId }, cancellationToken: ct));

        return affected > 0;
    }

    public async Task<ImmobilizationCommandDto?> RetryImmobilizationCommandAsync(
        int? tenantId, long commandId, string actor, CancellationToken ct = default)
    {
        RetrySourceRow? source;
        using (var connection = dbFactory.CreateConnection())
        {
            source = await connection.QueryFirstOrDefaultAsync<RetrySourceRow>(new CommandDefinition("""
                SELECT Id, TenantId, VehicleId, CommandType, Status, Reason
                FROM dbo.ImmobilizationCommands
                WHERE Id = @Id AND IsDeleted = 0
                  AND (@TenantId IS NULL OR TenantId = @TenantId)
                """, new { Id = commandId, TenantId = tenantId }, cancellationToken: ct));

            if (source is null)
                return null;

            if (!GuardianImmobilizationPolicy.CanRetry(source.Status))
                throw new InvalidOperationException(
                    $"Command #{commandId} is in status '{source.Status}' and cannot be retried; only NoAck, Failed or DeviceRejected commands can.");

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
                VALUES (@TenantId, @VehicleId, N'ImmobilizationRetryRequested', @Actor, @Details)
                """,
                new
                {
                    source.TenantId,
                    source.VehicleId,
                    Actor = actor,
                    Details = $"Retry requested for command #{commandId} ({source.CommandType}, was {source.Status}); a new command goes through the stationary check and approval again."
                },
                cancellationToken: ct));
        }

        var reason = $"Retry of #{commandId}: {source.Reason}";
        if (reason.Length > 500)
            reason = reason[..500];

        // A retry is a brand-new command: same safety block, same two-person approval, fresh dispatch.
        return await RequestImmobilizationAsync(
            source.TenantId, new RequestImmobilizationDto(source.VehicleId, source.CommandType, reason), actor, ct);
    }

    private sealed record RetrySourceRow(long Id, int TenantId, int VehicleId, string CommandType, string Status, string? Reason);

    public async Task<IReadOnlyList<UnknownAlarmLogDto>> GetUnknownAlarmLogsAsync(
        int? tenantId, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.GpsUnknownAlarmLogs', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return [];

        var rows = await connection.QueryAsync<UnknownAlarmLogDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                u.Id, u.TenantId, u.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(u.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                u.GpsDeviceId, u.DeviceImei, u.DeviceModel,
                u.RawAlarm, u.RawEventType, u.OccurrenceCount, u.FirstSeenAt, u.LastSeenAt
            FROM dbo.GpsUnknownAlarmLogs u
            LEFT JOIN dbo.Vehicles v ON v.Id = u.VehicleId
            WHERE (@TenantId IS NULL OR u.TenantId = @TenantId)
            ORDER BY u.LastSeenAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }

    private static (bool IsStationary, bool HasFreshTelemetry, int AllowedMinutes) EvaluateStationaryTelemetry(
        decimal? speed, bool? ignition, DateTime? lastUpdate, DateTime utcNow)
    {
        var isParkedHeartbeat = ignition == false && speed.HasValue && speed.Value <= MaxStationarySpeedKmh;
        var allowedAge = isParkedHeartbeat
            ? GuardianAlertingPolicy.MaxParkedStationaryTelemetryAge
            : GuardianAlertingPolicy.MaxStationaryTelemetryAge;

        var hasFresh = speed.HasValue
            && lastUpdate.HasValue
            && DateTime.SpecifyKind(lastUpdate.Value, DateTimeKind.Utc) >= utcNow - allowedAge;

        return (hasFresh && speed!.Value <= MaxStationarySpeedKmh, hasFresh, (int)allowedAge.TotalMinutes);
    }

    private static async Task<bool> HasColumnAsync(
        System.Data.IDbConnection connection, string tableName, string columnName, CancellationToken ct)
        => await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH(@TableName, @ColumnName) IS NOT NULL THEN 1 ELSE 0 END",
            new { TableName = $"dbo.{tableName}", ColumnName = columnName },
            cancellationToken: ct)) == 1;

    private sealed record VehicleLookupRow(string Name, string RegistrationNumber, int? GpsDeviceId);
    private sealed record LiveVehicleRow(int VehicleId, string VehicleName, string PlateNumber, int? GpsDeviceId, decimal? Speed, bool? Ignition, DateTime? LastUpdate);
    private sealed record PendingCommandRow(long Id, int TenantId, int VehicleId, string CommandType, string Status, string RequestedBy, decimal? Speed, bool? Ignition, DateTime? LastUpdate);
}
