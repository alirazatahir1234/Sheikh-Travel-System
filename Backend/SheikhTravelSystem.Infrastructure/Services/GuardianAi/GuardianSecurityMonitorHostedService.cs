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
/// Live Guardian AI background worker:
/// 1) Mirrors armed-vehicle GpsAlertEvents into Guardian SecurityEvents &amp; Risk Scoring.
/// 2) Appends IncidentLocations for active TheftIncidents.
/// 3) Dispatches verified stationary ImmobilizationCommands to Traccar.
/// 4) Dispatches Queued/RetryPending NotificationDeliveries through real SMS, WhatsApp, Push, Voice, and SignalR providers.
/// </summary>
public sealed class GuardianSecurityMonitorHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<GuardianSecurityMonitorHostedService> logger) : BackgroundService
{
    private DateTime _lastAlertScanUtc = DateTime.UtcNow.AddMinutes(-2);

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
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        var phase1Repo = scope.ServiceProvider.GetRequiredService<IGuardianSecurityRepository>();
        var deliveryDispatcher = scope.ServiceProvider.GetRequiredService<IGuardianDeliveryDispatcher>();
        var realtime = scope.ServiceProvider.GetRequiredService<IGuardianRealtimePublisher>();
        var traccar = scope.ServiceProvider.GetService<ITraccarClient>();

        using var connection = dbFactory.CreateConnection();

        var ready = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL
                         AND OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NOT NULL
                         AND OBJECT_ID('dbo.TheftIncidents', 'U') IS NOT NULL
                         AND OBJECT_ID('dbo.NotificationDeliveries', 'U') IS NOT NULL
                THEN 1 ELSE 0 END
            """, cancellationToken: ct)) == 1;
        if (!ready)
            return;

        await ProcessArmedVehicleAlertsAsync(connection, phase1Repo, realtime, ct);
        await AppendActiveIncidentLocationsAsync(connection, ct);
        await DispatchQueuedImmobilizationCommandsAsync(connection, traccar, realtime, ct);
        await ProcessQueuedDeliveriesAsync(connection, deliveryDispatcher, ct);
    }

    private async Task ProcessArmedVehicleAlertsAsync(
        System.Data.IDbConnection connection,
        IGuardianSecurityRepository phase1Repo,
        IGuardianRealtimePublisher realtime,
        CancellationToken ct)
    {
        var since = _lastAlertScanUtc;
        _lastAlertScanUtc = DateTime.UtcNow;

        var alerts = (await connection.QueryAsync<GpsAlertRow>(new CommandDefinition("""
            SELECT TOP 50
                ga.Id, v.TenantId, ga.VehicleId, ga.EventType,
                ga.Latitude, ga.Longitude, ga.Speed, ga.Message, ga.Timestamp
            FROM dbo.GpsAlertEvents ga
            INNER JOIN dbo.Vehicles v ON v.Id = ga.VehicleId AND v.IsDeleted = 0
            INNER JOIN dbo.VehicleSecurityProfiles vsp
                ON vsp.VehicleId = ga.VehicleId AND vsp.IsDeleted = 0 AND vsp.IsArmed = 1
            WHERE ga.IsDeleted = 0
              AND ga.Timestamp > @Since
            ORDER BY ga.Timestamp ASC
            """, new { Since = since }, cancellationToken: ct))).ToList();

        foreach (var a in alerts)
        {
            var mapped = GuardianEventBridge.MapGpsAlertToGuardianEventType(a.EventType);
            if (mapped is null)
                continue;

            var result = await phase1Repo.EvaluateAndRecordEventAsync(a.TenantId, new EvaluateSecurityEventRequest(
                a.VehicleId, mapped, a.Latitude, a.Longitude, a.Speed, a.Message, OccurredAtUtc: a.Timestamp), ct);

            if (result.AlertCreated)
            {
                await realtime.PublishAsync(a.TenantId, "ReceiveGuardianEvent", new
                {
                    type = "SecurityAlertRaised",
                    result.VehicleId,
                    result.RiskScore,
                    result.RiskLevel,
                    result.SecurityStatus
                }, ct);
            }
        }
    }

    private static async Task AppendActiveIncidentLocationsAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.IncidentLocations
                (TenantId, TheftIncidentId, Latitude, Longitude, Speed, Heading, Ignition, RecordedAt)
            SELECT
                ti.TenantId, ti.Id, vcl.Latitude, vcl.Longitude, vcl.Speed, vcl.Heading, vcl.Ignition, SYSUTCDATETIME()
            FROM dbo.TheftIncidents ti
            INNER JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ti.VehicleId
            WHERE ti.IsDeleted = 0
              AND ti.Status IN (N'Open', N'Investigating', N'RecoveryInProgress')
              AND vcl.Latitude IS NOT NULL AND vcl.Longitude IS NOT NULL
              AND vcl.LastUpdate >= DATEADD(MINUTE, -2, SYSUTCDATETIME());
            """, cancellationToken: ct));
    }

    private static async Task DispatchQueuedImmobilizationCommandsAsync(
        System.Data.IDbConnection connection,
        ITraccarClient? traccar,
        IGuardianRealtimePublisher realtime,
        CancellationToken ct)
    {
        if (traccar is null)
            return;

        var queued = (await connection.QueryAsync<QueuedCommandRow>(new CommandDefinition("""
            SELECT TOP 10
                ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, gd.TraccarDeviceId
            FROM dbo.ImmobilizationCommands ic
            LEFT JOIN dbo.GpsDevices gd ON gd.Id = ic.GpsDeviceId AND gd.IsDeleted = 0
            WHERE ic.IsDeleted = 0
              AND ic.Status = N'Queued'
              AND (ic.CommandType = N'engineResume' OR ic.VerifiedStationary = 1)
            ORDER BY ic.RequestedAt ASC
            """, cancellationToken: ct))).ToList();

        foreach (var cmd in queued)
        {
            if (cmd.TraccarDeviceId is null or <= 0)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.ImmobilizationCommands
                    SET Status = N'Failed', RejectionReason = N'Tracker is not linked to a Traccar device ID.'
                    WHERE Id = @Id
                    """, new { cmd.Id }, cancellationToken: ct));
                continue;
            }

            var sent = await traccar.SendCommandAsync(cmd.TraccarDeviceId.Value, cmd.CommandType, null, ct);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.ImmobilizationCommands
                SET Status = @Status, ExecutedAt = SYSUTCDATETIME()
                WHERE Id = @Id
                """, new { cmd.Id, Status = sent ? "Sent" : "Failed" }, cancellationToken: ct));

            await realtime.PublishAsync(cmd.TenantId, "ReceiveGuardianEvent", new
            {
                type = "ImmobilizationUpdated",
                commandId = cmd.Id,
                cmd.VehicleId,
                status = sent ? "Sent" : "Failed"
            }, ct);
        }
    }

    private static async Task ProcessQueuedDeliveriesAsync(
        System.Data.IDbConnection connection,
        IGuardianDeliveryDispatcher dispatcher,
        CancellationToken ct)
    {
        var pending = (await connection.QueryAsync<QueuedGuardianDelivery>(new CommandDefinition("""
            SELECT TOP 25
                Id, TenantId, SecurityAlertId, TheftIncidentId, Channel, EscalationLevel,
                Recipient, AttemptCount, ResponsePayload AS Message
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
            var outcome = await dispatcher.DispatchAsync(delivery, ct);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.NotificationDeliveries
                SET Status = @Status,
                    AttemptCount = AttemptCount + 1,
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
                    ProviderRef = outcome.ProviderReference,
                    Response = outcome.ResponsePayload,
                    NextRetryAt = outcome.NextRetryAtUtc
                },
                cancellationToken: ct));
        }
    }

    private sealed record GpsAlertRow(
        int Id, int TenantId, int VehicleId, string EventType,
        double Latitude, double Longitude, decimal Speed, string Message, DateTime Timestamp);

    private sealed record QueuedCommandRow(
        long Id, int TenantId, int VehicleId, string CommandType, int? TraccarDeviceId);
}
