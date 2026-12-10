using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Evaluates Guardian security events inline during GPS position ingestion and dispatches
/// owner notifications immediately (sub-second instead of waiting for the 30 s safety-net poller).
/// Handles alert events, unauthorized movement, automatic armed parking-radius exit,
/// telemetry spoofing/impossible-speed anomalies, and communication/power-restored notices.
/// Never throws back into GPS ingestion; any transient failure is picked up by the watermarked poller.
/// </summary>
public interface IGuardianInlineIngestService
{
    Task EvaluateGpsAlertAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        string gpsEventType,
        double latitude,
        double longitude,
        decimal speed,
        string message,
        DateTime occurredAtUtc,
        CancellationToken ct = default);

    Task EvaluateMovementAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        double latitude,
        double longitude,
        decimal speed,
        DateTime occurredAtUtc,
        CancellationToken ct = default);

    Task EvaluateTelemetryAnomalyAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        double? previousLat,
        double? previousLon,
        DateTime? previousTimestampUtc,
        double currentLat,
        double currentLon,
        DateTime currentTimestampUtc,
        bool isGpsValid,
        CancellationToken ct = default);

    Task EvaluateRestorationAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        bool communicationRestored,
        bool hasPowerCutAlarm,
        DateTime occurredAtUtc,
        CancellationToken ct = default);

    /// <summary>
    /// An immobilization command changed state after dispatch (Sent, QueuedOffline, Executed, DeviceRejected,
    /// Confirmed, NoAck, Failed): publish it to the tenant's Guardian SignalR group and push it to the
    /// requester and approver. Never throws.
    /// </summary>
    Task NotifyImmobilizationStateAsync(
        IDbConnection connection,
        int tenantId,
        long commandId,
        string status,
        CancellationToken ct = default);

    /// <summary>
    /// A position carried the tracker's relay state (<c>blocked</c>). If the vehicle's latest command still
    /// awaits the device and the state matches its direction, the command becomes Confirmed. Never throws.
    /// </summary>
    Task ConfirmImmobilizationFromPositionAsync(
        IDbConnection connection,
        int vehicleId,
        bool blocked,
        DateTime positionTimeUtc,
        CancellationToken ct = default);
}

public sealed class GuardianInlineIngestService(
    IGuardianSecurityRepository securityRepo,
    IGuardianDeliveryDispatcher deliveryDispatcher,
    IGuardianRealtimePublisher realtime,
    IGuardianRiskScorer riskScorer,
    IGuardianAnomalyDetector anomalyDetector,
    IGuardianEntitlementService entitlements,
    ITenantTimeZoneResolver timeZones,
    IAssignmentRepository assignments,
    ILogger<GuardianInlineIngestService> logger) : IGuardianInlineIngestService
{
    public async Task EvaluateGpsAlertAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        string gpsEventType,
        double latitude,
        double longitude,
        decimal speed,
        string message,
        DateTime occurredAtUtc,
        CancellationToken ct = default)
    {
        var mapped = GuardianEventBridge.MapGpsAlertToGuardianEventType(gpsEventType);
        if (mapped is null)
            return;

        try
        {
            var profile = await LoadProfileAsync(connection, tenantId, vehicleId, ct);
            if (profile is null)
                return;

            var utcOccurred = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);

            // Ignition OFF never raises an alert — it only starts the auto-arm countdown when the
            // vehicle is in Automatic mode and the tenant feature flag is on.
            if (string.Equals(mapped, GuardianEventBridge.IgnitionOff, StringComparison.Ordinal))
            {
                if (string.Equals(profile.ArmingMode, GuardianArmingModes.Automatic, StringComparison.Ordinal)
                    && !profile.IsArmed)
                {
                    var tenantAutoArm = await IsTenantAutoArmEnabledAsync(connection, tenantId, ct);
                    if (tenantAutoArm)
                    {
                        var delayMinutes = Math.Max(1, profile.AutoArmDelayMinutes);
                        var scheduleAt = utcOccurred.AddMinutes(delayMinutes);
                        await securityRepo.ScheduleAutoArmAsync(tenantId, vehicleId, scheduleAt, ct);
                        await securityRepo.WriteAuditAsync(
                            tenantId, vehicleId, null, null,
                            "AutoArmScheduled", "guardian:auto-arm",
                            $"Ignition off; auto-arm in {delayMinutes} min at {scheduleAt:u}.", ct);
                    }
                }
                return;
            }

            // Ignition ON on an Automatic-mode vehicle: look for an authorised driver and
            // auto-disarm instead of alerting. Theft attempts without an authorised driver
            // fall through to the existing alert path unchanged.
            if (string.Equals(mapped, GuardianEventBridge.UnauthorizedIgnition, StringComparison.Ordinal)
                && string.Equals(profile.ArmingMode, GuardianArmingModes.Automatic, StringComparison.Ordinal))
            {
                var authorizedDriverId = await assignments.GetActiveDriverIdForVehicleAsync(tenantId, vehicleId, ct);
                if (authorizedDriverId.HasValue)
                {
                    var changed = await securityRepo.RecordAuthorizedIgnitionAsync(
                        tenantId, vehicleId, authorizedDriverId.Value, utcOccurred, ct);
                    if (changed)
                    {
                        await realtime.PublishAsync(tenantId, "ReceiveGuardianEvent", new
                        {
                            type = "VehicleAutoDisarmed",
                            vehicleId,
                            driverId = authorizedDriverId.Value,
                            at = utcOccurred
                        }, ct);
                    }
                    return;
                }
            }
            else if (string.Equals(mapped, GuardianEventBridge.UnauthorizedIgnition, StringComparison.Ordinal)
                     && profile.IsArmed
                     && profile.AutoArmAt is not null)
            {
                // Vehicle woke up before the worker could finish the countdown — clear it.
                await securityRepo.CancelAutoArmAsync(tenantId, vehicleId, ct);
            }

            var switches = new GuardianProfileSwitches(
                profile.AlertOnUnauthorizedIgnition,
                profile.AlertOnUnauthorizedMovement,
                profile.AlertOnPowerCut,
                profile.AlertOnGeofenceExit,
                profile.AlertOnOffline,
                profile.AlertOnTamper);

            if (!GuardianEventBridge.IsEnabledForProfile(mapped, switches))
                return;

            var zone = await timeZones.GetTenantTimeZoneAsync(tenantId, ct);
            if (GuardianEventBridge.RequiresArmOrAfterHours(mapped) && !profile.IsArmed)
            {
                if (profile.AuthorizedStartHour is null || profile.AuthorizedEndHour is null)
                    return;

                var localHour = GuardianAlertingPolicy.LocalHour(utcOccurred, zone);
                if (riskScorer.IsWithinAuthorizedHours(localHour, profile.AuthorizedStartHour, profile.AuthorizedEndHour))
                    return;
            }

            if (await AlreadyRecordedAsync(connection, tenantId, vehicleId, mapped, utcOccurred, ct))
                return;

            await EvaluateQueueAndDispatchAsync(
                connection,
                tenantId,
                new EvaluateSecurityEventRequest(vehicleId, mapped, latitude, longitude, speed, message, OccurredAtUtc: utcOccurred),
                zone,
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Inline Guardian alert evaluation failed for vehicle {VehicleId} ({EventType}); safety-net poller will retry.",
                vehicleId, gpsEventType);
        }
    }

    public async Task EvaluateMovementAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        double latitude,
        double longitude,
        decimal speed,
        DateTime occurredAtUtc,
        CancellationToken ct = default)
    {
        try
        {
            var profile = await LoadProfileAsync(connection, tenantId, vehicleId, ct);
            if (profile is null)
                return;

            var utcOccurred = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);
            var zone = await timeZones.GetTenantTimeZoneAsync(tenantId, ct);

            // Automatic armed parking-radius exit (fires even on slow tow/push below MovementSpeedKmh).
            if (profile.IsArmed
                && profile.ParkingGeofenceEnabled
                && profile.AlertOnGeofenceExit
                && GuardianAlertingPolicy.HasExitedParkingZone(
                    profile.ArmedLatitude, profile.ArmedLongitude, profile.ParkingRadiusMeters, latitude, longitude))
            {
                var recentParkingExit = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT CASE WHEN EXISTS (
                        SELECT 1 FROM dbo.SecurityEvents
                        WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
                          AND EventType = N'parking_geofence_exit'
                          AND OccurredAt >= @RecentSince
                    ) THEN 1 ELSE 0 END
                    """,
                    new { TenantId = tenantId, VehicleId = vehicleId, RecentSince = utcOccurred.AddMinutes(-10) },
                    cancellationToken: ct)) == 1;

                if (!recentParkingExit)
                {
                    var distMeters = GuardianAlertingPolicy.DistanceMeters(
                        profile.ArmedLatitude!.Value, profile.ArmedLongitude!.Value, latitude, longitude);
                    await EvaluateQueueAndDispatchAsync(
                        connection,
                        tenantId,
                        new EvaluateSecurityEventRequest(
                            vehicleId,
                            GuardianEventBridge.ParkingGeofenceExit,
                            latitude,
                            longitude,
                            speed,
                            $"Vehicle moved {distMeters:F0}m outside armed parking zone ({profile.ParkingRadiusMeters}m radius)",
                            OccurredAtUtc: utcOccurred),
                        zone,
                        ct);
                }
            }

            if (speed < GuardianAlertingPolicy.MovementSpeedKmh || !profile.AlertOnUnauthorizedMovement)
                return;

            string eventType;
            if (profile.IsArmed)
            {
                eventType = GuardianEventBridge.UnauthorizedMovement;
            }
            else if (profile.AuthorizedStartHour is not null && profile.AuthorizedEndHour is not null)
            {
                var hour = GuardianAlertingPolicy.LocalHour(utcOccurred, zone);
                if (riskScorer.IsWithinAuthorizedHours(hour, profile.AuthorizedStartHour, profile.AuthorizedEndHour))
                    return;
                eventType = GuardianEventBridge.NightMovement;
            }
            else
            {
                return;
            }

            var recentMovement = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.SecurityEvents
                    WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
                      AND EventType IN (N'unauthorized_movement', N'night_movement')
                      AND OccurredAt >= @RecentSince
                ) THEN 1 ELSE 0 END
                """,
                new { TenantId = tenantId, VehicleId = vehicleId, RecentSince = utcOccurred.AddMinutes(-10) },
                cancellationToken: ct)) == 1;

            if (recentMovement)
                return;

            await EvaluateQueueAndDispatchAsync(
                connection,
                tenantId,
                new EvaluateSecurityEventRequest(
                    vehicleId,
                    eventType,
                    latitude,
                    longitude,
                    speed,
                    $"Vehicle moving at {speed:F0} km/h",
                    OccurredAtUtc: utcOccurred),
                zone,
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Inline Guardian movement/parking evaluation failed for vehicle {VehicleId}; safety-net poller will retry.",
                vehicleId);
        }
    }

    public async Task EvaluateTelemetryAnomalyAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        double? previousLat,
        double? previousLon,
        DateTime? previousTimestampUtc,
        double currentLat,
        double currentLon,
        DateTime currentTimestampUtc,
        bool isGpsValid,
        CancellationToken ct = default)
    {
        if (previousLat is null || previousLon is null || previousTimestampUtc is null)
            return;
        if ((previousLat == 0 && previousLon == 0) || (currentLat == 0 && currentLon == 0))
            return;

        try
        {
            var profile = await LoadProfileAsync(connection, tenantId, vehicleId, ct);
            if (profile is null)
                return;

            var assessment = anomalyDetector.EvaluateTelemetry(new GpsAnomalyCheckRequest(
                vehicleId,
                previousLat.Value,
                previousLon.Value,
                DateTime.SpecifyKind(previousTimestampUtc.Value, DateTimeKind.Utc),
                currentLat,
                currentLon,
                DateTime.SpecifyKind(currentTimestampUtc, DateTimeKind.Utc),
                isGpsValid));

            if (!assessment.IsAnomaly)
                return;

            var eventType = assessment.AnomalyType == "ProlongedSignalLoss"
                ? GuardianEventBridge.GpsSignalLoss
                : "gps_spoofing_anomaly";

            var recentAnomaly = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.SecurityEvents
                    WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
                      AND EventType = @EventType
                      AND OccurredAt >= @RecentSince
                ) THEN 1 ELSE 0 END
                """,
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    EventType = eventType,
                    RecentSince = currentTimestampUtc.AddMinutes(-10)
                },
                cancellationToken: ct)) == 1;

            if (recentAnomaly)
                return;

            var zone = await timeZones.GetTenantTimeZoneAsync(tenantId, ct);
            await EvaluateQueueAndDispatchAsync(
                connection,
                tenantId,
                new EvaluateSecurityEventRequest(
                    vehicleId,
                    eventType,
                    currentLat,
                    currentLon,
                    (decimal)assessment.ImpliedSpeedKmh,
                    assessment.Summary,
                    OccurredAtUtc: DateTime.SpecifyKind(currentTimestampUtc, DateTimeKind.Utc)),
                zone,
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Inline Guardian anomaly evaluation failed for vehicle {VehicleId}.", vehicleId);
        }
    }

    public async Task EvaluateRestorationAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        bool communicationRestored,
        bool hasPowerCutAlarm,
        DateTime occurredAtUtc,
        CancellationToken ct = default)
    {
        try
        {
            var profile = await LoadProfileAsync(connection, tenantId, vehicleId, ct);
            if (profile is null)
                return;

            var hasTamperTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT CASE WHEN OBJECT_ID('dbo.DeviceTamperEvents', 'U') IS NOT NULL THEN 1 ELSE 0 END",
                cancellationToken: ct)) == 1;
            if (!hasTamperTable)
                return;

            var vehicleLabel = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
                SELECT COALESCE(NULLIF(LTRIM(RTRIM(RegistrationNumber)), N''), Name, CONCAT(N'Vehicle #', Id))
                FROM dbo.Vehicles
                WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
                """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct)) ?? $"Vehicle #{vehicleId}";

            if (communicationRestored)
            {
                var resolvedOffline = await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.DeviceTamperEvents
                    SET ResolvedAt = @OccurredAt
                    WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
                      AND ResolvedAt IS NULL
                      AND TamperType IN (N'device_offline', N'cellular_loss')
                    """, new { TenantId = tenantId, VehicleId = vehicleId, OccurredAt = occurredAtUtc }, cancellationToken: ct));

                if (resolvedOffline > 0)
                {
                    await NotifyRestorationAsync(
                        connection, tenantId, vehicleId, "CommunicationRestored",
                        $"SheikhGo Guardian: Communication restored for {vehicleLabel}. Tracker is back online.", ct);
                }
            }

            if (!hasPowerCutAlarm)
            {
                var resolvedPower = await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.DeviceTamperEvents
                    SET ResolvedAt = @OccurredAt
                    WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
                      AND ResolvedAt IS NULL
                      AND TamperType = N'power_disconnection'
                      AND OccurredAt >= DATEADD(HOUR, -24, @OccurredAt)
                      AND OccurredAt <= DATEADD(SECOND, -60, @OccurredAt)
                    """, new { TenantId = tenantId, VehicleId = vehicleId, OccurredAt = occurredAtUtc }, cancellationToken: ct));

                if (resolvedPower > 0)
                {
                    await NotifyRestorationAsync(
                        connection, tenantId, vehicleId, "PowerRestored",
                        $"SheikhGo Guardian: External power restored for {vehicleLabel}.", ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Inline Guardian restoration check failed for vehicle {VehicleId}.", vehicleId);
        }
    }

    private async Task NotifyRestorationAsync(
        IDbConnection connection, int tenantId, int vehicleId, string eventType, string message, CancellationToken ct)
    {
        await realtime.PublishAsync(tenantId, "ReceiveGuardianEvent", new
        {
            type = eventType,
            vehicleId,
            message,
            timestampUtc = DateTime.UtcNow
        }, ct);

        var owners = await GuardianAlertNotifier.ResolveOwnersAsync(connection, tenantId, vehicleId, ct);
        var pushSteps = owners
            .Where(o => o.UserId is > 0)
            .Select(o => new GuardianDeliveryStep(1, "Push", o.Email ?? $"user:{o.UserId}", o.UserId))
            .ToList();

        if (pushSteps.Count > 0)
            await GuardianAlertNotifier.InsertStepsAsync(connection, tenantId, null, null, pushSteps, message, ct);

        await securityRepo.WriteAuditAsync(tenantId, vehicleId, null, null, eventType, "guardian-ingest", message, ct);
    }

    public async Task NotifyImmobilizationStateAsync(
        IDbConnection connection,
        int tenantId,
        long commandId,
        string status,
        CancellationToken ct = default)
    {
        try
        {
            var hasResultCol = await HasImmobilizationResultColumnAsync(connection, ct);
            var resultSelect = hasResultCol ? "ic.DeviceResultText" : "CAST(NULL AS NVARCHAR(500)) AS DeviceResultText";
            var cmd = await connection.QueryFirstOrDefaultAsync<ImmobilizationNotifyRow>(new CommandDefinition($"""
                SELECT ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, ic.RequestedBy, ic.AuthorizedBy,
                       {resultSelect}, v.RegistrationNumber AS PlateNumber
                FROM dbo.ImmobilizationCommands ic
                INNER JOIN dbo.Vehicles v ON v.Id = ic.VehicleId AND v.TenantId = ic.TenantId
                WHERE ic.Id = @Id AND ic.TenantId = @TenantId AND ic.IsDeleted = 0
                """, new { Id = commandId, TenantId = tenantId }, cancellationToken: ct));
            if (cmd is null)
                return;

            await realtime.PublishAsync(tenantId, "ReceiveGuardianEvent", new
            {
                type = "ImmobilizationUpdated",
                commandId,
                vehicleId = cmd.VehicleId,
                commandType = cmd.CommandType,
                status,
                deviceResultText = cmd.DeviceResultText
            }, ct);

            // "Sent" is only a hand-off to Traccar; people are told about outcomes, not about every hop.
            if (status == GuardianImmobilizationPolicy.Sent)
                return;

            var actors = new[] { cmd.RequestedBy, cmd.AuthorizedBy }
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (actors.Length == 0)
                return;

            // ResolveActor() in the controller yields the user's e-mail, or the user id as text.
            var recipients = (await connection.QueryAsync<ActorUserRow>(new CommandDefinition("""
                SELECT u.Id AS UserId, u.Email
                FROM dbo.Users u
                WHERE u.TenantId = @TenantId AND u.IsDeleted = 0 AND u.IsActive = 1
                  AND (u.Email IN @Actors OR CAST(u.Id AS NVARCHAR(20)) IN @Actors)
                """, new { TenantId = tenantId, Actors = actors }, cancellationToken: ct))).ToList();
            if (recipients.Count == 0)
                return;

            var message = GuardianImmobilizationPolicy.BuildStateMessage(cmd.CommandType, cmd.PlateNumber, status, cmd.DeviceResultText);
            var deliveryIds = new List<long>(recipients.Count);
            foreach (var r in recipients)
            {
                deliveryIds.Add(await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
                    INSERT INTO dbo.NotificationDeliveries
                        (TenantId, SecurityAlertId, TheftIncidentId, Channel, EscalationLevel, Recipient,
                         RecipientUserId, Message, Status, AttemptCount)
                    OUTPUT INSERTED.Id
                    VALUES
                        (@TenantId, NULL, NULL, N'Push', 1, @Recipient, @RecipientUserId, @Message, N'Queued', 0)
                    """,
                    new { TenantId = tenantId, Recipient = r.Email ?? r.UserId.ToString(), RecipientUserId = r.UserId, Message = message },
                    cancellationToken: ct)));
            }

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
                  AND Id IN @Ids
                  AND IsDeleted = 0
                  AND Status = N'Queued'
                """, new { TenantId = tenantId, Ids = deliveryIds }, cancellationToken: ct))).ToList();

            await DispatchClaimedAsync(connection, claimed, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Could not notify immobilization state {Status} for command {CommandId}; the row itself is already updated.",
                status, commandId);
        }
    }

    public async Task ConfirmImmobilizationFromPositionAsync(
        IDbConnection connection,
        int vehicleId,
        bool blocked,
        DateTime positionTimeUtc,
        CancellationToken ct = default)
    {
        try
        {
            var utcPosition = DateTime.SpecifyKind(positionTimeUtc, DateTimeKind.Utc);

            // Only the vehicle's most recent command is judged, so an older opposite command is never confirmed
            // by a newer one's state.
            var latest = await connection.QueryFirstOrDefaultAsync<AwaitingImmobilizationRow>(new CommandDefinition("""
                SELECT TOP 1 ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType, ic.Status, ic.ExecutedAt
                FROM dbo.ImmobilizationCommands ic
                INNER JOIN dbo.Vehicles v ON v.Id = ic.VehicleId AND v.TenantId = ic.TenantId AND v.IsDeleted = 0
                WHERE ic.VehicleId = @VehicleId AND ic.IsDeleted = 0
                  AND ic.ExecutedAt IS NOT NULL AND ic.ExecutedAt >= @Since
                  AND ic.Status IN (N'Sent', N'QueuedOffline', N'Executed')
                ORDER BY ic.ExecutedAt DESC, ic.Id DESC
                """, new { VehicleId = vehicleId, Since = utcPosition - GuardianImmobilizationPolicy.ConfirmationWindow }, cancellationToken: ct));
            if (latest is null)
                return;

            var sentAt = DateTime.SpecifyKind(latest.ExecutedAt, DateTimeKind.Utc);
            if (!GuardianImmobilizationPolicy.EvaluateBlockedConfirmation(latest.CommandType, blocked, utcPosition, sentAt))
                return;

            var affected = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.ImmobilizationCommands
                SET Status = N'Confirmed',
                    AcknowledgedAt = @PositionTime
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                  AND Status IN (N'Sent', N'QueuedOffline', N'Executed')
                """, new { latest.Id, latest.TenantId, PositionTime = utcPosition }, cancellationToken: ct));
            if (affected == 0)
                return;

            await securityRepo.WriteAuditAsync(
                latest.TenantId, latest.VehicleId, null, null,
                "ImmobilizationConfirmed", "traccar-position",
                $"Command #{latest.Id} ({latest.CommandType}) confirmed: tracker reports blocked={blocked} at {utcPosition:u}.", ct);

            await NotifyImmobilizationStateAsync(connection, latest.TenantId, latest.Id, GuardianImmobilizationPolicy.Confirmed, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Immobilization confirmation from position failed for vehicle {VehicleId}.", vehicleId);
        }
    }

    private static async Task<bool> HasImmobilizationResultColumnAsync(IDbConnection connection, CancellationToken ct)
        => await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.ImmobilizationCommands', 'DeviceResultText') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

    private sealed record ImmobilizationNotifyRow(
        long Id, int TenantId, int VehicleId, string CommandType, string? RequestedBy, string? AuthorizedBy,
        string? DeviceResultText, string? PlateNumber);

    private sealed record ActorUserRow(int UserId, string? Email);

    private sealed record AwaitingImmobilizationRow(
        long Id, int TenantId, int VehicleId, string CommandType, string Status, DateTime ExecutedAt);

    private async Task EvaluateQueueAndDispatchAsync(
        IDbConnection connection,
        int tenantId,
        EvaluateSecurityEventRequest request,
        TimeZoneInfo tenantZone,
        CancellationToken ct)
    {
        var result = await securityRepo.EvaluateAndRecordEventAsync(tenantId, request, ct);
        if (result.SecurityAlertId is not long alertId)
            return;

        var tier = await entitlements.ResolveTierAsync(connection, tenantId, ct);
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

        await DispatchClaimedAsync(connection, claimed, ct);
    }

    private async Task DispatchClaimedAsync(
        IDbConnection connection,
        IReadOnlyList<QueuedGuardianDelivery> claimed,
        CancellationToken ct)
    {
        foreach (var delivery in claimed)
        {
            var outcome = await deliveryDispatcher.DispatchAsync(
                delivery with { AttemptCount = delivery.AttemptCount + 1 }, ct);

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

    private static async Task<ProfileRow?> LoadProfileAsync(
        IDbConnection connection, int tenantId, int vehicleId, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return null;

        var hasParkingCols = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.VehicleSecurityProfiles', 'ParkingGeofenceEnabled') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        var hasArmingCols = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmingMode') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        var parkingSelect = hasParkingCols
            ? "ParkingGeofenceEnabled, ParkingRadiusMeters, ArmedLatitude, ArmedLongitude"
            : "CAST(0 AS BIT) AS ParkingGeofenceEnabled, 100 AS ParkingRadiusMeters, "
            + "CAST(NULL AS FLOAT) AS ArmedLatitude, CAST(NULL AS FLOAT) AS ArmedLongitude";
        var armingSelect = hasArmingCols
            ? "ArmingMode, AutoArmDelayMinutes, AutoArmAt"
            : "N'ManualDisarmed' AS ArmingMode, 10 AS AutoArmDelayMinutes, "
            + "CAST(NULL AS DATETIME2) AS AutoArmAt";

        var sql = $"""
            SELECT IsArmed, AuthorizedStartHour, AuthorizedEndHour,
                   AlertOnUnauthorizedIgnition, AlertOnUnauthorizedMovement, AlertOnPowerCut,
                   AlertOnGeofenceExit, AlertOnOffline, AlertOnTamper,
                   {parkingSelect},
                   {armingSelect}
            FROM dbo.VehicleSecurityProfiles
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """;

        return await connection.QueryFirstOrDefaultAsync<ProfileRow>(new CommandDefinition(
            sql, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));
    }

    private static async Task<bool> IsTenantAutoArmEnabledAsync(
        IDbConnection connection, int tenantId, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.GuardianAiSettings', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return false;

        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT ISNULL(MAX(CASE WHEN AutoArmEnabled = 1 THEN 1 ELSE 0 END), 0)
            FROM dbo.GuardianAiSettings
            WHERE TenantId = @TenantId;
            """,
            new { TenantId = tenantId },
            cancellationToken: ct)) == 1;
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

    private sealed record ProfileRow(
        bool IsArmed,
        int? AuthorizedStartHour,
        int? AuthorizedEndHour,
        bool AlertOnUnauthorizedIgnition,
        bool AlertOnUnauthorizedMovement,
        bool AlertOnPowerCut,
        bool AlertOnGeofenceExit,
        bool AlertOnOffline,
        bool AlertOnTamper,
        bool ParkingGeofenceEnabled,
        int ParkingRadiusMeters,
        double? ArmedLatitude,
        double? ArmedLongitude,
        string ArmingMode,
        int AutoArmDelayMinutes,
        DateTime? AutoArmAt);
}
