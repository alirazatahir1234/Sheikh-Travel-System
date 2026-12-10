using System.Data;
using System.Data.Common;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Live Guardian AI background worker (every 30 s, single-instance guarded via SQL sp_getapplock):
/// 1) Evaluates non-Manual ArmMode transitions (Scheduled, IgnitionOff, Geofence).
/// 2) Safety-net mirror of GpsAlertEvents for all protected vehicles (armed or disarmed) into Guardian
///    security events by persisted watermark, skipping events already evaluated inline on GPS ingest.
/// 3) Safety-net movement and armed parking-radius exit detection from live positions.
/// 4) Escalates unanswered High (61–80, after 10m) and Critical (81–100, after 5m) alerts (package-tier gated).
/// 5) Appends IncidentLocations for active TheftIncidents.
/// 6) Sends queued immobilization commands only after re-verifying stationary status (with 15m parked heartbeat window).
/// 7) Atomically claims and dispatches Queued/RetryPending NotificationDeliveries (with stale-claim rescue).
/// 8) Periodic DeviceHealthHistory snapshots (every 15 min) and 90-day retention purge (daily).
/// Each step runs on its own, so one failing step does not stop the others.
/// </summary>
public sealed class GuardianSecurityMonitorHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<GuardianSecurityMonitorHostedService> logger) : BackgroundService
{
    private const string AlertWatermarkName = "GpsAlertEvents.LastId";
    private const string DeviceHealthLastRunKey = "DeviceHealth.LastRunUnixSeconds";
    private const string RetentionLastRunKey = "Retention.LastRunUnixSeconds";
    private const string CycleAppLockResource = "GuardianSecurityMonitor:Cycle";
    private const int AlertBatchSize = 200;
    private const int DeliveryBatchSize = 50;
    private const int RetentionDays = 90;

    /// <summary>Rows newer than this are left for the next cycle (identity ids can commit out of order).</summary>
    private static readonly TimeSpan AlertSettleDelay = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "GuardianSecurityMonitorHostedService cycle failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var dbFactory = sp.GetRequiredService<IDbConnectionFactory>();
        var phase1Repo = sp.GetRequiredService<IGuardianSecurityRepository>();
        var deliveryDispatcher = sp.GetRequiredService<IGuardianDeliveryDispatcher>();
        var realtime = sp.GetRequiredService<IGuardianRealtimePublisher>();
        var riskScorer = sp.GetRequiredService<IGuardianRiskScorer>();
        var timeZones = sp.GetRequiredService<ITenantTimeZoneResolver>();
        var entitlements = sp.GetRequiredService<IGuardianEntitlementService>();
        var guardianInline = sp.GetRequiredService<IGuardianInlineIngestService>();
        var traccar = sp.GetService<ITraccarClient>();

        using var connection = dbFactory.CreateConnection();
        if (connection is DbConnection dbConn && dbConn.State != ConnectionState.Open)
            await dbConn.OpenAsync(ct);
        else if (connection.State != ConnectionState.Open)
            connection.Open();

        // Single-instance guard across scaled API replicas (session-scoped lock requires open connection).
        var lockResult = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @res INT;
            EXEC @res = sp_getapplock
                @Resource = @Resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Session',
                @LockTimeout = 0;
            SELECT @res;
            """, new { Resource = CycleAppLockResource }, cancellationToken: ct));

        if (lockResult < 0)
        {
            logger.LogDebug("Guardian monitor cycle skipped: another instance holds lock {Resource} (code {Code}).",
                CycleAppLockResource, lockResult);
            return;
        }

        try
        {
            var ready = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL
                             AND OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NOT NULL
                             AND OBJECT_ID('dbo.TheftIncidents', 'U') IS NOT NULL
                             AND OBJECT_ID('dbo.NotificationDeliveries', 'U') IS NOT NULL
                             AND OBJECT_ID('dbo.GuardianMonitorState', 'U') IS NOT NULL
                             AND COL_LENGTH('dbo.NotificationDeliveries', 'RecipientUserId') IS NOT NULL
                             AND COL_LENGTH('dbo.VehicleSecurityProfiles', 'OwnerUserId') IS NOT NULL
                    THEN 1 ELSE 0 END
                """, cancellationToken: ct)) == 1;
            if (!ready)
                return;

            await RunStepAsync("auto-arm modes",
                () => ProcessAutoArmModesAsync(connection, riskScorer, timeZones, ct), ct);
            await RunStepAsync("alert mirroring",
                () => ProcessProtectedVehicleAlertsAsync(connection, phase1Repo, deliveryDispatcher, realtime, riskScorer, timeZones, entitlements, ct), ct);
            await RunStepAsync("movement & parking detection",
                () => ProcessProtectedVehicleMovementAsync(connection, phase1Repo, deliveryDispatcher, realtime, riskScorer, timeZones, entitlements, ct), ct);
            await RunStepAsync("unanswered-alert escalation",
                () => GuardianAlertNotifier.QueueUnansweredEscalationsAsync(connection, DateTime.UtcNow, ct, timeZones, entitlements), ct);
            await RunStepAsync("incident location trail",
                () => AppendActiveIncidentLocationsAsync(connection, ct), ct);
            await RunStepAsync("immobilization dispatch",
                () => DispatchQueuedImmobilizationCommandsAsync(connection, traccar, realtime, guardianInline, ct), ct);
            await RunStepAsync("immobilization ACK timeout",
                () => FlagUnacknowledgedImmobilizationCommandsAsync(connection, guardianInline, ct), ct);
            await RunStepAsync("notification dispatch",
                () => ProcessQueuedDeliveriesAsync(connection, deliveryDispatcher, ct), ct);
            await RunStepAsync("device health snapshots",
                () => RecordDeviceHealthSnapshotsAsync(connection, ct), ct);
            await RunStepAsync("data retention purge",
                () => PurgeExpiredDataAsync(connection, ct), ct);
        }
        finally
        {
            try
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    EXEC sp_releaseapplock @Resource = @Resource, @LockOwner = 'Session';
                    """, new { Resource = CycleAppLockResource }, cancellationToken: CancellationToken.None));
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Could not explicitly release app lock {Resource}; closing session will release it.",
                    CycleAppLockResource);
            }
        }
    }

    private async Task RunStepAsync(string name, Func<Task> step, CancellationToken ct)
    {
        try
        {
            await step();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Guardian monitor step '{Step}' failed; other steps continue.", name);
        }
    }

    private async Task ProcessAutoArmModesAsync(
        IDbConnection connection,
        IGuardianRiskScorer riskScorer,
        ITenantTimeZoneResolver timeZones,
        CancellationToken ct)
    {
        var hasParkingCols = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmedLatitude') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        var hasGeofenceState = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleGeofenceState', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        var geofenceExpr = hasGeofenceState
            ? "CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.VehicleGeofenceState gs WHERE gs.VehicleId = vsp.VehicleId AND gs.TenantId = vsp.TenantId AND gs.IsInside = 1) THEN 1 ELSE 0 END AS BIT)"
            : "CAST(0 AS BIT)";

        var rows = (await connection.QueryAsync<AutoArmRow>(new CommandDefinition($"""
            SELECT TOP 200
                vsp.TenantId, vsp.VehicleId, vsp.IsArmed, vsp.ArmMode,
                vsp.AuthorizedStartHour, vsp.AuthorizedEndHour,
                vcl.Ignition, vcl.Speed, vcl.Latitude, vcl.Longitude, vcl.LastUpdate,
                {geofenceExpr} AS IsInsideGeofence
            FROM dbo.VehicleSecurityProfiles vsp
            INNER JOIN dbo.Vehicles v ON v.Id = vsp.VehicleId AND v.TenantId = vsp.TenantId AND v.IsDeleted = 0
            INNER JOIN dbo.Tenants tn ON tn.Id = vsp.TenantId AND tn.DeletedAt IS NULL
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = vsp.VehicleId
            WHERE vsp.IsDeleted = 0
              AND vsp.ArmMode IN (N'Scheduled', N'IgnitionOff', N'Geofence')
            """, cancellationToken: ct))).ToList();

        var utcNow = DateTime.UtcNow;
        foreach (var row in rows)
        {
            bool? withinHours = null;
            if (row.AuthorizedStartHour is not null && row.AuthorizedEndHour is not null)
            {
                var zone = await timeZones.GetTenantTimeZoneAsync(row.TenantId, ct);
                var localHour = GuardianAlertingPolicy.LocalHour(utcNow, zone);
                withinHours = riskScorer.IsWithinAuthorizedHours(localHour, row.AuthorizedStartHour, row.AuthorizedEndHour);
            }

            var lastUpdateUtc = row.LastUpdate.HasValue
                ? DateTime.SpecifyKind(row.LastUpdate.Value, DateTimeKind.Utc)
                : (DateTime?)null;

            var desired = GuardianAlertingPolicy.EvaluateAutoArmState(
                row.ArmMode, row.IsArmed, withinHours, row.Ignition, row.Speed, lastUpdateUtc, row.IsInsideGeofence, utcNow);

            if (desired is null)
                continue;

            var arm = desired.Value;
            if (hasParkingCols)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.VehicleSecurityProfiles
                    SET IsArmed = @IsArmed,
                        ArmedLatitude = CASE WHEN @IsArmed = 1 THEN @Lat ELSE NULL END,
                        ArmedLongitude = CASE WHEN @IsArmed = 1 THEN @Lon ELSE NULL END,
                        ArmedAt = CASE WHEN @IsArmed = 1 THEN SYSUTCDATETIME() ELSE NULL END,
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
                    """,
                    new { IsArmed = arm, Lat = row.Latitude, Lon = row.Longitude, row.VehicleId, row.TenantId },
                    cancellationToken: ct));
            }
            else
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.VehicleSecurityProfiles
                    SET IsArmed = @IsArmed, UpdatedAt = SYSUTCDATETIME()
                    WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
                    """, new { IsArmed = arm, row.VehicleId, row.TenantId }, cancellationToken: ct));
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                IF OBJECT_ID('dbo.SecurityAuditLogs', 'U') IS NOT NULL
                INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
                VALUES (@TenantId, @VehicleId, @Action, N'guardian-auto-arm', @Details)
                """,
                new
                {
                    row.TenantId,
                    row.VehicleId,
                    Action = arm ? "VehicleAutoArmed" : "VehicleAutoDisarmed",
                    Details = $"ArmMode '{row.ArmMode}' transitioned vehicle to IsArmed={arm}."
                },
                cancellationToken: ct));
        }
    }

    private async Task ProcessProtectedVehicleAlertsAsync(
        IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianDeliveryDispatcher deliveryDispatcher,
        IGuardianRealtimePublisher realtime,
        IGuardianRiskScorer riskScorer,
        ITenantTimeZoneResolver timeZones,
        IGuardianEntitlementService entitlements,
        CancellationToken ct)
    {
        var lastId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition("""
            SELECT LastValue FROM dbo.GuardianMonitorState WHERE Name = @Name
            """, new { Name = AlertWatermarkName }, cancellationToken: ct));

        if (lastId is null)
        {
            var maxId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
                "SELECT MAX(CAST(Id AS BIGINT)) FROM dbo.GpsAlertEvents", cancellationToken: ct)) ?? 0;
            await SaveStateAsync(connection, AlertWatermarkName, maxId, ct);
            return;
        }

        var rows = (await connection.QueryAsync<GpsAlertRow>(new CommandDefinition("""
            SELECT TOP (@Batch)
                CAST(ga.Id AS BIGINT) AS Id, v.TenantId, ga.VehicleId, ga.EventType,
                ga.Latitude, ga.Longitude, ga.Speed, ga.Message, ga.Timestamp,
                vsp.Id AS ProfileId, vsp.IsArmed, vsp.AuthorizedStartHour, vsp.AuthorizedEndHour,
                vsp.AlertOnUnauthorizedIgnition, vsp.AlertOnUnauthorizedMovement, vsp.AlertOnPowerCut,
                vsp.AlertOnGeofenceExit, vsp.AlertOnOffline, vsp.AlertOnTamper
            FROM dbo.GpsAlertEvents ga
            INNER JOIN dbo.Vehicles v ON v.Id = ga.VehicleId
            INNER JOIN dbo.Tenants tn ON tn.Id = v.TenantId AND tn.DeletedAt IS NULL
            LEFT JOIN dbo.VehicleSecurityProfiles vsp
                ON vsp.VehicleId = ga.VehicleId AND vsp.TenantId = v.TenantId
               AND vsp.IsDeleted = 0
               AND v.IsDeleted = 0 AND ga.IsDeleted = 0
            WHERE ga.Id > @LastId
              AND ga.CreatedAt <= @SettledBefore
            ORDER BY ga.Id ASC
            """,
            new
            {
                Batch = AlertBatchSize,
                LastId = lastId.Value,
                SettledBefore = DateTime.UtcNow - AlertSettleDelay
            },
            cancellationToken: ct))).ToList();

        if (rows.Count == 0)
            return;

        foreach (var a in rows)
        {
            if (a.ProfileId is null)
                continue;

            var mapped = GuardianEventBridge.MapGpsAlertToGuardianEventType(a.EventType);
            if (mapped is null)
                continue;

            var switches = new GuardianProfileSwitches(
                a.AlertOnUnauthorizedIgnition ?? true, a.AlertOnUnauthorizedMovement ?? true,
                a.AlertOnPowerCut ?? true, a.AlertOnGeofenceExit ?? true,
                a.AlertOnOffline ?? true, a.AlertOnTamper ?? true);
            if (!GuardianEventBridge.IsEnabledForProfile(mapped, switches))
                continue;

            var occurredAt = DateTime.SpecifyKind(a.Timestamp, DateTimeKind.Utc);
            var zone = await timeZones.GetTenantTimeZoneAsync(a.TenantId, ct);
            if (GuardianEventBridge.RequiresArmOrAfterHours(mapped) && !(a.IsArmed ?? false))
            {
                if (a.AuthorizedStartHour is null || a.AuthorizedEndHour is null)
                    continue;

                var localHour = GuardianAlertingPolicy.LocalHour(occurredAt, zone);
                if (riskScorer.IsWithinAuthorizedHours(localHour, a.AuthorizedStartHour, a.AuthorizedEndHour))
                    continue;
            }

            if (await AlreadyRecordedAsync(connection, a.TenantId, a.VehicleId, mapped, occurredAt, ct))
                continue;

            try
            {
                var tier = await entitlements.ResolveTierAsync(connection, a.TenantId, ct);
                await EvaluateAndNotifyAsync(connection, phase1Repo, deliveryDispatcher, realtime, a.TenantId, new EvaluateSecurityEventRequest(
                    a.VehicleId, mapped, a.Latitude, a.Longitude, a.Speed, a.Message,
                    OccurredAtUtc: occurredAt), zone, tier, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Guardian could not evaluate GPS alert #{AlertId} for vehicle {VehicleId}.", a.Id, a.VehicleId);
            }
        }

        await SaveStateAsync(connection, AlertWatermarkName, rows.Max(r => r.Id), ct);
    }

    private async Task ProcessProtectedVehicleMovementAsync(
        IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianDeliveryDispatcher deliveryDispatcher,
        IGuardianRealtimePublisher realtime,
        IGuardianRiskScorer riskScorer,
        ITenantTimeZoneResolver timeZones,
        IGuardianEntitlementService entitlements,
        CancellationToken ct)
    {
        var hasParkingCols = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.VehicleSecurityProfiles', 'ParkingGeofenceEnabled') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        if (hasParkingCols)
        {
            var armedAnchored = (await connection.QueryAsync<ArmedParkingRow>(new CommandDefinition("""
                SELECT TOP 100
                    vsp.TenantId, vsp.VehicleId, vsp.ParkingRadiusMeters, vsp.ArmedLatitude, vsp.ArmedLongitude,
                    vcl.Latitude, vcl.Longitude, vcl.Speed, vcl.LastUpdate
                FROM dbo.VehicleSecurityProfiles vsp
                INNER JOIN dbo.Vehicles v ON v.Id = vsp.VehicleId AND v.TenantId = vsp.TenantId AND v.IsDeleted = 0
                INNER JOIN dbo.Tenants tn ON tn.Id = vsp.TenantId AND tn.DeletedAt IS NULL
                INNER JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = vsp.VehicleId
                WHERE vsp.IsDeleted = 0
                  AND vsp.IsArmed = 1
                  AND vsp.ParkingGeofenceEnabled = 1
                  AND vsp.AlertOnGeofenceExit = 1
                  AND vsp.ArmedLatitude IS NOT NULL AND vsp.ArmedLongitude IS NOT NULL
                  AND vcl.Latitude IS NOT NULL AND vcl.Longitude IS NOT NULL
                  AND vcl.LastUpdate >= @FreshSince
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.SecurityEvents se
                      WHERE se.TenantId = vsp.TenantId AND se.VehicleId = vsp.VehicleId AND se.IsDeleted = 0
                        AND se.EventType = N'parking_geofence_exit'
                        AND se.OccurredAt >= @RecentSince)
                """,
                new { FreshSince = DateTime.UtcNow.AddMinutes(-2), RecentSince = DateTime.UtcNow.AddMinutes(-10) },
                cancellationToken: ct))).ToList();

            foreach (var p in armedAnchored)
            {
                if (!GuardianAlertingPolicy.HasExitedParkingZone(
                        p.ArmedLatitude, p.ArmedLongitude, p.ParkingRadiusMeters, p.Latitude, p.Longitude))
                    continue;

                try
                {
                    var zone = await timeZones.GetTenantTimeZoneAsync(p.TenantId, ct);
                    var tier = await entitlements.ResolveTierAsync(connection, p.TenantId, ct);
                    var dist = GuardianAlertingPolicy.DistanceMeters(p.ArmedLatitude, p.ArmedLongitude, p.Latitude, p.Longitude);
                    await EvaluateAndNotifyAsync(connection, phase1Repo, deliveryDispatcher, realtime, p.TenantId,
                        new EvaluateSecurityEventRequest(
                            p.VehicleId, GuardianEventBridge.ParkingGeofenceExit, p.Latitude, p.Longitude, p.Speed,
                            $"Vehicle moved {dist:F0}m outside armed parking zone ({p.ParkingRadiusMeters}m radius)",
                            OccurredAtUtc: DateTime.SpecifyKind(p.LastUpdate, DateTimeKind.Utc)),
                        zone, tier, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Guardian parking-zone check failed for vehicle {VehicleId}.", p.VehicleId);
                }
            }
        }

        var moving = (await connection.QueryAsync<MovingVehicleRow>(new CommandDefinition("""
            SELECT TOP 100
                vsp.TenantId, vsp.VehicleId, vsp.IsArmed, vsp.AuthorizedStartHour, vsp.AuthorizedEndHour,
                vcl.Latitude, vcl.Longitude, vcl.Speed, vcl.LastUpdate
            FROM dbo.VehicleSecurityProfiles vsp
            INNER JOIN dbo.Vehicles v ON v.Id = vsp.VehicleId AND v.TenantId = vsp.TenantId AND v.IsDeleted = 0
            INNER JOIN dbo.Tenants tn ON tn.Id = vsp.TenantId AND tn.DeletedAt IS NULL
            INNER JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = vsp.VehicleId
            WHERE vsp.IsDeleted = 0
              AND vsp.AlertOnUnauthorizedMovement = 1
              AND (vsp.IsArmed = 1 OR (vsp.AuthorizedStartHour IS NOT NULL AND vsp.AuthorizedEndHour IS NOT NULL))
              AND vcl.Speed >= @MinSpeed
              AND vcl.LastUpdate >= @FreshSince
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.SecurityEvents se
                  WHERE se.TenantId = vsp.TenantId AND se.VehicleId = vsp.VehicleId AND se.IsDeleted = 0
                    AND se.EventType IN (N'unauthorized_movement', N'night_movement')
                    AND se.OccurredAt >= @RecentSince)
            """,
            new
            {
                MinSpeed = GuardianAlertingPolicy.MovementSpeedKmh,
                FreshSince = DateTime.UtcNow.AddMinutes(-2),
                RecentSince = DateTime.UtcNow.AddMinutes(-10)
            },
            cancellationToken: ct))).ToList();

        foreach (var m in moving)
        {
            var occurredAt = DateTime.SpecifyKind(m.LastUpdate, DateTimeKind.Utc);
            var zone = await timeZones.GetTenantTimeZoneAsync(m.TenantId, ct);
            string eventType;
            if (m.IsArmed)
            {
                eventType = GuardianEventBridge.UnauthorizedMovement;
            }
            else
            {
                var hour = GuardianAlertingPolicy.LocalHour(occurredAt, zone);
                if (riskScorer.IsWithinAuthorizedHours(hour, m.AuthorizedStartHour, m.AuthorizedEndHour))
                    continue;
                eventType = GuardianEventBridge.NightMovement;
            }

            try
            {
                var tier = await entitlements.ResolveTierAsync(connection, m.TenantId, ct);
                await EvaluateAndNotifyAsync(connection, phase1Repo, deliveryDispatcher, realtime, m.TenantId, new EvaluateSecurityEventRequest(
                    m.VehicleId, eventType, m.Latitude, m.Longitude, m.Speed,
                    $"Vehicle moving at {m.Speed:F0} km/h", OccurredAtUtc: occurredAt), zone, tier, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Guardian movement check failed for vehicle {VehicleId}.", m.VehicleId);
            }
        }
    }

    private static async Task<bool> AlreadyRecordedAsync(
        IDbConnection connection, int tenantId, int vehicleId, string eventType, DateTime occurredAtUtc, CancellationToken ct)
        => await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM dbo.SecurityEvents
                WHERE TenantId = @TenantId AND VehicleId = @VehicleId
                  AND EventType = @EventType AND IsDeleted = 0
                  AND OccurredAt BETWEEN DATEADD(SECOND, -5, @OccurredAt) AND DATEADD(SECOND, 5, @OccurredAt)
            ) THEN 1 ELSE 0 END
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, EventType = eventType, OccurredAt = occurredAtUtc },
            cancellationToken: ct)) == 1;

    private static async Task EvaluateAndNotifyAsync(
        IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianDeliveryDispatcher deliveryDispatcher,
        IGuardianRealtimePublisher realtime,
        int tenantId,
        EvaluateSecurityEventRequest request,
        TimeZoneInfo tenantZone,
        GuardianPackageTier tier,
        CancellationToken ct)
    {
        var result = await phase1Repo.EvaluateAndRecordEventAsync(tenantId, request, ct);
        if (result.SecurityAlertId is not long alertId)
            return;

        var queuedCount = 0;
        if (result.AlertCreated)
        {
            queuedCount = await GuardianAlertNotifier.QueueInitialAsync(connection, tenantId, alertId, ct, tenantZone, tier);
            await realtime.PublishAsync(tenantId, "ReceiveGuardianEvent", new
            {
                type = "SecurityAlertRaised",
                alertId,
                result.VehicleId,
                result.RiskScore,
                result.RiskLevel,
                result.SecurityStatus
            }, ct);
        }
        else if (result.AlertUpdated && result.RiskScore > result.PreviousRiskScore)
        {
            queuedCount = await GuardianAlertNotifier.QueueIncrementalAsync(
                connection, tenantId, alertId, result.PreviousRiskScore, result.RiskScore, ct, tenantZone, tier);
            await realtime.PublishAsync(tenantId, "ReceiveGuardianEvent", new
            {
                type = "SecurityAlertUpgraded",
                alertId,
                result.VehicleId,
                previousRiskScore = result.PreviousRiskScore,
                result.RiskScore,
                result.RiskLevel,
                result.SecurityStatus
            }, ct);
        }

        if (queuedCount == 0)
            return;

        var claimed = (await connection.QueryAsync<QueuedGuardianDelivery>(new CommandDefinition("""
            UPDATE dbo.NotificationDeliveries WITH (UPDLOCK, READPAST)
            SET Status = N'Dispatching',
                LastAttemptAt = SYSUTCDATETIME()
            OUTPUT
                INSERTED.Id,
                INSERTED.TenantId,
                INSERTED.SecurityAlertId,
                INSERTED.TheftIncidentId,
                INSERTED.Channel,
                INSERTED.EscalationLevel,
                INSERTED.Recipient,
                INSERTED.AttemptCount,
                COALESCE(INSERTED.Message, INSERTED.ResponsePayload) AS Message,
                INSERTED.RecipientUserId
            WHERE TenantId = @TenantId
              AND SecurityAlertId = @AlertId
              AND IsDeleted = 0
              AND Status = N'Queued'
            """, new { TenantId = tenantId, AlertId = alertId }, cancellationToken: ct))).ToList();

        await DispatchClaimedAsync(connection, deliveryDispatcher, claimed, ct);
    }

    private static async Task RecordDeviceHealthSnapshotsAsync(IDbConnection connection, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.DeviceHealthHistory', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return;

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var lastRun = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT LastValue FROM dbo.GuardianMonitorState WHERE Name = @Name",
            new { Name = DeviceHealthLastRunKey }, cancellationToken: ct)) ?? 0;

        // Write snapshots every 15 minutes (900 s).
        if (nowUnix - lastRun < 900)
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.DeviceHealthHistory
                (TenantId, VehicleId, GpsDeviceId, IsOnline, GpsSignalValid, SatelliteCount,
                 GsmSignal, ExternalPowerConnected, BackupBatteryPercent, RecordedAt)
            SELECT
                v.TenantId,
                v.Id,
                v.GpsDeviceId,
                CAST(CASE WHEN gd.LastSeenAt IS NOT NULL AND gd.LastSeenAt >= DATEADD(MINUTE, -30, SYSUTCDATETIME())
                          THEN 1 ELSE 0 END AS BIT),
                CAST(ISNULL(vcl.IsGpsValid, 1) AS BIT),
                NULL,
                COALESCE(vcl.GsmSignal, gd.LastRssi),
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.DeviceTamperEvents dt
                    WHERE dt.VehicleId = v.Id AND dt.TenantId = v.TenantId AND dt.IsDeleted = 0
                      AND dt.TamperType = N'power_disconnection' AND dt.ResolvedAt IS NULL
                ) THEN 0 ELSE 1 END AS BIT),
                CAST(ROUND(COALESCE(vcl.BatteryLevel, gd.LastBatteryLevel), 0) AS INT),
                SYSUTCDATETIME()
            FROM dbo.VehicleSecurityProfiles vsp
            INNER JOIN dbo.Vehicles v ON v.Id = vsp.VehicleId AND v.TenantId = vsp.TenantId AND v.IsDeleted = 0
            LEFT JOIN dbo.GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            WHERE vsp.IsDeleted = 0 AND v.GpsDeviceId IS NOT NULL;
            """, cancellationToken: ct));

        await SaveStateAsync(connection, DeviceHealthLastRunKey, nowUnix, ct);
    }

    private static async Task PurgeExpiredDataAsync(IDbConnection connection, CancellationToken ct)
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var lastRun = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT LastValue FROM dbo.GuardianMonitorState WHERE Name = @Name",
            new { Name = RetentionLastRunKey }, cancellationToken: ct)) ?? 0;

        // Run once every 24 hours (86400 s).
        if (nowUnix - lastRun < 86400)
            return;

        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE TOP (5000) FROM dbo.SecurityEvents
            WHERE OccurredAt < @Cutoff;

            IF OBJECT_ID('dbo.DeviceHealthHistory', 'U') IS NOT NULL
                DELETE TOP (5000) FROM dbo.DeviceHealthHistory
                WHERE RecordedAt < @Cutoff;

            IF OBJECT_ID('dbo.IncidentLocations', 'U') IS NOT NULL
                DELETE TOP (5000) il
                FROM dbo.IncidentLocations il
                INNER JOIN dbo.TheftIncidents ti ON ti.Id = il.TheftIncidentId
                WHERE il.RecordedAt < @Cutoff
                  AND ti.Status IN (N'Recovered', N'Closed');
            """, new { Cutoff = cutoff }, cancellationToken: ct));

        await SaveStateAsync(connection, RetentionLastRunKey, nowUnix, ct);
    }

    private static Task SaveStateAsync(IDbConnection connection, string name, long value, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.GuardianMonitorState
            SET LastValue = @Value, UpdatedAt = SYSUTCDATETIME()
            WHERE Name = @Name;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.GuardianMonitorState (Name, LastValue) VALUES (@Name, @Value);
            """, new { Name = name, Value = value }, cancellationToken: ct));

    private static async Task AppendActiveIncidentLocationsAsync(IDbConnection connection, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.IncidentLocations
                (TenantId, TheftIncidentId, Latitude, Longitude, Speed, Heading, Ignition, RecordedAt)
            SELECT
                ti.TenantId, ti.Id, vcl.Latitude, vcl.Longitude, vcl.Speed, vcl.Heading, vcl.Ignition, vcl.LastUpdate
            FROM dbo.TheftIncidents ti
            INNER JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ti.VehicleId
            WHERE ti.IsDeleted = 0
              AND ti.Status IN (N'Open', N'Investigating', N'RecoveryInProgress')
              AND vcl.Latitude IS NOT NULL AND vcl.Longitude IS NOT NULL
              AND vcl.LastUpdate >= DATEADD(MINUTE, -2, SYSUTCDATETIME())
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.IncidentLocations il
                  WHERE il.TheftIncidentId = ti.Id AND il.RecordedAt >= vcl.LastUpdate);
            """, cancellationToken: ct));
    }

    private static async Task DispatchQueuedImmobilizationCommandsAsync(
        IDbConnection connection,
        ITraccarClient? traccar,
        IGuardianRealtimePublisher realtime,
        IGuardianInlineIngestService guardianInline,
        CancellationToken ct)
    {
        var queued = (await connection.QueryAsync<QueuedCommandRow>(new CommandDefinition("""
            SELECT TOP 10
                ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, gd.TraccarDeviceId,
                ic.RequestedAt, vcl.Speed, vcl.Ignition, vcl.LastUpdate
            FROM dbo.ImmobilizationCommands ic
            LEFT JOIN dbo.GpsDevices gd ON gd.Id = ic.GpsDeviceId AND gd.IsDeleted = 0
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ic.VehicleId
            WHERE ic.IsDeleted = 0
              AND ic.Status = N'Queued'
              AND (ic.CommandType = N'engineResume' OR (ic.VerifiedStationary = 1 AND ic.AuthorizedBy IS NOT NULL AND ic.AuthorizedBy <> ic.RequestedBy))
            ORDER BY ic.RequestedAt ASC
            """, cancellationToken: ct))).ToList();

        foreach (var cmd in queued)
        {
            if (cmd.CommandType == "engineStop")
            {
                var rejection = GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(
                    DateTime.SpecifyKind(cmd.RequestedAt, DateTimeKind.Utc),
                    cmd.LastUpdate is DateTime lu ? DateTime.SpecifyKind(lu, DateTimeKind.Utc) : null,
                    cmd.Speed,
                    DateTime.UtcNow,
                    cmd.Ignition);

                if (rejection is not null)
                {
                    var blockedStatus = rejection.StartsWith("Expired", StringComparison.Ordinal)
                        ? "Expired"
                        : "BlockedAtDispatch";
                    await SetCommandStatusAsync(connection, cmd.Id, blockedStatus, rejection, executed: false, ct);
                    await PublishCommandAsync(realtime, cmd, blockedStatus, ct);
                    continue;
                }
            }

            if (traccar is null)
                continue;

            if (cmd.TraccarDeviceId is null or <= 0)
            {
                await SetCommandStatusAsync(connection, cmd.Id, "Failed",
                    "Tracker is not linked to a Traccar device ID.", executed: false, ct);
                await PublishCommandAsync(realtime, cmd, "Failed", ct);
                continue;
            }

            // 200 = sent to the device now, 202 = device offline and Traccar queued it. Either way the device
            // has not confirmed anything yet; the ACK-timeout step and the Traccar commandResult sync take it from here.
            var send = await traccar.SendCommandDetailedAsync(cmd.TraccarDeviceId.Value, cmd.CommandType, null, ct);
            var status = send.Accepted
                ? GuardianImmobilizationPolicy.MapSendResponse(send.StatusCode)
                : GuardianImmobilizationPolicy.Failed;
            var handedToTraccar = status != GuardianImmobilizationPolicy.Failed;
            var reason = handedToTraccar
                ? null
                : (send.Error ?? (send.StatusCode is int code ? $"Traccar returned HTTP {code}." : "Traccar did not respond."));

            await SetCommandStatusAsync(connection, cmd.Id, status, reason, executed: handedToTraccar, ct, send.CommandId);
            await guardianInline.NotifyImmobilizationStateAsync(connection, cmd.TenantId, cmd.Id, status, ct);
        }
    }

    /// <summary>
    /// A command Traccar accepted but the device never answered: Sent → NoAck after 5 min, QueuedOffline → NoAck
    /// after 30 min. No automatic resend; an operator retries through a fresh, re-approved command.
    /// </summary>
    private static async Task FlagUnacknowledgedImmobilizationCommandsAsync(
        IDbConnection connection,
        IGuardianInlineIngestService guardianInline,
        CancellationToken ct)
    {
        var awaiting = (await connection.QueryAsync<AwaitingAckRow>(new CommandDefinition("""
            SELECT TOP 50 ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, ic.Status, ic.ExecutedAt
            FROM dbo.ImmobilizationCommands ic
            WHERE ic.IsDeleted = 0
              AND ic.Status IN (N'Sent', N'QueuedOffline')
              AND ic.ExecutedAt IS NOT NULL
            ORDER BY ic.ExecutedAt ASC
            """, cancellationToken: ct))).ToList();

        var utcNow = DateTime.UtcNow;
        foreach (var row in awaiting)
        {
            var sentAt = DateTime.SpecifyKind(row.ExecutedAt, DateTimeKind.Utc);
            var next = GuardianImmobilizationPolicy.EvaluateAckTimeout(row.Status, sentAt, utcNow);
            if (next is null)
                continue;

            var waitedMinutes = (int)Math.Round((utcNow - sentAt).TotalMinutes);
            var reason = $"No device acknowledgement within {waitedMinutes} minutes (status was {row.Status}).";
            var affected = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.ImmobilizationCommands
                SET Status = @Status,
                    RejectionReason = @Reason
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND Status = @PreviousStatus
                """, new { row.Id, row.TenantId, Status = next, Reason = reason, PreviousStatus = row.Status }, cancellationToken: ct));
            if (affected == 0)
                continue;

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
                VALUES (@TenantId, @VehicleId, N'ImmobilizationNoAck', N'guardian-monitor', @Details)
                """, new { row.TenantId, row.VehicleId, Details = $"Command #{row.Id} ({row.CommandType}): {reason}" }, cancellationToken: ct));

            await guardianInline.NotifyImmobilizationStateAsync(connection, row.TenantId, row.Id, next, ct);
        }
    }

    private static Task SetCommandStatusAsync(
        IDbConnection connection, long id, string status, string? reason, bool executed, CancellationToken ct,
        int? traccarCommandId = null)
        => connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.ImmobilizationCommands
            SET Status = @Status,
                RejectionReason = COALESCE(@Reason, RejectionReason),
                TraccarCommandId = COALESCE(@TraccarCommandId, TraccarCommandId),
                ExecutedAt = CASE WHEN @Executed = 1 THEN SYSUTCDATETIME() ELSE ExecutedAt END
            WHERE Id = @Id AND Status = N'Queued'
            """, new { Id = id, Status = status, Reason = reason, Executed = executed, TraccarCommandId = traccarCommandId }, cancellationToken: ct));

    private static Task PublishCommandAsync(
        IGuardianRealtimePublisher realtime, QueuedCommandRow cmd, string status, CancellationToken ct)
        => realtime.PublishAsync(cmd.TenantId, "ReceiveGuardianEvent", new
        {
            type = "ImmobilizationUpdated",
            commandId = cmd.Id,
            cmd.VehicleId,
            status
        }, ct);

    private static async Task ProcessQueuedDeliveriesAsync(
        IDbConnection connection,
        IGuardianDeliveryDispatcher dispatcher,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.NotificationDeliveries
            SET Status = N'Queued'
            WHERE IsDeleted = 0
              AND Status = N'Dispatching'
              AND (LastAttemptAt IS NULL OR LastAttemptAt < DATEADD(MINUTE, -5, SYSUTCDATETIME()));
            """, cancellationToken: ct));

        var claimed = (await connection.QueryAsync<QueuedGuardianDelivery>(new CommandDefinition("""
            WITH NextBatch AS (
                SELECT TOP (@BatchSize) Id
                FROM dbo.NotificationDeliveries WITH (UPDLOCK, READPAST)
                WHERE IsDeleted = 0
                  AND (
                        Status = N'Queued'
                        OR (Status = N'RetryPending' AND (NextRetryAt IS NULL OR NextRetryAt <= SYSUTCDATETIME()))
                      )
                ORDER BY EscalationLevel ASC, CreatedAt ASC
            )
            UPDATE d
            SET d.Status = N'Dispatching',
                d.LastAttemptAt = SYSUTCDATETIME()
            OUTPUT
                INSERTED.Id,
                INSERTED.TenantId,
                INSERTED.SecurityAlertId,
                INSERTED.TheftIncidentId,
                INSERTED.Channel,
                INSERTED.EscalationLevel,
                INSERTED.Recipient,
                INSERTED.AttemptCount,
                COALESCE(INSERTED.Message, INSERTED.ResponsePayload) AS Message,
                INSERTED.RecipientUserId
            FROM dbo.NotificationDeliveries d
            INNER JOIN NextBatch b ON b.Id = d.Id;
            """, new { BatchSize = DeliveryBatchSize }, cancellationToken: ct))).ToList();

        await DispatchClaimedAsync(connection, dispatcher, claimed, ct);
    }

    private static async Task DispatchClaimedAsync(
        IDbConnection connection,
        IGuardianDeliveryDispatcher dispatcher,
        IReadOnlyList<QueuedGuardianDelivery> claimed,
        CancellationToken ct)
    {
        foreach (var delivery in claimed)
        {
            var outcome = await dispatcher.DispatchAsync(delivery with { AttemptCount = delivery.AttemptCount + 1 }, ct);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.NotificationDeliveries
                SET Status = @Status,
                    AttemptCount = AttemptCount + 1,
                    Message = COALESCE(Message, @OriginalMessage),
                    ProviderReference = COALESCE(@ProviderRef, ProviderReference),
                    ResponsePayload = @Response,
                    LastAttemptAt = SYSUTCDATETIME(),
                    NextRetryAt = @NextRetryAt
                WHERE Id = @Id AND TenantId = @TenantId
                """,
                new
                {
                    delivery.Id,
                    delivery.TenantId,
                    Status = outcome.FinalStatus,
                    OriginalMessage = delivery.Message,
                    ProviderRef = outcome.ProviderReference,
                    Response = outcome.ResponsePayload,
                    NextRetryAt = outcome.NextRetryAtUtc
                },
                cancellationToken: ct));
        }
    }

    private sealed record AutoArmRow(
        int TenantId, int VehicleId, bool IsArmed, string ArmMode,
        int? AuthorizedStartHour, int? AuthorizedEndHour,
        bool? Ignition, decimal? Speed, double? Latitude, double? Longitude, DateTime? LastUpdate,
        bool IsInsideGeofence);

    private sealed record GpsAlertRow(
        long Id, int TenantId, int VehicleId, string EventType,
        double Latitude, double Longitude, decimal Speed, string Message, DateTime Timestamp,
        int? ProfileId, bool? IsArmed, int? AuthorizedStartHour, int? AuthorizedEndHour,
        bool? AlertOnUnauthorizedIgnition, bool? AlertOnUnauthorizedMovement, bool? AlertOnPowerCut,
        bool? AlertOnGeofenceExit, bool? AlertOnOffline, bool? AlertOnTamper);

    private sealed record ArmedParkingRow(
        int TenantId, int VehicleId, int ParkingRadiusMeters, double ArmedLatitude, double ArmedLongitude,
        double Latitude, double Longitude, decimal? Speed, DateTime LastUpdate);

    private sealed record MovingVehicleRow(
        int TenantId, int VehicleId, bool IsArmed, int? AuthorizedStartHour, int? AuthorizedEndHour,
        double Latitude, double Longitude, decimal? Speed, DateTime LastUpdate);

    private sealed record QueuedCommandRow(
        long Id, int TenantId, int VehicleId, string CommandType, int? TraccarDeviceId,
        DateTime RequestedAt, decimal? Speed, bool? Ignition, DateTime? LastUpdate);

    private sealed record AwaitingAckRow(
        long Id, int TenantId, int VehicleId, string CommandType, string Status, DateTime ExecutedAt);
}
