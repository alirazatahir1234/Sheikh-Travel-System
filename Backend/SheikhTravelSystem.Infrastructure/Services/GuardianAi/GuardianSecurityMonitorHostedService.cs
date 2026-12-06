using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Live Guardian AI background worker (every 30 s):
/// 1) Mirrors GpsAlertEvents for protected vehicles into Guardian security events, by alert id
///    (persisted watermark, so delayed GPS uploads and restarts lose nothing), and queues owner
///    notifications for every alert raised.
/// 2) Raises movement events for armed vehicles (and out-of-hours movement) from live positions.
/// 3) Escalates unanswered critical alerts to emergency contacts + SOC after 5 minutes.
/// 4) Appends IncidentLocations for active TheftIncidents.
/// 5) Sends queued immobilization commands only after re-verifying the vehicle is stationary.
/// 6) Dispatches Queued/RetryPending NotificationDeliveries.
/// Each step runs on its own, so one failing step does not stop the others.
/// </summary>
public sealed class GuardianSecurityMonitorHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<GuardianSecurityMonitorHostedService> logger) : BackgroundService
{
    private const string AlertWatermarkName = "GpsAlertEvents.LastId";
    private const int AlertBatchSize = 200;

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
        var traccar = sp.GetService<ITraccarClient>();

        using var connection = dbFactory.CreateConnection();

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

        await RunStepAsync("alert mirroring",
            () => ProcessProtectedVehicleAlertsAsync(connection, phase1Repo, realtime, ct), ct);
        await RunStepAsync("movement detection",
            () => ProcessProtectedVehicleMovementAsync(connection, phase1Repo, realtime, riskScorer, timeZones, ct), ct);
        await RunStepAsync("unanswered-alert escalation",
            () => GuardianAlertNotifier.QueueUnansweredEscalationsAsync(connection, DateTime.UtcNow, ct), ct);
        await RunStepAsync("incident location trail",
            () => AppendActiveIncidentLocationsAsync(connection, ct), ct);
        await RunStepAsync("immobilization dispatch",
            () => DispatchQueuedImmobilizationCommandsAsync(connection, traccar, realtime, ct), ct);
        await RunStepAsync("notification dispatch",
            () => ProcessQueuedDeliveriesAsync(connection, deliveryDispatcher, ct), ct);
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

    private async Task ProcessProtectedVehicleAlertsAsync(
        System.Data.IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianRealtimePublisher realtime,
        CancellationToken ct)
    {
        var lastId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition("""
            SELECT LastValue FROM dbo.GuardianMonitorState WHERE Name = @Name
            """, new { Name = AlertWatermarkName }, cancellationToken: ct));

        if (lastId is null)
        {
            // First run: start from now instead of replaying the whole alert history.
            var maxId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
                "SELECT MAX(CAST(Id AS BIGINT)) FROM dbo.GpsAlertEvents", cancellationToken: ct)) ?? 0;
            await SaveWatermarkAsync(connection, maxId, ct);
            return;
        }

        var rows = (await connection.QueryAsync<GpsAlertRow>(new CommandDefinition("""
            SELECT TOP (@Batch)
                CAST(ga.Id AS BIGINT) AS Id, v.TenantId, ga.VehicleId, ga.EventType,
                ga.Latitude, ga.Longitude, ga.Speed, ga.Message, ga.Timestamp,
                vsp.Id AS ProfileId,
                vsp.AlertOnUnauthorizedIgnition, vsp.AlertOnUnauthorizedMovement, vsp.AlertOnPowerCut,
                vsp.AlertOnGeofenceExit, vsp.AlertOnOffline, vsp.AlertOnTamper
            FROM dbo.GpsAlertEvents ga
            INNER JOIN dbo.Vehicles v ON v.Id = ga.VehicleId
            LEFT JOIN dbo.VehicleSecurityProfiles vsp
                ON vsp.VehicleId = ga.VehicleId AND vsp.TenantId = v.TenantId
               AND vsp.IsDeleted = 0 AND vsp.IsArmed = 1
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
                continue; // vehicle not armed / not protected

            var mapped = GuardianEventBridge.MapGpsAlertToGuardianEventType(a.EventType);
            if (mapped is null)
                continue;

            var switches = new GuardianProfileSwitches(
                a.AlertOnUnauthorizedIgnition ?? true, a.AlertOnUnauthorizedMovement ?? true,
                a.AlertOnPowerCut ?? true, a.AlertOnGeofenceExit ?? true,
                a.AlertOnOffline ?? true, a.AlertOnTamper ?? true);
            if (!GuardianEventBridge.IsEnabledForProfile(mapped, switches))
                continue;

            try
            {
                await EvaluateAndNotifyAsync(connection, phase1Repo, realtime, a.TenantId, new EvaluateSecurityEventRequest(
                    a.VehicleId, mapped, a.Latitude, a.Longitude, a.Speed, a.Message,
                    OccurredAtUtc: DateTime.SpecifyKind(a.Timestamp, DateTimeKind.Utc)), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad row must not block the queue; it is logged and skipped.
                logger.LogWarning(ex, "Guardian could not evaluate GPS alert #{AlertId} for vehicle {VehicleId}.", a.Id, a.VehicleId);
            }
        }

        await SaveWatermarkAsync(connection, rows.Max(r => r.Id), ct);
    }

    private async Task ProcessProtectedVehicleMovementAsync(
        System.Data.IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianRealtimePublisher realtime,
        IGuardianRiskScorer riskScorer,
        ITenantTimeZoneResolver timeZones,
        CancellationToken ct)
    {
        // Traccar's deviceMoving is not stored as a GPS alert, so movement comes from live positions:
        // an armed vehicle moving, or any protected vehicle moving outside its authorized hours.
        var moving = (await connection.QueryAsync<MovingVehicleRow>(new CommandDefinition("""
            SELECT TOP 100
                vsp.TenantId, vsp.VehicleId, vsp.IsArmed, vsp.AuthorizedStartHour, vsp.AuthorizedEndHour,
                vcl.Latitude, vcl.Longitude, vcl.Speed, vcl.LastUpdate
            FROM dbo.VehicleSecurityProfiles vsp
            INNER JOIN dbo.Vehicles v ON v.Id = vsp.VehicleId AND v.TenantId = vsp.TenantId AND v.IsDeleted = 0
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
            string eventType;
            if (m.IsArmed)
            {
                eventType = GuardianEventBridge.UnauthorizedMovement;
            }
            else
            {
                var zone = await timeZones.GetTenantTimeZoneAsync(m.TenantId, ct);
                var hour = GuardianAlertingPolicy.LocalHour(occurredAt, zone);
                if (riskScorer.IsWithinAuthorizedHours(hour, m.AuthorizedStartHour, m.AuthorizedEndHour))
                    continue;
                eventType = GuardianEventBridge.NightMovement;
            }

            try
            {
                await EvaluateAndNotifyAsync(connection, phase1Repo, realtime, m.TenantId, new EvaluateSecurityEventRequest(
                    m.VehicleId, eventType, m.Latitude, m.Longitude, m.Speed,
                    $"Vehicle moving at {m.Speed:F0} km/h", OccurredAtUtc: occurredAt), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Guardian movement check failed for vehicle {VehicleId}.", m.VehicleId);
            }
        }
    }

    private static async Task EvaluateAndNotifyAsync(
        System.Data.IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianRealtimePublisher realtime,
        int tenantId,
        EvaluateSecurityEventRequest request,
        CancellationToken ct)
    {
        var result = await phase1Repo.EvaluateAndRecordEventAsync(tenantId, request, ct);
        if (!result.AlertCreated || result.SecurityAlertId is not long alertId)
            return;

        await GuardianAlertNotifier.QueueInitialAsync(connection, tenantId, alertId, ct);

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

    private static Task SaveWatermarkAsync(System.Data.IDbConnection connection, long value, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.GuardianMonitorState
            SET LastValue = @Value, UpdatedAt = SYSUTCDATETIME()
            WHERE Name = @Name;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.GuardianMonitorState (Name, LastValue) VALUES (@Name, @Value);
            """, new { Name = AlertWatermarkName, Value = value }, cancellationToken: ct));

    private static async Task AppendActiveIncidentLocationsAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        // Only append a point when the position is newer than the last recorded one (no duplicates every cycle).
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
        System.Data.IDbConnection connection,
        ITraccarClient? traccar,
        IGuardianRealtimePublisher realtime,
        CancellationToken ct)
    {
        var queued = (await connection.QueryAsync<QueuedCommandRow>(new CommandDefinition("""
            SELECT TOP 10
                ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, gd.TraccarDeviceId,
                ic.RequestedAt, vcl.Speed, vcl.LastUpdate
            FROM dbo.ImmobilizationCommands ic
            LEFT JOIN dbo.GpsDevices gd ON gd.Id = ic.GpsDeviceId AND gd.IsDeleted = 0
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ic.VehicleId
            WHERE ic.IsDeleted = 0
              AND ic.Status = N'Queued'
              AND (ic.CommandType = N'engineResume' OR ic.VerifiedStationary = 1)
            ORDER BY ic.RequestedAt ASC
            """, cancellationToken: ct))).ToList();

        foreach (var cmd in queued)
        {
            // Never cut an engine on a stale check: re-verify stationary right before sending,
            // and expire stops that sat in the queue (e.g. while Traccar was unavailable).
            if (cmd.CommandType == "engineStop")
            {
                var rejection = GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(
                    DateTime.SpecifyKind(cmd.RequestedAt, DateTimeKind.Utc),
                    cmd.LastUpdate is DateTime lu ? DateTime.SpecifyKind(lu, DateTimeKind.Utc) : null,
                    cmd.Speed,
                    DateTime.UtcNow);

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
                continue; // stays Queued; an engine stop will expire after 2 minutes

            if (cmd.TraccarDeviceId is null or <= 0)
            {
                await SetCommandStatusAsync(connection, cmd.Id, "Failed",
                    "Tracker is not linked to a Traccar device ID.", executed: false, ct);
                await PublishCommandAsync(realtime, cmd, "Failed", ct);
                continue;
            }

            var sent = await traccar.SendCommandAsync(cmd.TraccarDeviceId.Value, cmd.CommandType, null, ct);
            var status = sent ? "Sent" : "Failed";
            await SetCommandStatusAsync(connection, cmd.Id, status, null, executed: true, ct);
            await PublishCommandAsync(realtime, cmd, status, ct);
        }
    }

    private static Task SetCommandStatusAsync(
        System.Data.IDbConnection connection, long id, string status, string? reason, bool executed, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.ImmobilizationCommands
            SET Status = @Status,
                RejectionReason = COALESCE(@Reason, RejectionReason),
                ExecutedAt = CASE WHEN @Executed = 1 THEN SYSUTCDATETIME() ELSE ExecutedAt END
            WHERE Id = @Id AND Status = N'Queued'
            """, new { Id = id, Status = status, Reason = reason, Executed = executed }, cancellationToken: ct));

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
        System.Data.IDbConnection connection,
        IGuardianDeliveryDispatcher dispatcher,
        CancellationToken ct)
    {
        // Message holds the alert text; ResponsePayload only the provider's reply.
        // (Rows queued before Message existed fall back to ResponsePayload.)
        var pending = (await connection.QueryAsync<QueuedGuardianDelivery>(new CommandDefinition("""
            SELECT TOP 25
                Id, TenantId, SecurityAlertId, TheftIncidentId, Channel, EscalationLevel,
                Recipient, AttemptCount, COALESCE(Message, ResponsePayload) AS Message, RecipientUserId
            FROM dbo.NotificationDeliveries
            WHERE IsDeleted = 0
              AND (
                    Status = N'Queued'
                    OR (Status = N'RetryPending' AND (NextRetryAt IS NULL OR NextRetryAt <= SYSUTCDATETIME()))
                  )
            ORDER BY EscalationLevel ASC, CreatedAt ASC
            """, cancellationToken: ct))).ToList();

        foreach (var delivery in pending)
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
                WHERE Id = @Id
                """,
                new
                {
                    delivery.Id,
                    Status = outcome.FinalStatus,
                    OriginalMessage = delivery.Message,
                    ProviderRef = outcome.ProviderReference,
                    Response = outcome.ResponsePayload,
                    NextRetryAt = outcome.NextRetryAtUtc
                },
                cancellationToken: ct));
        }
    }

    private sealed record GpsAlertRow(
        long Id, int TenantId, int VehicleId, string EventType,
        double Latitude, double Longitude, decimal Speed, string Message, DateTime Timestamp,
        int? ProfileId,
        bool? AlertOnUnauthorizedIgnition, bool? AlertOnUnauthorizedMovement, bool? AlertOnPowerCut,
        bool? AlertOnGeofenceExit, bool? AlertOnOffline, bool? AlertOnTamper);

    private sealed record MovingVehicleRow(
        int TenantId, int VehicleId, bool IsArmed, int? AuthorizedStartHour, int? AuthorizedEndHour,
        double Latitude, double Longitude, decimal? Speed, DateTime LastUpdate);

    private sealed record QueuedCommandRow(
        long Id, int TenantId, int VehicleId, string CommandType, int? TraccarDeviceId,
        DateTime RequestedAt, decimal? Speed, DateTime? LastUpdate);
}
