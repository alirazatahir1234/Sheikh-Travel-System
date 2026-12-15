using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianDualTrackerService(
    IDbConnectionFactory dbFactory,
    IGuardianSecurityRepository securityRepo,
    ILogger<GuardianDualTrackerService> logger) : IGuardianDualTrackerService
{
    public async Task<IReadOnlyList<VehicleBackupTrackerDto>> GetBackupTrackersAsync(
        int? tenantId, int? vehicleId = null, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        if (!await HasTablesAsync(conn, ct))
            return [];

        var rows = await conn.QueryAsync<VehicleBackupTrackerDto>(new CommandDefinition("""
            SELECT bt.Id, bt.TenantId, bt.VehicleId,
                   COALESCE(v.Name, CONCAT(N'Vehicle #', bt.VehicleId)) AS VehicleName,
                   COALESCE(v.RegistrationNumber, N'') AS PlateNumber,
                   (SELECT TOP 1 gd.UniqueId FROM dbo.GpsDevices gd
                    WHERE gd.VehicleId = bt.VehicleId AND gd.TenantId = bt.TenantId AND gd.IsDeleted = 0
                    ORDER BY gd.Id DESC) AS PrimaryImei,
                   (SELECT TOP 1 vcl.LastUpdate FROM dbo.VehicleCurrentLocation vcl
                    WHERE vcl.VehicleId = v.Id) AS PrimaryLastSeenAt,
                   bt.BackupImei, bt.BackupDeviceModel, bt.BackupGpsDeviceId,
                   bt.IsActive, bt.FailoverThresholdMinutes, bt.FailoverState,
                   bt.LastHeartbeatAt, bt.LastLatitude, bt.LastLongitude,
                   bt.LastBatteryPercent, bt.LastGsmSignal, bt.UpdatedAt
            FROM dbo.VehicleBackupTrackers bt
            LEFT JOIN dbo.Vehicles v ON v.Id = bt.VehicleId AND v.TenantId = bt.TenantId AND v.IsDeleted = 0
            WHERE bt.IsDeleted = 0
              AND (@TenantId IS NULL OR bt.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR bt.VehicleId = @VehicleId)
            ORDER BY bt.UpdatedAt DESC;
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<VehicleBackupTrackerDto> UpsertBackupTrackerAsync(
        int tenantId, int vehicleId, UpsertBackupTrackerRequest request, string actor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.BackupImei))
            throw new ArgumentException("Backup tracker IMEI is required.");

        using var conn = dbFactory.CreateConnection();
        var imei = request.BackupImei.Trim();
        var threshold = Math.Clamp(request.FailoverThresholdMinutes, 1, 60);

        // Tenant isolation: the vehicle (and a linked GPS device, if given) must belong to the
        // caller's company. Otherwise another company's vehicle name, plate and primary IMEI
        // would come back through GetBackupTrackersAsync.
        var vehicleOwned = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM dbo.Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0",
            new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));
        if (vehicleOwned == 0)
            throw new ArgumentException("Vehicle not found.");

        if (request.BackupGpsDeviceId is int backupDeviceId)
        {
            var deviceOwned = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM dbo.GpsDevices WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = backupDeviceId, TenantId = tenantId }, cancellationToken: ct));
            if (deviceOwned == 0)
                throw new ArgumentException("Backup GPS device not found.");
        }

        await conn.ExecuteAsync(new CommandDefinition("""
            MERGE dbo.VehicleBackupTrackers WITH (HOLDLOCK) AS t
            USING (SELECT @TenantId AS TenantId, @VehicleId AS VehicleId) AS s
               ON t.TenantId = s.TenantId AND t.VehicleId = s.VehicleId AND t.IsDeleted = 0
            WHEN MATCHED THEN UPDATE SET
                BackupImei = @BackupImei,
                BackupDeviceModel = @BackupDeviceModel,
                BackupGpsDeviceId = @BackupGpsDeviceId,
                IsActive = @IsActive,
                FailoverThresholdMinutes = @Threshold,
                UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT (
                TenantId, VehicleId, BackupImei, BackupDeviceModel, BackupGpsDeviceId,
                IsActive, FailoverThresholdMinutes, FailoverState, UpdatedAt, IsDeleted)
            VALUES (
                @TenantId, @VehicleId, @BackupImei, @BackupDeviceModel, @BackupGpsDeviceId,
                @IsActive, @Threshold, N'Standby', SYSUTCDATETIME(), 0);
            """,
            new
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                BackupImei = imei,
                request.BackupDeviceModel,
                request.BackupGpsDeviceId,
                request.IsActive,
                Threshold = threshold
            }, cancellationToken: ct));

        await securityRepo.WriteAuditAsync(
            tenantId, vehicleId, null, null,
            "BackupTrackerConfigured", actor,
            $"Configured concealed backup tracker IMEI {imei} (active={request.IsActive}, threshold={threshold}m).", ct);

        return (await GetBackupTrackersAsync(tenantId, vehicleId, ct)).First();
    }

    public async Task<BackupTrackerHeartbeatResult> RecordBackupHeartbeatAsync(
        int tenantId, int vehicleId, BackupTrackerHeartbeatRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var tracker = (await GetBackupTrackersAsync(tenantId, vehicleId, ct)).FirstOrDefault();
        if (tracker is null || !tracker.IsActive)
        {
            return new BackupTrackerHeartbeatResult(
                vehicleId, "Unconfigured", false, false, null,
                "No active backup tracker is configured for this vehicle.");
        }

        var nowUtc = request.OccurredAtUtc.HasValue
            ? DateTime.SpecifyKind(request.OccurredAtUtc.Value, DateTimeKind.Utc)
            : DateTime.UtcNow;

        var eval = GuardianDualTrackerEvaluator.Evaluate(
            tracker.FailoverState,
            tracker.PrimaryLastSeenAt.HasValue ? DateTime.SpecifyKind(tracker.PrimaryLastSeenAt.Value, DateTimeKind.Utc) : null,
            nowUtc,
            request.SpeedKmh,
            tracker.LastLatitude,
            tracker.LastLongitude,
            request.Latitude,
            request.Longitude,
            tracker.FailoverThresholdMinutes,
            nowUtc);

        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleBackupTrackers
            SET FailoverState = @State,
                LastHeartbeatAt = @NowUtc,
                LastLatitude = @Lat,
                LastLongitude = @Lng,
                LastBatteryPercent = COALESCE(@Battery, LastBatteryPercent),
                LastGsmSignal = COALESCE(@Gsm, LastGsmSignal),
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId;
            """,
            new
            {
                tracker.Id,
                TenantId = tenantId,
                State = eval.NextState,
                NowUtc = nowUtc,
                Lat = request.Latitude,
                Lng = request.Longitude,
                Battery = request.BatteryPercent,
                Gsm = request.GsmSignal
            }, cancellationToken: ct));

        long? alertId = null;
        if (eval.StateChanged)
        {
            await conn.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.TrackerFailoverLogs
                    (TenantId, VehicleId, PrimaryImei, BackupImei, EventType, Details, BackupLatitude, BackupLongitude, OccurredAt)
                VALUES
                    (@TenantId, @VehicleId, @PrimaryImei, @BackupImei, @EventType, @Details, @Lat, @Lng, @NowUtc);
                """,
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    tracker.PrimaryImei,
                    tracker.BackupImei,
                    eval.EventType,
                    Details = eval.Summary,
                    Lat = request.Latitude,
                    Lng = request.Longitude,
                    NowUtc = nowUtc
                }, cancellationToken: ct));

            if (eval.JammingSuspected || eval.FailoverTriggered)
            {
                var recorded = await securityRepo.EvaluateAndRecordEventAsync(
                    tenantId,
                    new EvaluateSecurityEventRequest(
                        vehicleId,
                        eval.JammingSuspected ? "jamming_suspected" : GuardianEventBridge.DeviceOffline,
                        request.Latitude,
                        request.Longitude,
                        request.SpeedKmh,
                        eval.Summary,
                        OccurredAtUtc: nowUtc),
                    ct);
                alertId = recorded.SecurityAlertId;
            }
        }

        return new BackupTrackerHeartbeatResult(
            vehicleId, eval.NextState, eval.JammingSuspected, eval.FailoverTriggered, alertId, eval.Summary);
    }

    public async Task<IReadOnlyList<TrackerFailoverLogDto>> GetFailoverLogsAsync(
        int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        if (!await HasTablesAsync(conn, ct))
            return [];

        var rows = await conn.QueryAsync<TrackerFailoverLogDto>(new CommandDefinition("""
            SELECT TOP (@Limit) l.Id, l.TenantId, l.VehicleId,
                   COALESCE(v.Name, CONCAT(N'Vehicle #', l.VehicleId)) AS VehicleName,
                   COALESCE(v.RegistrationNumber, N'') AS PlateNumber,
                   l.PrimaryImei, l.BackupImei, l.EventType, l.Details,
                   l.BackupLatitude, l.BackupLongitude, l.OccurredAt
            FROM dbo.TrackerFailoverLogs l
            LEFT JOIN dbo.Vehicles v ON v.Id = l.VehicleId AND v.IsDeleted = 0
            WHERE (@TenantId IS NULL OR l.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR l.VehicleId = @VehicleId)
            ORDER BY l.OccurredAt DESC;
            """,
            new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, VehicleId = vehicleId },
            cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<int> EvaluateFailoverHealthSweepAsync(CancellationToken ct = default)
    {
        var trackers = await GetBackupTrackersAsync(tenantId: null, vehicleId: null, ct);
        if (trackers.Count == 0) return 0;

        using var conn = dbFactory.CreateConnection();
        var nowUtc = DateTime.UtcNow;
        var transitions = 0;

        foreach (var t in trackers.Where(x => x.IsActive))
        {
            try
            {
                var eval = GuardianDualTrackerEvaluator.Evaluate(
                    t.FailoverState,
                    t.PrimaryLastSeenAt.HasValue ? DateTime.SpecifyKind(t.PrimaryLastSeenAt.Value, DateTimeKind.Utc) : null,
                    t.LastHeartbeatAt.HasValue ? DateTime.SpecifyKind(t.LastHeartbeatAt.Value, DateTimeKind.Utc) : null,
                    0m, t.LastLatitude, t.LastLongitude, t.LastLatitude, t.LastLongitude,
                    t.FailoverThresholdMinutes, nowUtc);

                if (!eval.StateChanged)
                    continue;

                await conn.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.VehicleBackupTrackers
                    SET FailoverState = @State, UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @Id AND TenantId = @TenantId;

                    INSERT INTO dbo.TrackerFailoverLogs
                        (TenantId, VehicleId, PrimaryImei, BackupImei, EventType, Details, BackupLatitude, BackupLongitude, OccurredAt)
                    VALUES
                        (@TenantId, @VehicleId, @PrimaryImei, @BackupImei, @EventType, @Details, @Lat, @Lng, @NowUtc);
                    """,
                    new
                    {
                        t.Id,
                        t.TenantId,
                        t.VehicleId,
                        t.PrimaryImei,
                        t.BackupImei,
                        State = eval.NextState,
                        eval.EventType,
                        Details = eval.Summary,
                        Lat = t.LastLatitude,
                        Lng = t.LastLongitude,
                        NowUtc = nowUtc
                    }, cancellationToken: ct));

                transitions++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Dual-tracker health sweep failed for vehicle {VehicleId}.", t.VehicleId);
            }
        }

        return transitions;
    }

    private static async Task<bool> HasTablesAsync(System.Data.IDbConnection conn, CancellationToken ct)
        => await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleBackupTrackers', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
}
