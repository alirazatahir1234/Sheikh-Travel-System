using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class GpsTrackingRepository
{
    private async Task EvaluateSosAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.AlarmType))
        {
            return;
        }

        var sosValues = traccarOptions.Value.SosAlarmValues;
        var isSos = sosValues is { Length: > 0 } &&
            sosValues.Any(v => string.Equals(v, dto.AlarmType, StringComparison.OrdinalIgnoreCase));

        if (!isSos)
        {
            return;
        }

        // Suppress re-alerting for the same ongoing incident within a short window.
        var recentUnacknowledged = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents
                WHERE VehicleId = @VehicleId AND EventType = 'sos' AND IsAcknowledged = 0 AND IsDeleted = 0
                AND Timestamp > DATEADD(SECOND, -60, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentUnacknowledged)
        {
            return;
        }

        var alertId = await InsertAlertAsync(connection, null, dto, null, "sos",
            "SOS / panic alarm triggered", timestamp, cancellationToken);
        if (alertId <= 0)
            return;

        var sosTenantId = await ResolveVehicleTenantIdAsync(connection, dto.VehicleId, cancellationToken);
        await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
            "sos",
            "SOS alert",
            $"Vehicle #{dto.VehicleId} triggered an SOS/panic alarm.",
            NotificationType.Sos,
            ReferenceId: dto.VehicleId,
            AlertEventId: alertId,
            TenantId: sosTenantId,
            SuggestedPriority: 4,
            RequestedChannels:
            [
                NotificationChannels.InApp, NotificationChannels.Browser,
                NotificationChannels.Push, NotificationChannels.Sms
            ],
            RequireEscalation: true,
            VehicleId: dto.VehicleId,
            SmsEvent: "SOS / PANIC button pressed",
            EventTimeUtc: timestamp), cancellationToken);

        await escalation.StartAsync("sos", dto.VehicleId, alertEventId: alertId, cancellationToken: cancellationToken);

        await broadcaster.BroadcastSosAlertAsync(dto.VehicleId, dto.Latitude, dto.Longitude, timestamp, cancellationToken);
    }

    private async Task EvaluateAlertsAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        DateTime timestamp,
        bool gpsValid,
        CancellationToken cancellationToken)
    {
        var tenantId = await ResolveVehicleTenantIdAsync(connection, dto.VehicleId, cancellationToken);
        if (tenantId is null or <= 0)
            return;

        var rules = await connection.QueryAsync<(int Id, int? VehicleId, decimal? SpeedLimitKmh, int? GeofenceId, bool AlertOnEnter, bool AlertOnExit)>(
            new CommandDefinition(
                @"SELECT Id, VehicleId, SpeedLimitKmh, GeofenceId, AlertOnEnter, AlertOnExit
                  FROM GpsAlertRules
                  WHERE IsActive = 1 AND IsDeleted = 0
                    AND TenantId = @TenantId
                    AND (VehicleId IS NULL OR VehicleId = @VehicleId)",
                new { dto.VehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        foreach (var rule in rules)
        {
            if (rule.SpeedLimitKmh.HasValue && dto.Speed > rule.SpeedLimitKmh.Value)
            {
                // Re-alert at most every OverspeedDedupMinutes while continuously over the limit,
                // rather than once per position tick.
                var recentOverspeed = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                    @"SELECT CASE WHEN EXISTS(
                        SELECT 1 FROM GpsAlertEvents
                        WHERE VehicleId = @VehicleId AND EventType = 'speed_exceeded' AND IsDeleted = 0
                        AND Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
                      ) THEN 1 ELSE 0 END",
                    new { dto.VehicleId, Minutes = OverspeedDedupMinutes, Timestamp = timestamp },
                    cancellationToken: cancellationToken));

                if (recentOverspeed)
                {
                    continue;
                }

                var alertId = await InsertAlertAsync(connection, rule.Id, dto, null, "speed_exceeded",
                    $"Speed {dto.Speed:F0} km/h exceeds limit {rule.SpeedLimitKmh:F0} km/h",
                    timestamp, cancellationToken);
                if (alertId <= 0)
                    continue;

                var speedTenantId = await ResolveVehicleTenantIdAsync(connection, dto.VehicleId, cancellationToken);
                await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
                    "speed_exceeded",
                    "Speed alert",
                    $"Vehicle #{dto.VehicleId} exceeded {rule.SpeedLimitKmh:F0} km/h (current {dto.Speed:F0} km/h).",
                    NotificationType.TripDelayed,
                    ReferenceId: dto.VehicleId,
                    AlertEventId: alertId,
                    TenantId: speedTenantId,
                    SuggestedPriority: 3,
                    RequestedChannels:
                    [
                        NotificationChannels.InApp, NotificationChannels.Browser,
                        NotificationChannels.Push, NotificationChannels.Sms
                    ],
                    VehicleId: dto.VehicleId,
                    SmsEvent: $"OVERSPEED {dto.Speed:F0} km/h (limit {rule.SpeedLimitKmh:F0})",
                    EventTimeUtc: timestamp), cancellationToken);

                try
                {
                    await _telematicsEnforcement.ProcessAlertAsync(connection, alertId, cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Telematics enforcement failed for overspeed alert {AlertId}", alertId);
                }
            }
        }

        // A cell-tower (LBS) or otherwise unreliable fix can be kilometres off: it must not move a vehicle in or out
        // of a zone. Speed rules above still use it, as before.
        if (gpsValid)
            await EvaluateGeofenceCrossingsAsync(connection, dto, rules.ToList(), timestamp, cancellationToken);
    }

    private const int OverspeedDedupMinutes = 5;

    private async Task EvaluateGeofenceCrossingsAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        IReadOnlyList<(int Id, int? VehicleId, decimal? SpeedLimitKmh, int? GeofenceId, bool AlertOnEnter, bool AlertOnExit)> rules,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        var vehicle = await connection.QueryFirstOrDefaultAsync<(int? TenantId, int? BranchId, int? DepartmentId, int? DriverId, bool GeofencingEnabled)>(
            new CommandDefinition(
                """
                SELECT v.TenantId, v.BranchId, v.DepartmentId,
                       COALESCE(
                           @DriverId,
                           (SELECT vcl.DriverId FROM VehicleCurrentLocation vcl WHERE vcl.VehicleId = v.Id),
                           -- Tracker positions carry no driver: use the vehicle's active driver assignment, so zones
                           -- assigned to drivers are watched and visits name the driver.
                           (SELECT TOP 1 ah.DriverId FROM AssignmentHistory ah
                            WHERE ah.VehicleId = v.Id AND ah.IsDeleted = 0 AND ah.Status = N'Active'
                              AND ah.DriverId IS NOT NULL
                            ORDER BY ah.StartAt DESC)) AS DriverId,
                       CAST(CASE WHEN EXISTS (
                           SELECT 1 FROM TenantFeatures tf
                           WHERE tf.TenantId = v.TenantId AND tf.FeatureKey = @FeatureKey AND tf.IsEnabled = 1
                       ) THEN 1 ELSE 0 END AS BIT) AS GeofencingEnabled
                FROM Vehicles v
                WHERE v.Id = @Id AND v.IsDeleted = 0
                """,
                new { Id = dto.VehicleId, dto.DriverId, FeatureKey = GpsAddOnFeatureCatalog.Geofencing },
                cancellationToken: cancellationToken));

        if (vehicle.TenantId is not int tenantId || tenantId <= 0 || !vehicle.GeofencingEnabled)
            return;

        TimeZoneInfo? tenantZone = null;
        // Rules with a schedule are judged in the company's local time; "always" never needs the zone.
        async Task<bool> RulesActiveAtAsync(GeofenceRules zoneRules, DateTime utc)
        {
            if (zoneRules.Schedule.IsAlways)
                return true;
            tenantZone ??= await timeZoneResolver.GetTenantTimeZoneAsync(tenantId, cancellationToken);
            return zoneRules.Schedule.IsActiveAt(
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tenantZone));
        }

        // A rule written for this vehicle always watches its zone. A zone-wide rule (VehicleId NULL, written by every
        // geofence save) watches every vehicle only when the zone has no assignments at all — once vehicles, groups
        // or drivers are assigned, only those are watched (before, a zone-wide rule made every vehicle alert).
        var vehicleRuleZoneIds = rules
            .Where(r => r.GeofenceId.HasValue && r.VehicleId == dto.VehicleId)
            .Select(r => r.GeofenceId!.Value)
            .Distinct()
            .ToArray();
        var zoneWideRuleZoneIds = rules
            .Where(r => r.GeofenceId.HasValue && r.VehicleId is null)
            .Select(r => r.GeofenceId!.Value)
            .Distinct()
            .ToArray();

        // Watched = applies to all vehicles, assigned (vehicle / branch / department / driver), or referenced by a
        // rule as above. State and visits are tracked for every watched zone on every position, independent of which
        // Entry/Exit checkboxes are on.
        var zones = (await connection.QueryAsync<WatchedZoneRow>(
            new CommandDefinition(
                """
                SELECT g.Id, g.Name, g.AreaType, g.CenterLat, g.CenterLng, g.RadiusMeters, g.GeoJson,
                       g.BufferMeters, g.CorridorWidthMeters, g.DwellMinutes, g.SpeedLimitKmh AS ZoneSpeedLimitKmh,
                       g.IdleMinutes, g.EngineBlockOnExit, g.ScheduleDays, g.ScheduleStart, g.ScheduleEnd,
                       g.AfterHoursExitCritical, g.CooldownMinutes,
                       s.IsInside AS StateIsInside, s.SinceUtc AS StateSinceUtc,
                       s.PendingInside, s.PendingCount, s.PendingSinceUtc, s.LastEvaluatedUtc AS StateLastEvaluatedUtc,
                       gv.Id AS VisitId, gv.EnteredUtc AS VisitEnteredUtc, gv.LastPositionUtc AS VisitLastPositionUtc,
                       gv.IdleSeconds AS VisitIdleSeconds, gv.IdleSinceUtc AS VisitIdleSinceUtc,
                       gv.MaxSpeedKmh AS VisitMaxSpeedKmh, gv.DwellBreached AS VisitDwellBreached,
                       gv.SpeedBreached AS VisitSpeedBreached, gv.IdleBreached AS VisitIdleBreached
                FROM Geofences g
                LEFT JOIN VehicleGeofenceState s ON s.VehicleId = @VehicleId AND s.GeofenceId = g.Id
                LEFT JOIN GeofenceVisits gv ON gv.VehicleId = @VehicleId AND gv.GeofenceId = g.Id
                                           AND gv.ExitedUtc IS NULL AND gv.TenantId = @TenantId
                WHERE g.IsActive = 1 AND g.IsDeleted = 0 AND g.TenantId = @TenantId
                  AND (
                    g.AppliesToAll = 1
                    OR g.Id IN @VehicleRuleZoneIds
                    OR (g.Id IN @ZoneWideRuleZoneIds AND NOT EXISTS (
                        SELECT 1 FROM GeofenceAssignments na WHERE na.GeofenceId = g.Id AND na.IsDeleted = 0))
                    OR EXISTS (
                      SELECT 1 FROM GeofenceAssignments a
                      WHERE a.GeofenceId = g.Id AND a.IsDeleted = 0
                        AND (
                          a.VehicleId = @VehicleId
                          OR (@BranchId IS NOT NULL AND a.BranchId = @BranchId)
                          OR (@DepartmentId IS NOT NULL AND a.DepartmentId = @DepartmentId)
                          OR (@DriverId IS NOT NULL AND a.DriverId = @DriverId)
                        )
                    )
                  )
                """,
                new
                {
                    dto.VehicleId,
                    TenantId = tenantId,
                    vehicle.BranchId,
                    vehicle.DepartmentId,
                    vehicle.DriverId,
                    VehicleRuleZoneIds = vehicleRuleZoneIds.Length == 0 ? new[] { -1 } : vehicleRuleZoneIds,
                    ZoneWideRuleZoneIds = zoneWideRuleZoneIds.Length == 0 ? new[] { -1 } : zoneWideRuleZoneIds
                },
                cancellationToken: cancellationToken))).ToList();

        var evaluatedIds = new List<int>(zones.Count);
        foreach (var zone in zones)
        {
            if (!GpsGeoHelper.TryEvaluateGeofence(
                    dto.Latitude, dto.Longitude, zone.AreaType, zone.CenterLat, zone.CenterLng,
                    zone.RadiusMeters, zone.GeoJson, out var inside, out var boundaryDistance,
                    zone.CorridorWidthMeters ?? 0))
            {
                logger.LogDebug("Skipping geofence {GeofenceId}: invalid geometry", zone.Id);
                continue;
            }

            evaluatedIds.Add(zone.Id);

            try
            {
                await EvaluateZoneAsync(connection, dto, rules, timestamp, tenantId, vehicle.DriverId, zone,
                    inside, boundaryDistance, RulesActiveAtAsync, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One zone must never stop the other zones (or SOS and the rest of ingest) for this fix. The state
                // was not saved, so the crossing is evaluated again on the next fix.
                logger.LogError(ex, "Geofence {GeofenceId} evaluation failed for vehicle {VehicleId}",
                    zone.Id, dto.VehicleId);
            }
        }

        // One round-trip: freshness for unchanged zones, drop state for zones no longer watched, and close any
        // visit to a zone that is no longer watched (deactivated, deleted or unassigned).
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE VehicleGeofenceState SET LastEvaluatedUtc = @Now, LastLatitude = @Lat, LastLongitude = @Lng
            WHERE VehicleId = @VehicleId AND GeofenceId IN @Ids AND LastEvaluatedUtc < @Now;
            DELETE FROM VehicleGeofenceState WHERE VehicleId = @VehicleId AND GeofenceId NOT IN @Ids;
            UPDATE GeofenceVisits SET ExitedUtc = CASE WHEN @Now < EnteredUtc THEN EnteredUtc ELSE @Now END
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND ExitedUtc IS NULL AND GeofenceId NOT IN @Ids;
            """,
            new
            {
                dto.VehicleId,
                TenantId = tenantId,
                Ids = evaluatedIds.Count == 0 ? new[] { -1 } : evaluatedIds.ToArray(),
                Now = timestamp,
                Lat = dto.Latitude,
                Lng = dto.Longitude
            },
            cancellationToken: cancellationToken));
    }

    /// <summary>
    /// One zone, one fix. Order matters: the visit and the alert row are written before the new inside/outside
    /// state, so a failure on the way leaves the old state and the next fix commits the crossing again (the
    /// cooldown check stops a duplicate alert). Notifying happens last and cannot undo the state.
    /// </summary>
    private async Task EvaluateZoneAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        IReadOnlyList<(int Id, int? VehicleId, decimal? SpeedLimitKmh, int? GeofenceId, bool AlertOnEnter, bool AlertOnExit)> rules,
        DateTime timestamp,
        int tenantId,
        int? driverId,
        WatchedZoneRow zone,
        bool inside,
        double boundaryDistance,
        Func<GeofenceRules, DateTime, Task<bool>> rulesActiveAtAsync,
        CancellationToken cancellationToken)
    {
        var previous = zone.StateIsInside.HasValue
            ? new GeofenceZoneState(zone.StateIsInside.Value, zone.StateSinceUtc ?? timestamp,
                zone.PendingInside, zone.PendingCount ?? 0, zone.PendingSinceUtc, zone.StateLastEvaluatedUtc)
            : null;

        var buffer = GeofenceStateEvaluator.EffectiveBufferMeters(
            zone.BufferMeters, zone.AreaType, zone.RadiusMeters, zone.CorridorWidthMeters ?? 0);
        var result = GeofenceStateEvaluator.Evaluate(previous, inside, boundaryDistance, timestamp, buffer);
        if (result.IsStale)
            return;

        var zoneRules = zone.ToRules();
        await TrackGeofenceVisitAsync(
            connection,
            new ZoneVisitContext(tenantId, zone, zoneRules, dto, driverId, timestamp),
            result,
            rulesActiveAtAsync,
            cancellationToken);

        GeofenceAlertNotice? notice = null;
        if (result.Transition != GeofenceTransition.None)
            notice = await WriteGeofenceCrossingAlertAsync(
                connection, dto, rules, timestamp, tenantId, driverId, zone, zoneRules, result, rulesActiveAtAsync,
                cancellationToken);

        if (result.StateChanged)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                MERGE VehicleGeofenceState WITH (HOLDLOCK) AS t
                USING (SELECT @VehicleId AS VehicleId, @GeofenceId AS GeofenceId) AS src
                  ON t.VehicleId = src.VehicleId AND t.GeofenceId = src.GeofenceId
                WHEN MATCHED THEN UPDATE SET
                    IsInside = @IsInside, SinceUtc = @SinceUtc, PendingInside = @PendingInside,
                    PendingCount = @PendingCount, PendingSinceUtc = @PendingSinceUtc,
                    LastEvaluatedUtc = @Now, LastLatitude = @Lat, LastLongitude = @Lng
                WHEN NOT MATCHED THEN INSERT
                    (TenantId, VehicleId, GeofenceId, IsInside, SinceUtc, PendingInside, PendingCount,
                     PendingSinceUtc, LastEvaluatedUtc, LastLatitude, LastLongitude)
                  VALUES (@TenantId, @VehicleId, @GeofenceId, @IsInside, @SinceUtc, @PendingInside, @PendingCount,
                     @PendingSinceUtc, @Now, @Lat, @Lng);
                """,
                new
                {
                    TenantId = tenantId,
                    dto.VehicleId,
                    GeofenceId = zone.Id,
                    result.State.IsInside,
                    result.State.SinceUtc,
                    result.State.PendingInside,
                    result.State.PendingCount,
                    result.State.PendingSinceUtc,
                    Now = timestamp,
                    Lat = dto.Latitude,
                    Lng = dto.Longitude
                },
                cancellationToken: cancellationToken));
        }

        if (notice is null)
            return;

        try
        {
            await geofenceNotifier.NotifyAsync(notice, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Geofence alert {AlertId} was saved but notifying failed", notice.AlertEventId);
        }
    }

    /// <summary>Entry/exit alert row for a committed crossing, or null when no rule, schedule or cooldown allows one.</summary>
    private async Task<GeofenceAlertNotice?> WriteGeofenceCrossingAlertAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        IReadOnlyList<(int Id, int? VehicleId, decimal? SpeedLimitKmh, int? GeofenceId, bool AlertOnEnter, bool AlertOnExit)> rules,
        DateTime timestamp,
        int tenantId,
        int? driverId,
        WatchedZoneRow zone,
        GeofenceRules zoneRules,
        GeofenceEvaluation result,
        Func<GeofenceRules, DateTime, Task<bool>> rulesActiveAtAsync,
        CancellationToken cancellationToken)
    {
        var rule = rules
            .Where(r => r.GeofenceId == zone.Id)
            .OrderByDescending(r => r.VehicleId.HasValue)
            .FirstOrDefault();
        if (rule.Id == 0 || !GeofenceStateEvaluator.ShouldAlert(result.Transition, rule.AlertOnEnter, rule.AlertOnExit))
            return null;

        // Entry/exit alerts follow the geofence's active schedule (always, unless one is set).
        if (!await rulesActiveAtAsync(zoneRules, result.State.SinceUtc))
            return null;

        var eventType = GeofenceStateEvaluator.EventType(result.Transition);
        var cooldownMinutes = Math.Max(GeofenceStateEvaluator.AlertDedupMinutes, zoneRules.CooldownMinutes);
        var lastSame = await connection.ExecuteScalarAsync<DateTime?>(new CommandDefinition(
            """
            SELECT MAX(Timestamp) FROM GpsAlertEvents
            WHERE VehicleId = @VehicleId AND GeofenceId = @GeofenceId AND EventType = @EventType AND IsDeleted = 0
              AND Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
            """,
            new
            {
                dto.VehicleId,
                GeofenceId = zone.Id,
                EventType = eventType,
                Minutes = cooldownMinutes,
                Timestamp = timestamp
            },
            cancellationToken: cancellationToken));
        if (GeofenceRuleEvaluator.IsInCooldown(lastSame, timestamp, cooldownMinutes))
            return null;

        var verb = result.Transition == GeofenceTransition.Enter ? "Entered" : "Exited";
        var alertId = await InsertAlertAsync(connection, rule.Id, dto, zone.Id, eventType,
            $"{verb} geofence: {zone.Name}", timestamp, cancellationToken);
        if (alertId <= 0)
            return null;

        // The plate, not the internal id, in the bell text.
        var vehicleLabel = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            """
            SELECT COALESCE(NULLIF(LTRIM(RTRIM(RegistrationNumber)), N''), Name)
            FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId
            """,
            new { dto.VehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken));
        if (string.IsNullOrWhiteSpace(vehicleLabel))
            vehicleLabel = $"Vehicle #{dto.VehicleId}";

        return new GeofenceAlertNotice(
            tenantId,
            zone.Id,
            dto.VehicleId,
            driverId,
            alertId,
            eventType,
            result.Transition == GeofenceTransition.Enter ? "Geofence entered" : "Geofence exited",
            $"{vehicleLabel} {verb.ToLowerInvariant()} {zone.Name}.",
            // Priority 3: the decision engine removes SMS from anything lower.
            Priority: 3,
            DefaultChannels: [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push],
            SmsEvent: $"{verb.ToUpperInvariant()} \"{zone.Name}\"",
            EventTimeUtc: timestamp);
    }

    private sealed class WatchedZoneRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string AreaType { get; init; } = "circle";
        public double CenterLat { get; init; }
        public double CenterLng { get; init; }
        public double RadiusMeters { get; init; }
        public string? GeoJson { get; init; }
        public int BufferMeters { get; init; } = (int)GeofenceStateEvaluator.HysteresisMeters;
        public int? CorridorWidthMeters { get; init; }
        public int? DwellMinutes { get; init; }
        public decimal? ZoneSpeedLimitKmh { get; init; }
        public int? IdleMinutes { get; init; }
        public bool EngineBlockOnExit { get; init; }
        public byte? ScheduleDays { get; init; }
        public TimeSpan? ScheduleStart { get; init; }
        public TimeSpan? ScheduleEnd { get; init; }
        public bool AfterHoursExitCritical { get; init; }
        public int CooldownMinutes { get; init; } = 15;
        public bool? StateIsInside { get; init; }
        public DateTime? StateSinceUtc { get; init; }
        public bool? PendingInside { get; init; }
        public int? PendingCount { get; init; }
        public DateTime? PendingSinceUtc { get; init; }
        public DateTime? StateLastEvaluatedUtc { get; init; }
        public long? VisitId { get; init; }
        public DateTime? VisitEnteredUtc { get; init; }
        public DateTime? VisitLastPositionUtc { get; init; }
        public int? VisitIdleSeconds { get; init; }
        public DateTime? VisitIdleSinceUtc { get; init; }
        public decimal? VisitMaxSpeedKmh { get; init; }
        public bool? VisitDwellBreached { get; init; }
        public bool? VisitSpeedBreached { get; init; }
        public bool? VisitIdleBreached { get; init; }

        public GeofenceRules ToRules() => new(
            DwellMinutes,
            ZoneSpeedLimitKmh,
            IdleMinutes,
            NotArrivedBy: null,
            EngineBlockOnExit,
            new GeofenceSchedule(ScheduleDays, ScheduleStart, ScheduleEnd),
            AfterHoursExitCritical,
            CooldownMinutes);
    }

    /// <summary>
    /// Position AlarmType (e.g. VG03 G-sensor <c>accident</c>) and Traccar harsh events deduped before alert insert.
    /// </summary>
    private async Task EvaluateHarshBrakingFromPositionAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        var canonical = TraccarHarshEventMapper.TryMapCanonical("alarm", dto.AlarmType)
                        ?? TraccarHarshEventMapper.TryMapCanonical(dto.AlarmType, null);
        if (!string.Equals(canonical, TraccarHarshEventMapper.HarshBraking, StringComparison.OrdinalIgnoreCase))
            return;

        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents
                WHERE VehicleId = @VehicleId AND EventType = @EventType AND IsDeleted = 0
                  AND Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new
            {
                dto.VehicleId,
                EventType = TraccarHarshEventMapper.HarshBraking,
                Minutes = GpsHarshBrakingAlertDispatch.DedupMinutes,
                Timestamp = timestamp
            },
            cancellationToken: cancellationToken));

        if (recentAlert)
            return;

        var message = TraccarAlertEventMapper.FormatMessage(TraccarHarshEventMapper.HarshBraking);
        var alertId = await InsertAlertAsync(connection, null, dto, null,
            TraccarHarshEventMapper.HarshBraking, message, timestamp, cancellationToken);
        if (alertId <= 0)
            return;

        var tenantId = await ResolveVehicleTenantIdAsync(connection, dto.VehicleId, cancellationToken);
        await GpsHarshBrakingAlertDispatch.DispatchIfAllowedAsync(
            decisionEngine, connection, dto.VehicleId, alertId, dto.Speed, tenantId, cancellationToken);

        try
        {
            await _telematicsEnforcement.ProcessAlertAsync(connection, alertId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Telematics enforcement failed for harsh braking alert {AlertId}", alertId);
        }
    }

    private async Task EvaluateIgnitionTransitionAsync(
        System.Data.IDbConnection connection,
        IngestPositionDto dto,
        bool? previousIgnition,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (!dto.Ignition.HasValue || !previousIgnition.HasValue || dto.Ignition == previousIgnition)
        {
            return;
        }

        var eventType = dto.Ignition.Value ? GpsIgnitionAlertDispatch.IgnitionOn : GpsIgnitionAlertDispatch.IgnitionOff;
        var message = dto.Ignition.Value ? "Ignition turned ON" : "Ignition turned OFF";

        // Suppress rapid ON↔OFF flaps, and stay quiet when Traccar's ignition event already raised it.
        if (await GpsIgnitionAlertDispatch.HasRecentSameAsync(
                connection, dto.VehicleId, eventType, timestamp, excludeAlertId: null, cancellationToken))
        {
            return;
        }

        var alertId = await InsertAlertAsync(connection, null, dto, null, eventType, message, timestamp, cancellationToken);
        if (alertId <= 0)
            return;

        await GpsIgnitionAlertDispatch.DispatchAsync(
            decisionEngine, connection, dto.VehicleId, alertId, dto.Ignition.Value, cancellationToken,
            router: notificationRouter, eventTimeUtc: timestamp);
    }

    private static async Task<int?> ResolveVehicleTenantIdAsync(
        System.Data.IDbConnection connection,
        int vehicleId,
        CancellationToken cancellationToken)
    {
        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TenantId FROM Vehicles WHERE Id = @Id AND IsDeleted = 0",
            new { Id = vehicleId },
            cancellationToken: cancellationToken));
    }

    private const decimal LowFuelThresholdPercent = 15m;

    private async Task EvaluateLowFuelAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (!dto.FuelLevel.HasValue || dto.FuelLevel.Value >= LowFuelThresholdPercent)
        {
            return;
        }

        // Re-alert at most once/hour while fuel stays low, rather than once per position tick —
        // fuel level changes slowly, unlike SOS's 60-second window for an active incident.
        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'low_fuel' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(HOUR, -1, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
        {
            return;
        }

        var detail = $"Low fuel — {dto.FuelLevel.Value:F0}%";
        var alertId = await InsertAlertAsync(connection, null, dto, null, "low_fuel",
            detail, timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "low_fuel", detail, timestamp, cancellationToken,
            smsEvent: $"Low fuel {dto.FuelLevel.Value:F0}%");
    }

    private async Task EvaluateLowBatteryAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        var threshold = gpsSettings.Value.LowBatteryThresholdPercent;
        if (!dto.BatteryLevel.HasValue || dto.BatteryLevel.Value >= threshold)
        {
            return;
        }

        // 1h dedup — mirrors EvaluateLowFuelAsync, since battery level also changes slowly.
        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'low_battery' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(HOUR, -1, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
        {
            return;
        }

        var detail = $"Low device battery — {dto.BatteryLevel.Value:F0}%";
        var alertId = await InsertAlertAsync(connection, null, dto, null, "low_battery",
            detail, timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "low_battery", detail, timestamp, cancellationToken,
            smsEvent: $"Low tracker battery {dto.BatteryLevel.Value:F0}%");
    }

    private static readonly string[] PowerCutAlarmValues = ["powercut", "poweroff", "powerdisconnect"];
    private const int PowerCutDedupMinutes = 5;

    private async Task EvaluatePowerCutAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.AlarmType) ||
            !PowerCutAlarmValues.Contains(dto.AlarmType.ToLowerInvariant()))
        {
            return;
        }

        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'power_cut' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Minutes = PowerCutDedupMinutes, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
        {
            return;
        }

        var alertId = await InsertAlertAsync(connection, null, dto, null, "power_cut",
            "External power disconnected", timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "power_cut",
            "External power disconnected", timestamp, cancellationToken);
    }

    private static readonly string[] GpsLostAlarmValues = ["gpsantennacut", "gpslost", "nofix", "gpsjamming"];
    private const int GpsLostDedupMinutes = 5;

    private async Task EvaluateGpsUnreliableAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        GpsPositionIngestPlan plan,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        var dedup = gpsSettings.Value.PositionQuality.GpsUnreliableAlertDedupMinutes;
        if (dedup <= 0)
            dedup = 30;

        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'gps_unreliable' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Minutes = dedup, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
            return;

        var detail = plan.QualityCode switch
        {
            GpsPositionQualityEvaluator.QualityFrozenCoordinates =>
                "GPS coordinates unchanged while the tracker reports movement — location may be stale.",
            GpsPositionQualityEvaluator.QualityImpossibleTeleport =>
                "GPS reported an implausible jump — location may be wrong.",
            GpsPositionQualityEvaluator.QualityLbsOnly =>
                "Cell-tower (LBS) fix — GPS accuracy is limited.",
            GpsPositionQualityEvaluator.QualityTraccarOutdated =>
                "Tracker fix is outdated — location may not reflect current position.",
            _ => "GPS fix quality is unreliable — verify on map before dispatch decisions."
        };

        var alertId = await InsertAlertAsync(connection, null, dto, null, "gps_unreliable", detail, timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "gps_unreliable", detail, timestamp, cancellationToken);
    }

    private async Task EvaluateGpsLostAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.AlarmType) ||
            !GpsLostAlarmValues.Contains(dto.AlarmType.ToLowerInvariant()))
        {
            return;
        }

        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'gps_lost' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Minutes = GpsLostDedupMinutes, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
        {
            return;
        }

        var alertId = await InsertAlertAsync(connection, null, dto, null, "gps_lost",
            "GPS signal lost", timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "gps_lost",
            "GPS signal lost", timestamp, cancellationToken);
    }

    private static readonly string[] TamperAlarmValues = ["tampering", "tamper", "removing", "removal"];
    private const int TamperDedupMinutes = 5;

    private async Task EvaluateTamperAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.AlarmType) ||
            !TamperAlarmValues.Contains(dto.AlarmType.ToLowerInvariant()))
        {
            return;
        }

        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'tamper' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Minutes = TamperDedupMinutes, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
        {
            return;
        }

        var alertId = await InsertAlertAsync(connection, null, dto, null, "tamper",
            "Device tampering detected", timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "tamper",
            "Device tampering detected", timestamp, cancellationToken);
    }

    private static readonly string[] TowAlarmValues = ["tow", "towing"];
    private const int TowDedupMinutes = 5;

    private async Task EvaluateTowAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.AlarmType) ||
            !TowAlarmValues.Contains(dto.AlarmType.ToLowerInvariant()))
        {
            return;
        }

        var recentAlert = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.VehicleId = @VehicleId AND e.EventType = 'tow' AND e.IsDeleted = 0
                AND e.Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
              ) THEN 1 ELSE 0 END",
            new { dto.VehicleId, TenantId = tenantId, Minutes = TowDedupMinutes, Timestamp = timestamp },
            cancellationToken: cancellationToken));

        if (recentAlert)
        {
            return;
        }

        var alertId = await InsertAlertAsync(connection, null, dto, null, "tow",
            "Vehicle towing detected", timestamp, cancellationToken);
        await NotifyAlertAsync(connection, tenantId, dto, alertId, "tow",
            "Vehicle towing detected", timestamp, cancellationToken);
    }

    /// <summary>
    /// Sends a saved alert to the bell, push and SMS (see <see cref="GpsAlertNotifyDispatch"/>).
    /// A failure here must not stop the position from being stored or the other checks from running.
    /// </summary>
    private async Task NotifyAlertAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        int alertId,
        string eventType,
        string detail,
        DateTime timestamp,
        CancellationToken cancellationToken,
        string? smsEvent = null)
    {
        if (alertId <= 0)
            return;

        try
        {
            await GpsAlertNotifyDispatch.DispatchAsync(
                _decisionEngine, connection, tenantId, dto.VehicleId, alertId, eventType, detail, timestamp,
                cancellationToken, smsEvent);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Alert {AlertId} ({EventType}) was saved but notifying failed", alertId, eventType);
        }
    }

    private async Task LogUnknownAlarmIfUnrecognizedAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IngestPositionDto dto,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.AlarmType))
            return;

        var mapped = TraccarAlertEventMapper.MapEventType("alarm", dto.AlarmType);
        if (!string.Equals(mapped, "alarm", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT CASE WHEN OBJECT_ID('dbo.GpsUnknownAlarmLogs', 'U') IS NOT NULL THEN 1 ELSE 0 END",
                cancellationToken: cancellationToken)) == 1;
            if (!hasTable)
                return;

            var rawAlarm = dto.AlarmType.Trim();
            if (rawAlarm.Length > 128)
                rawAlarm = rawAlarm[..128];

            var device = dto.GpsDeviceId.HasValue
                ? await connection.QueryFirstOrDefaultAsync<(string? UniqueId, string? Model)?>(new CommandDefinition(
                    "SELECT UniqueId, Model FROM dbo.GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                    new { Id = dto.GpsDeviceId.Value }, cancellationToken: cancellationToken))
                : null;

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.GpsUnknownAlarmLogs
                SET OccurrenceCount = OccurrenceCount + 1,
                    LastSeenAt = @Timestamp,
                    GpsDeviceId = COALESCE(@GpsDeviceId, GpsDeviceId),
                    DeviceImei = COALESCE(@DeviceImei, DeviceImei),
                    DeviceModel = COALESCE(@DeviceModel, DeviceModel)
                WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND RawAlarm = @RawAlarm;

                IF @@ROWCOUNT = 0
                INSERT INTO dbo.GpsUnknownAlarmLogs
                    (TenantId, VehicleId, GpsDeviceId, DeviceImei, DeviceModel, RawAlarm, RawEventType, OccurrenceCount, FirstSeenAt, LastSeenAt)
                VALUES
                    (@TenantId, @VehicleId, @GpsDeviceId, @DeviceImei, @DeviceModel, @RawAlarm, N'alarm', 1, @Timestamp, @Timestamp);
                """,
                new
                {
                    TenantId = tenantId,
                    dto.VehicleId,
                    dto.GpsDeviceId,
                    DeviceImei = device?.UniqueId,
                    DeviceModel = device?.Model,
                    RawAlarm = rawAlarm,
                    Timestamp = timestamp
                },
                cancellationToken: cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Could not log unknown alarm '{Alarm}' for vehicle {VehicleId}.", dto.AlarmType, dto.VehicleId);
        }
    }

    private async Task<int> InsertAlertAsync(
        System.Data.IDbConnection connection,
        int? ruleId,
        IngestPositionDto dto,
        int? geofenceId,
        string eventType,
        string message,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        var alertId = await _alertWriter.InsertAsync(
            connection, dto.VehicleId, dto.Latitude, dto.Longitude, dto.Speed,
            eventType, message, timestamp, ruleId, geofenceId, dto.DriverId,
            cancellationToken: cancellationToken);

        if (alertId > 0
            && SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianEventBridge.MapGpsAlertToGuardianEventType(eventType) is not null)
        {
            var tenantId = await ResolveVehicleTenantIdAsync(connection, dto.VehicleId, cancellationToken);
            if (tenantId is > 0)
            {
                await guardianInlineIngest.EvaluateGpsAlertAsync(
                    connection, tenantId.Value, dto.VehicleId, eventType,
                    dto.Latitude, dto.Longitude, dto.Speed, message, timestamp, cancellationToken);
            }
        }

        return alertId;
    }

    private static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000;
        static double Rad(double d) => d * Math.PI / 180.0;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2))
              * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Sqrt(a));
    }
}
