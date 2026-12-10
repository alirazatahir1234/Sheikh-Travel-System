using System.Collections.Concurrent;
using System.Data;
using Dapper;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Drivers.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;

namespace SheikhTravelSystem.Infrastructure.Traccar;

public sealed class TraccarSyncOrchestrator(
    ITraccarClient traccar,
    IServiceScopeFactory scopeFactory,
    ITraccarSyncState syncState,
    IOptions<TraccarOptions> options,
    ILogger<TraccarSyncOrchestrator> logger) : ITraccarSyncOrchestrator
{
    // Shared by background and manual sync; advanced only for accepted (or failed-with-exception) positions.
    private readonly TraccarPositionWatermark _watermark = new();
    private readonly ConcurrentDictionary<int, DateTime> _lastEventSync = new();

    private bool IsTraccarActive => options.Value.Enabled && options.Value.IsConfigured;

    private string TraccarInactiveReason =>
        !options.Value.Enabled
            ? "Traccar sync is disabled."
            : !options.Value.IsConfigured
                ? "Traccar BaseUrl is not configured."
                : "";

    public async Task<TraccarSyncRunResult> RunManualSyncAsync(CancellationToken ct = default)
    {
        syncState.MarkRunning(true);
        try
        {
            var jobs = new List<TraccarSyncJobResult>();
            jobs.Add((await SyncDevicesAsync(ct)).Jobs[0]);
            jobs.Add((await SyncPositionsAsync(ct)).Jobs[0]);
            jobs.Add((await SyncEventsAsync(ct)).Jobs[0]);
            return new TraccarSyncRunResult(DateTime.UtcNow, jobs);
        }
        finally
        {
            syncState.MarkRunning(false);
        }
    }

    public async Task<TraccarSyncRunResult> SyncTrackerAsync(int gpsDeviceId, CancellationToken ct = default)
    {
        if (!IsTraccarActive)
            return SingleJob("tracker", 0, 0, 0, 0, TraccarInactiveReason);

        using var scope = scopeFactory.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        var telemetryUpdater = scope.ServiceProvider.GetRequiredService<IGpsDeviceTelemetryUpdater>();
        using var connection = dbFactory.CreateConnection();

        var device = await connection.QueryFirstOrDefaultAsync<(int Id, int? TraccarDeviceId, int? VehicleId)>(
            new CommandDefinition(
                "SELECT Id, TraccarDeviceId, VehicleId FROM GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                new { Id = gpsDeviceId },
                cancellationToken: ct));

        if (device.Id == 0 || !device.TraccarDeviceId.HasValue)
            return SingleJob("tracker", 0, 0, 0, 0, "Tracker is not linked to Traccar.");

        var traccarDeviceId = device.TraccarDeviceId.Value;
        var traccarDevice = await traccar.GetDeviceByIdAsync(traccarDeviceId, ct);
        if (traccarDevice is null)
            return SingleJob("tracker", 0, 0, 0, 0, "Device not found on Traccar server.");

        var lastSeen = traccarDevice.LastUpdate?.ToUniversalTime();
        // Fill Phone from Traccar only when SheikhGo has neither Phone nor SimNumber — never overwrite.
        var traccarPhone = string.IsNullOrWhiteSpace(traccarDevice.Phone) ? null : traccarDevice.Phone.Trim();
        await ClearTraccarDeviceIdFromOthersAsync(connection, traccarDeviceId, gpsDeviceId, ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDevices SET
                Name = @Name, IsActive = @IsActive, LastSeenAt = COALESCE(@LastSeenAt, LastSeenAt),
                Phone = CASE
                    WHEN @Phone IS NOT NULL
                         AND (Phone IS NULL OR LTRIM(RTRIM(Phone)) = N'')
                         AND (SimNumber IS NULL OR LTRIM(RTRIM(SimNumber)) = N'')
                    THEN @Phone ELSE Phone END,
                LastSyncAt = GETUTCDATE(), UpdatedAt = GETUTCDATE()
            WHERE Id = @Id
            """,
            new
            {
                Id = gpsDeviceId,
                traccarDevice.Name,
                IsActive = !traccarDevice.Disabled,
                LastSeenAt = lastSeen,
                Phone = traccarPhone
            },
            cancellationToken: ct));

        var positions = await traccar.GetLivePositionsAsync(ct);
        var pos = positions.FirstOrDefault(p => p.DeviceId == traccarDeviceId);
        var telemetryUpdated = 0;

        if (pos is not null)
        {
            var speedKmh = (decimal)(pos.Speed * 1.852);
            var movingThreshold = options.Value.MovingSpeedKmh > 0
                ? options.Value.MovingSpeedKmh
                : GpsFleetStatusBuckets.DefaultMovingSpeedKmh;
            // Prefer device ACC/ignition; motion must not force Ignition Off for UI/VCL.
            var ignition = GpsTelemetryNormalizer.ResolveIgnition(
                pos.Attributes.Ignition, pos.Attributes.Motion, speedKmh, movingThreshold);
            var clearSticky = GpsTelemetryNormalizer.ShouldClearStickyIgnition(
                pos.Attributes.Ignition, pos.Attributes.Motion, speedKmh, movingThreshold);
            var battery = pos.Attributes.BatteryLevel;
            var rssi = pos.Attributes.Rssi;
            var recordedAt = pos.FixTime.ToUniversalTime();

            if (device.VehicleId.HasValue)
            {
                var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
                var dto = GpsObdTelemetryMapper.ApplyTraccarObd(new IngestPositionDto(
                    VehicleId: device.VehicleId.Value,
                    DriverId: null,
                    BookingId: null,
                    GpsDeviceId: gpsDeviceId,
                    Latitude: pos.Latitude,
                    Longitude: pos.Longitude,
                    Speed: speedKmh,
                    Heading: pos.Course,
                    Altitude: pos.Altitude,
                    Ignition: ignition,
                    FuelLevel: pos.Attributes.Fuel,
                    BatteryLevel: battery,
                    GsmSignal: rssi,
                    // Traccar reports totalDistance in meters; convert to km for storage/display.
                    TotalDistanceKm: pos.Attributes.TotalDistance.HasValue ? pos.Attributes.TotalDistance / 1000m : null,
                    Address: pos.Address,
                    AlarmType: pos.Attributes.Alarm,
                    Temperature: pos.Attributes.ResolvedTemperature), pos.Attributes);

                try
                {
                    var source = TraccarPositionIngestMapper.ToSourceContext(pos, movingThreshold);
                    if (await TraccarTrustedIngest.SendAsync(mediator, dto, source, ct))
                        telemetryUpdated = 1;
                    else
                        logger.LogWarning("Tracker sync position rejected by ingest scope for device {Id}", gpsDeviceId);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to ingest position during tracker sync for device {Id}", gpsDeviceId);
                }
            }
            else
            {
                try
                {
                    await telemetryUpdater.UpdateAsync(
                        connection, gpsDeviceId, recordedAt, ignition, speedKmh, battery, rssi,
                        clearStickyIgnition: clearSticky, cancellationToken: ct);
                    telemetryUpdated = 1;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed telemetry update during tracker sync for device {Id}", gpsDeviceId);
                }
            }
        }

        return new TraccarSyncRunResult(DateTime.UtcNow, [
            new TraccarSyncJobResult("tracker", 1, telemetryUpdated > 0 ? 1 : 0, 1, 0)
        ]);
    }

    public async Task<TraccarSyncRunResult> SyncDevicesAsync(CancellationToken ct = default)
    {
        if (!IsTraccarActive)
            return SingleJob("devices", 0, 0, 0, 0, TraccarInactiveReason);

        try
        {
            var traccarDevices = await traccar.GetDevicesAsync(ct);
            if (traccarDevices.Count == 0)
            {
                var empty = SingleJob("devices", 0, 0, 0, 0);
                syncState.RecordJobComplete("devices", empty.Jobs[0]);
                return empty;
            }

            using var scope = scopeFactory.CreateScope();
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
            using var connection = dbFactory.CreateConnection();

            int imported = 0, updated = 0, skipped = 0, failed = 0;

            foreach (var td in traccarDevices)
            {
                try
                {
                    var isActive = !td.Disabled;
                    var lastSeen = td.LastUpdate?.ToUniversalTime();

                    // Match by IMEI/UniqueId only — phone/SIM must never be required for identity.
                    // More than one active row may carry the IMEI (tracker re-registered under another
                    // company); pick one instead of throwing, which used to abort the whole run.
                    var imeiRows = (await connection.QueryAsync<TraccarDeviceLinkResolver.ImeiRow>(
                        new CommandDefinition(
                            "SELECT Id AS GpsDeviceId, TraccarDeviceId, VehicleId, LastSeenAt FROM GpsDevices WHERE UniqueId = @UniqueId AND IsDeleted = 0",
                            new { td.UniqueId },
                            cancellationToken: ct))).ToList();
                    var existing = TraccarDeviceLinkResolver.PreferForImei(td.Id, imeiRows);
                    if (imeiRows.Count > 1)
                    {
                        logger.LogWarning(
                            "Traccar device sync: IMEI {UniqueId} is active on {Count} GpsDevices rows ({Ids}); syncing Traccar device {TraccarDeviceId} to GpsDevice {GpsDeviceId}",
                            td.UniqueId, imeiRows.Count, string.Join(",", imeiRows.Select(r => r.GpsDeviceId)), td.Id, existing!.Value.GpsDeviceId);
                    }

                    var phone = string.IsNullOrWhiteSpace(td.Phone) ? null : td.Phone.Trim();

                    if (existing is null)
                    {
                        // Claim Traccar id before insert so two rows never share it (position sync key).
                        await ClearTraccarDeviceIdFromOthersAsync(connection, td.Id, keepGpsDeviceId: null, ct);

                        await connection.ExecuteAsync(new CommandDefinition("""
                            INSERT INTO GpsDevices (UniqueId, Name, TraccarDeviceId, Phone, IsActive, LastSeenAt, CreatedAt, IsDeleted)
                            VALUES (@UniqueId, @Name, @TraccarDeviceId, @Phone, @IsActive, @LastSeenAt, GETUTCDATE(), 0)
                            """,
                            new { td.UniqueId, td.Name, TraccarDeviceId = td.Id, Phone = phone, IsActive = isActive, LastSeenAt = lastSeen },
                            cancellationToken: ct));
                        imported++;
                    }
                    else if (existing.Value.TraccarDeviceId != td.Id)
                    {
                        await ClearTraccarDeviceIdFromOthersAsync(connection, td.Id, existing.Value.GpsDeviceId, ct);

                        await connection.ExecuteAsync(new CommandDefinition("""
                            UPDATE GpsDevices SET TraccarDeviceId = @TraccarDeviceId, Name = @Name, IsActive = @IsActive,
                                LastSeenAt = COALESCE(@LastSeenAt, LastSeenAt),
                                Phone = CASE
                                    WHEN @Phone IS NOT NULL
                                         AND (Phone IS NULL OR LTRIM(RTRIM(Phone)) = N'')
                                         AND (SimNumber IS NULL OR LTRIM(RTRIM(SimNumber)) = N'')
                                    THEN @Phone ELSE Phone END,
                                UpdatedAt = GETUTCDATE()
                            WHERE Id = @Id
                            """,
                            new { TraccarDeviceId = td.Id, Name = td.Name, Phone = phone, IsActive = isActive, LastSeenAt = lastSeen, Id = existing.Value.GpsDeviceId },
                            cancellationToken: ct));
                        updated++;
                    }
                    else
                    {
                        // Same Traccar id already linked — still clear any accidental duplicate holders.
                        await ClearTraccarDeviceIdFromOthersAsync(connection, td.Id, existing.Value.GpsDeviceId, ct);

                        await connection.ExecuteAsync(new CommandDefinition("""
                            UPDATE GpsDevices SET Name = @Name, IsActive = @IsActive,
                                LastSeenAt = COALESCE(@LastSeenAt, LastSeenAt),
                                Phone = CASE
                                    WHEN @Phone IS NOT NULL
                                         AND (Phone IS NULL OR LTRIM(RTRIM(Phone)) = N'')
                                         AND (SimNumber IS NULL OR LTRIM(RTRIM(SimNumber)) = N'')
                                    THEN @Phone ELSE Phone END,
                                UpdatedAt = GETUTCDATE()
                            WHERE Id = @Id
                            """,
                            new { Name = td.Name, Phone = phone, IsActive = isActive, LastSeenAt = lastSeen, Id = existing.Value.GpsDeviceId },
                            cancellationToken: ct));
                        skipped++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One bad device must not stop the others from syncing.
                    failed++;
                    logger.LogWarning(ex, "Traccar device sync failed for Traccar device {TraccarDeviceId} (IMEI {UniqueId})", td.Id, td.UniqueId);
                }
            }

            var result = SingleJob("devices", traccarDevices.Count, imported, updated, skipped,
                failed == 0 ? null : $"{failed} device(s) failed to sync; see log.");
            syncState.RecordJobComplete("devices", result.Jobs[0]);
            logger.LogDebug("Traccar device sync: imported {Imported}, updated {Updated}, skipped {Skipped}",
                imported, updated, skipped);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Traccar device sync failed");
            var failed = SingleJob("devices", 0, 0, 0, 0, ex.Message);
            syncState.RecordJobComplete("devices", failed.Jobs[0]);
            return failed;
        }
    }

    public async Task<TraccarSyncRunResult> SyncPositionsAsync(CancellationToken ct = default)
    {
        if (!IsTraccarActive)
            return SingleJob("positions", 0, 0, 0, 0, TraccarInactiveReason);

        syncState.MarkRunning(true);
        try
        {
            var positions = await traccar.GetLivePositionsAsync(ct);
            if (positions.Count == 0)
            {
                ApplyAdaptiveInterval([]);
                var empty = SingleJob("positions", 0, 0, 0, 0);
                syncState.RecordJobComplete("positions", empty.Jobs[0]);
                return empty;
            }

            using var scope = scopeFactory.CreateScope();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
            var telemetryUpdater = scope.ServiceProvider.GetRequiredService<IGpsDeviceTelemetryUpdater>();
            var guardianInline = scope.ServiceProvider.GetRequiredService<IGuardianInlineIngestService>();
            using var connection = dbFactory.CreateConnection();

            // Vehicles with an immobilization command still awaiting the device: only their positions are
            // checked for the tracker's relay state (one query per sync, not per position).
            var vehiclesAwaitingImmobilization = await LoadVehiclesAwaitingImmobilizationAsync(connection, ct);

            // PreferCanonical: duplicate TraccarDeviceId must not throw (ToDictionary crash stopped all live ingest).
            var deviceRows = await connection.QueryAsync<(int TraccarDeviceId, int GpsDeviceId, int? VehicleId, DateTime? LastSeenAt)>(
                new CommandDefinition(
                    """
                    SELECT TraccarDeviceId, Id AS GpsDeviceId, VehicleId, LastSeenAt
                    FROM GpsDevices
                    WHERE TraccarDeviceId IS NOT NULL AND IsDeleted = 0
                    """,
                    cancellationToken: ct));
            var allDevices = TraccarDeviceLinkResolver.PreferCanonical(
                deviceRows.Select(r => new TraccarDeviceLinkResolver.DeviceLink(
                    r.TraccarDeviceId, r.GpsDeviceId, r.VehicleId, r.LastSeenAt)));

            if (allDevices.Count == 0)
            {
                var none = SingleJob("positions", 0, 0, 0, 0);
                syncState.RecordJobComplete("positions", none.Jobs[0]);
                return none;
            }

            var linkedDevices = allDevices
                .Where(kv => kv.Value.VehicleId.HasValue)
                .ToDictionary(kv => kv.Key, kv => (kv.Value.GpsDeviceId, VehicleId: kv.Value.VehicleId!.Value));

            int ingested = 0;
            int rejected = 0;
            int failed = 0;
            int failedPermanently = 0;
            int telemetryOnly = 0;
            int heartbeats = 0;
            var adaptiveSamples = new List<TraccarAdaptiveInterval.Sample>(positions.Count);

            foreach (var pos in positions)
            {
                if (!allDevices.TryGetValue(pos.DeviceId, out var device))
                    continue;

                var speedKmh = (decimal)(pos.Speed * 1.852);
                var movingThreshold = options.Value.MovingSpeedKmh > 0
                    ? options.Value.MovingSpeedKmh
                    : GpsFleetStatusBuckets.DefaultMovingSpeedKmh;
                // Prefer device ACC; never invent OFF. Clear sticky ON separately when ACC omitted + settled.
                var ignition = GpsTelemetryNormalizer.ResolveIgnition(
                    pos.Attributes.Ignition, pos.Attributes.Motion, speedKmh, movingThreshold);
                var clearSticky = GpsTelemetryNormalizer.ShouldClearStickyIgnition(
                    pos.Attributes.Ignition, pos.Attributes.Motion, speedKmh, movingThreshold);
                adaptiveSamples.Add(new TraccarAdaptiveInterval.Sample(speedKmh, ignition, pos.Attributes.Alarm));

                // Jimi parked keepalives advance serverTime/deviceTime while fixTime stays frozen.
                // Online badge uses VCL.LastUpdate / GpsDevices.LastSeenAt — must follow connectivity, not only GNSS fix.
                var seenAt = MaxUtc(pos.ServerTime, pos.DeviceTime, pos.FixTime);

                if (_watermark.AlreadyProcessed(pos.DeviceId, pos.FixTime))
                {
                    int? heartbeatVehicleId = linkedDevices.TryGetValue(pos.DeviceId, out var linkedHb)
                        ? linkedHb.VehicleId
                        : null;
                    await RefreshConnectivityAsync(
                        connection, device.GpsDeviceId, heartbeatVehicleId, seenAt, ct);
                    heartbeats++;
                    continue;
                }

                var battery = pos.Attributes.BatteryLevel;
                var rssi = pos.Attributes.Rssi;

                if (linkedDevices.TryGetValue(pos.DeviceId, out var linked))
                {
                    var dto = GpsObdTelemetryMapper.ApplyTraccarObd(new IngestPositionDto(
                        VehicleId: linked.VehicleId,
                        DriverId: null,
                        BookingId: null,
                        GpsDeviceId: linked.GpsDeviceId,
                        Latitude: pos.Latitude,
                        Longitude: pos.Longitude,
                        Speed: speedKmh,
                        Heading: pos.Course,
                        Altitude: pos.Altitude,
                        Ignition: ignition,
                        FuelLevel: pos.Attributes.Fuel,
                        BatteryLevel: battery,
                        GsmSignal: rssi,
                        // Traccar reports totalDistance in meters; convert to km for storage/display.
                        TotalDistanceKm: pos.Attributes.TotalDistance.HasValue ? pos.Attributes.TotalDistance / 1000m : null,
                        Address: pos.Address,
                        AlarmType: pos.Attributes.Alarm,
                        Temperature: pos.Attributes.ResolvedTemperature), pos.Attributes);

                    try
                    {
                        var source = TraccarPositionIngestMapper.ToSourceContext(pos, movingThreshold);
                        if (await TraccarTrustedIngest.SendAsync(mediator, dto, source, ct))
                        {
                            await RefreshConnectivityAsync(
                                connection, linked.GpsDeviceId, linked.VehicleId, seenAt, ct);
                            ingested++;
                            _watermark.MarkProcessed(pos.DeviceId, pos.FixTime);
                        }
                        else
                        {
                            // SG-01 Step 6a (H1): a rejected position is not counted as ingested and does not
                            // advance the watermark, so the next sync retries this fix.
                            rejected++;
                        }
                    }
                    catch (Exception ex)
                    {
                        // SG-01 Step 6a: a thrown ingest (often transient: DB timeout, deadlock) does not advance the
                        // watermark; the fix is retried on later polls and only given up after a bounded number of attempts.
                        if (_watermark.RecordFailureAndShouldGiveUp(pos.DeviceId, pos.FixTime))
                        {
                            failedPermanently++;
                            logger.LogError(ex,
                                "Giving up on Traccar position for device {DeviceId} after {Attempts} failed ingest attempts",
                                pos.DeviceId, TraccarPositionWatermark.MaxFailedAttempts);
                        }
                        else
                        {
                            failed++;
                            logger.LogWarning(ex, "Failed to ingest position for Traccar device {DeviceId}; will retry", pos.DeviceId);
                        }
                    }

                    // Guardian immobilization: an accepted position (watermark advanced) that carries the tracker's
                    // relay state can confirm a command still awaiting the device. Never affects ingest counting.
                    if (pos.Attributes.Blocked is bool relayBlocked
                        && vehiclesAwaitingImmobilization.Contains(linked.VehicleId)
                        && _watermark.AlreadyProcessed(pos.DeviceId, pos.FixTime))
                    {
                        await guardianInline.ConfirmImmobilizationFromPositionAsync(
                            connection, linked.VehicleId, relayBlocked, pos.FixTime.ToUniversalTime(), ct);
                    }
                }
                else
                {
                    try
                    {
                        await telemetryUpdater.UpdateAsync(
                            connection, device.GpsDeviceId, seenAt, ignition,
                            speedKmh, battery, rssi,
                            clearStickyIgnition: clearSticky, cancellationToken: ct);
                        _watermark.MarkProcessed(pos.DeviceId, pos.FixTime);
                        telemetryOnly++;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Failed telemetry update for Traccar device {DeviceId}", pos.DeviceId);
                    }
                }
            }

            ApplyAdaptiveInterval(adaptiveSamples);

            var result = new TraccarSyncRunResult(DateTime.UtcNow, [
                new TraccarSyncJobResult("positions", positions.Count, ingested, telemetryOnly + heartbeats, rejected + failed + failedPermanently)
            ]);
            syncState.RecordJobComplete("positions", result.Jobs[0]);
            if (ingested > 0 || telemetryOnly > 0 || heartbeats > 0)
                logger.LogDebug(
                    "Traccar position sync: ingested {Ingested}, telemetry-only {TelemetryOnly}, heartbeats {Heartbeats}",
                    ingested, telemetryOnly, heartbeats);
            if (rejected > 0)
                logger.LogWarning("Traccar position sync: {Rejected} position(s) rejected by ingest scope; will retry", rejected);
            if (failed > 0 || failedPermanently > 0)
                logger.LogWarning(
                    "Traccar position sync: {Failed} position(s) failed and will retry, {GivenUp} given up",
                    failed, failedPermanently);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Traccar position sync failed");
            var failed = SingleJob("positions", 0, 0, 0, 0, ex.Message);
            syncState.RecordJobComplete("positions", failed.Jobs[0]);
            return failed;
        }
        finally
        {
            syncState.MarkRunning(false);
        }
    }

    private void ApplyAdaptiveInterval(IReadOnlyList<TraccarAdaptiveInterval.Sample> samples)
    {
        if (!options.Value.AdaptivePositionSync)
        {
            syncState.SetAdaptivePositionInterval(
                Math.Max(1, options.Value.ResolvedPositionIntervalSeconds),
                TraccarAdaptiveInterval.ReasonDefault);
            logger.LogInformation(
                "Traccar adaptive sync disabled — using fixed interval {Seconds}s (Default). Samples={SampleCount}",
                Math.Max(1, options.Value.ResolvedPositionIntervalSeconds),
                samples.Count);
            return;
        }

        var resolved = TraccarAdaptiveInterval.Resolve(samples, options.Value);
        syncState.SetAdaptivePositionInterval(resolved.IntervalSeconds, resolved.Reason);

        var maxSpeed = samples.Count == 0 ? 0m : samples.Max(s => s.SpeedKmh);
        var ignitionOn = samples.Count(s => s.Ignition == true);
        var ignitionOff = samples.Count(s => s.Ignition == false);
        var ignitionUnknown = samples.Count(s => s.Ignition == null);
        var movingCount = samples.Count(s => s.SpeedKmh >= (options.Value.MovingSpeedKmh > 0 ? options.Value.MovingSpeedKmh : 10m));

        logger.LogInformation(
            "Traccar adaptive position interval → {Seconds}s reason={Reason}. Samples={SampleCount} MaxSpeedKmh={MaxSpeed} Moving={MovingCount} IgnitionOn={IgnitionOn} IgnitionOff={IgnitionOff} IgnitionUnknown={IgnitionUnknown}",
            resolved.IntervalSeconds,
            resolved.Reason,
            samples.Count,
            maxSpeed,
            movingCount,
            ignitionOn,
            ignitionOff,
            ignitionUnknown);
    }

    private static async Task<HashSet<int>> LoadVehiclesAwaitingImmobilizationAsync(IDbConnection connection, CancellationToken ct)
    {
        try
        {
            var ids = await connection.QueryAsync<int>(new CommandDefinition("""
                IF OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NOT NULL
                SELECT DISTINCT VehicleId
                FROM dbo.ImmobilizationCommands
                WHERE IsDeleted = 0
                  AND Status IN (N'Sent', N'QueuedOffline', N'Executed')
                  AND ExecutedAt IS NOT NULL
                  AND ExecutedAt >= DATEADD(HOUR, -6, SYSUTCDATETIME())
                """, cancellationToken: ct));
            return ids.ToHashSet();
        }
        catch (Exception)
        {
            // A missing table or a transient error must never stop position ingest.
            return [];
        }
    }

    public async Task<TraccarSyncRunResult> SyncEventsAsync(CancellationToken ct = default)
    {
        if (!IsTraccarActive)
            return SingleJob("events", 0, 0, 0, 0, TraccarInactiveReason);

        try
        {
            using var scope = scopeFactory.CreateScope();
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
            var alertWriter = scope.ServiceProvider.GetRequiredService<IGpsAlertWriter>();
            var guardianInline = scope.ServiceProvider.GetRequiredService<IGuardianInlineIngestService>();
            using var connection = dbFactory.CreateConnection();

            // Canonicalize first so a duplicate TraccarDeviceId does not double-process events.
            var linkedRows = await connection.QueryAsync<(int TraccarDeviceId, int GpsDeviceId, int? VehicleId, DateTime? LastSeenAt)>(
                new CommandDefinition(
                    """
                    SELECT d.TraccarDeviceId, d.Id AS GpsDeviceId, d.VehicleId, d.LastSeenAt
                    FROM GpsDevices d
                    INNER JOIN Vehicles v ON v.Id = d.VehicleId
                    INNER JOIN Tenants tn ON tn.Id = v.TenantId AND tn.DeletedAt IS NULL
                    WHERE d.TraccarDeviceId IS NOT NULL AND d.VehicleId IS NOT NULL AND d.IsDeleted = 0
                    """,
                    cancellationToken: ct));
            var linked = TraccarDeviceLinkResolver.PreferCanonical(
                    linkedRows.Select(r => new TraccarDeviceLinkResolver.DeviceLink(
                        r.TraccarDeviceId, r.GpsDeviceId, r.VehicleId, r.LastSeenAt)))
                .Select(kv => (kv.Value.TraccarDeviceId, VehicleId: kv.Value.VehicleId!.Value))
                .ToList();

            if (linked.Count == 0)
            {
                var empty = SingleJob("events", 0, 0, 0, 0);
                syncState.RecordJobComplete("events", empty.Jobs[0]);
                return empty;
            }

            int imported = 0;
            int skipped = 0;
            var to = DateTime.UtcNow;
            // Cold-start lookback: short windows miss ignition/geofence/offline bursts after API restarts.
            const int lookbackMinutes = 30;

            foreach (var device in linked)
            {
                var from = _lastEventSync.TryGetValue(device.TraccarDeviceId, out var last)
                    ? last.AddMinutes(-1)
                    : to.AddMinutes(-lookbackMinutes);

                IReadOnlyList<TraccarEvent> events;
                try
                {
                    events = await traccar.GetEventsAsync(device.TraccarDeviceId, from, to, ct: ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to fetch Traccar events for device {DeviceId}", device.TraccarDeviceId);
                    continue;
                }

                foreach (var ev in events.OrderBy(e => e.EventTime))
                {
                    var externalId = $"traccar:{ev.Id}";
                    var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                        @"SELECT CASE WHEN EXISTS(
                            SELECT 1 FROM GpsAlertEvents WHERE ExternalEventId = @ExternalEventId AND IsDeleted = 0
                          ) THEN 1 ELSE 0 END",
                        new { ExternalEventId = externalId },
                        cancellationToken: ct));

                    // Device ACK for engineStop/Resume — clear false timeouts (noise for alert table).
                    if (string.Equals(ev.Type, "commandResult", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!exists)
                        {
                            var resultText = ev.Attributes?.Result;
                            var cmdId = await connection.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
                                """
                                SELECT TOP 1 c.Id
                                FROM GpsDeviceCommands c
                                INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId AND d.IsDeleted = 0
                                WHERE d.TraccarDeviceId = @TraccarDeviceId
                                  AND c.IsDeleted = 0
                                  AND c.Status IN (N'sent', N'pending', N'timeout')
                                  AND c.CommandType IN (N'engineStop', N'engineResume', N'restart', N'positionSingle', N'relayOn', N'relayOff')
                                ORDER BY c.RequestedAt DESC
                                """,
                                new { TraccarDeviceId = device.TraccarDeviceId },
                                cancellationToken: ct));

                            if (cmdId is > 0)
                            {
                                await connection.ExecuteAsync(new CommandDefinition(
                                    """
                                    UPDATE GpsDeviceCommands
                                    SET Status = N'acknowledged',
                                        CompletedAt = SYSUTCDATETIME(),
                                        ErrorMessage = NULL,
                                        UpdatedAt = SYSUTCDATETIME()
                                    WHERE Id = @Id;

                                    INSERT INTO GpsCommandResponses (CommandId, Source, ResponseText, ReceivedAt, CreatedAt)
                                    VALUES (@Id, N'traccar', @ResultText, @EventTime, SYSUTCDATETIME());
                                    """,
                                    new
                                    {
                                        Id = cmdId.Value,
                                        ResultText = resultText ?? "(commandResult)",
                                        EventTime = ev.EventTime.ToUniversalTime()
                                    },
                                    cancellationToken: ct));
                            }

                            // Also correlate Traccar device execution ACK to Guardian ImmobilizationCommands (Executed vs Sent).
                            var hasImmobTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                                "SELECT CASE WHEN OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NOT NULL THEN 1 ELSE 0 END",
                                cancellationToken: ct)) == 1;
                            if (hasImmobTable)
                            {
                                var hasResultCol = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                                    "SELECT CASE WHEN COL_LENGTH('dbo.ImmobilizationCommands', 'DeviceResultText') IS NOT NULL THEN 1 ELSE 0 END",
                                    cancellationToken: ct)) == 1;

                                // Traccar's commandResult carries no command id, so the reply is matched to the closest
                                // preceding send for this device (60 s tolerance for clock differences). Sent and
                                // QueuedOffline both await the device.
                                var eventTimeUtc = ev.EventTime.ToUniversalTime();
                                var immobRow = await connection.QueryFirstOrDefaultAsync<(long Id, int TenantId, int VehicleId, string CommandType)?>(
                                    new CommandDefinition("""
                                        SELECT TOP 1 ic.Id, ic.TenantId, ic.VehicleId, ic.CommandType
                                        FROM dbo.ImmobilizationCommands ic
                                        INNER JOIN dbo.GpsDevices d ON d.Id = ic.GpsDeviceId AND d.IsDeleted = 0
                                        WHERE d.TraccarDeviceId = @TraccarDeviceId
                                          AND ic.IsDeleted = 0
                                          AND ic.Status IN (N'Sent', N'QueuedOffline')
                                          AND (ic.ExecutedAt IS NULL OR ic.ExecutedAt <= DATEADD(SECOND, 60, @EventTime))
                                        ORDER BY ic.ExecutedAt DESC, ic.Id DESC
                                        """, new { TraccarDeviceId = device.TraccarDeviceId, EventTime = eventTimeUtc }, cancellationToken: ct));

                                if (immobRow is not null)
                                {
                                    var newStatus = GuardianImmobilizationPolicy.ClassifyDeviceResult(resultText);
                                    var updateImmobSql = hasResultCol
                                        ? """
                                          UPDATE dbo.ImmobilizationCommands
                                          SET Status = @NewStatus,
                                              AcknowledgedAt = @EventTime,
                                              DeviceResultText = @ResultText
                                          WHERE Id = @Id AND TenantId = @TenantId AND Status IN (N'Sent', N'QueuedOffline')
                                          """
                                        : """
                                          UPDATE dbo.ImmobilizationCommands
                                          SET Status = @NewStatus,
                                              AcknowledgedAt = @EventTime
                                          WHERE Id = @Id AND TenantId = @TenantId AND Status IN (N'Sent', N'QueuedOffline')
                                          """;

                                    var immobUpdated = await connection.ExecuteAsync(new CommandDefinition(
                                        updateImmobSql,
                                        new
                                        {
                                            immobRow.Value.Id,
                                            immobRow.Value.TenantId,
                                            NewStatus = newStatus,
                                            EventTime = eventTimeUtc,
                                            ResultText = resultText ?? "(commandResult)"
                                        },
                                        cancellationToken: ct));

                                    if (immobUpdated > 0)
                                    {
                                        var executed = newStatus == GuardianImmobilizationPolicy.Executed;
                                        await connection.ExecuteAsync(new CommandDefinition("""
                                            IF OBJECT_ID('dbo.SecurityAuditLogs', 'U') IS NOT NULL
                                            INSERT INTO dbo.SecurityAuditLogs (TenantId, VehicleId, Action, Actor, Details)
                                            VALUES (@TenantId, @VehicleId, @Action, N'traccar-device', @Details)
                                            """,
                                            new
                                            {
                                                immobRow.Value.TenantId,
                                                immobRow.Value.VehicleId,
                                                Action = executed ? "ImmobilizationExecuted" : "ImmobilizationRejected",
                                                Details = executed
                                                    ? $"Device confirmed {immobRow.Value.CommandType} (Command #{immobRow.Value.Id}): {resultText ?? "OK"}"
                                                    : $"Device rejected {immobRow.Value.CommandType} (Command #{immobRow.Value.Id}): {resultText ?? "(no text)"}"
                                            },
                                            cancellationToken: ct));

                                        await guardianInline.NotifyImmobilizationStateAsync(
                                            connection, immobRow.Value.TenantId, immobRow.Value.Id, newStatus, ct);
                                    }
                                }
                            }

                            // Marker row so we do not re-apply this commandResult.
                            await alertWriter.InsertAsync(
                                connection,
                                device.VehicleId,
                                ev.Latitude ?? 0,
                                ev.Longitude ?? 0,
                                0,
                                "command_result",
                                resultText ?? "commandResult",
                                ev.EventTime.ToUniversalTime(),
                                externalEventId: externalId,
                                cancellationToken: ct);
                        }

                        skipped++;
                        continue;
                    }

                    if (exists)
                    {
                        skipped++;
                        continue;
                    }

                    // ACC edge — update display ignition once per event (before alert insert).
                    if (string.Equals(ev.Type, "ignitionOn", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ev.Type, "ignitionOff", StringComparison.OrdinalIgnoreCase))
                    {
                        var accOn = string.Equals(ev.Type, "ignitionOn", StringComparison.OrdinalIgnoreCase);
                        await connection.ExecuteAsync(new CommandDefinition(
                            """
                            UPDATE d SET
                                LastIgnition = @Ignition,
                                UpdatedAt = SYSUTCDATETIME()
                            FROM GpsDevices d
                            WHERE d.TraccarDeviceId = @TraccarDeviceId AND d.IsDeleted = 0;

                            UPDATE vcl SET
                                Ignition = @Ignition
                            FROM VehicleCurrentLocation vcl
                            INNER JOIN GpsDevices d ON d.VehicleId = vcl.VehicleId AND d.IsDeleted = 0
                            WHERE d.TraccarDeviceId = @TraccarDeviceId;
                            """,
                            new
                            {
                                TraccarDeviceId = device.TraccarDeviceId,
                                Ignition = accOn
                            },
                            cancellationToken: ct));
                    }

                    var eventType = TraccarAlertEventMapper.MapEventType(ev.Type, ev.Attributes?.Alarm);
                    if (eventType is null)
                    {
                        skipped++;
                        continue;
                    }

                    var message = TraccarAlertEventMapper.FormatMessage(eventType);
                    var timestamp = ev.EventTime.ToUniversalTime();

                    if (string.Equals(eventType, TraccarHarshEventMapper.HarshBraking, StringComparison.OrdinalIgnoreCase))
                    {
                        var recentHarsh = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                            @"SELECT CASE WHEN EXISTS(
                                SELECT 1 FROM GpsAlertEvents
                                WHERE VehicleId = @VehicleId AND EventType = @EventType AND IsDeleted = 0
                                  AND Timestamp > DATEADD(MINUTE, -@Minutes, @Timestamp)
                              ) THEN 1 ELSE 0 END",
                            new
                            {
                                device.VehicleId,
                                EventType = TraccarHarshEventMapper.HarshBraking,
                                Minutes = GpsHarshBrakingAlertDispatch.DedupMinutes,
                                Timestamp = timestamp
                            },
                            cancellationToken: ct));
                        if (recentHarsh)
                        {
                            skipped++;
                            continue;
                        }
                    }

                    var alertId = await alertWriter.InsertAsync(
                        connection,
                        device.VehicleId,
                        ev.Latitude ?? 0,
                        ev.Longitude ?? 0,
                        (decimal)(ev.SpeedKnots.HasValue ? ev.SpeedKnots.Value * 1.852 : 0),
                        eventType,
                        message,
                        timestamp,
                        externalEventId: externalId,
                        cancellationToken: ct);
                    if (alertId <= 0)
                    {
                        skipped++;
                        continue;
                    }

                    imported++;

                    // Parked ACC edges often arrive with a frozen fixTime, so position sync treats them as
                    // heartbeats and never sees the change. This event is then the only signal: notify here.
                    if (GpsIgnitionAlertDispatch.IsIgnitionEvent(eventType)
                        && GpsIgnitionAlertDispatch.IsFreshEnough(timestamp, DateTime.UtcNow))
                    {
                        try
                        {
                            if (!await GpsIgnitionAlertDispatch.HasRecentSameAsync(
                                    connection, device.VehicleId, eventType, timestamp, excludeAlertId: alertId, ct))
                            {
                                await GpsIgnitionAlertDispatch.DispatchAsync(
                                    scope.ServiceProvider.GetRequiredService<INotificationDecisionEngine>(),
                                    connection,
                                    device.VehicleId,
                                    alertId,
                                    ignitionOn: string.Equals(eventType, GpsIgnitionAlertDispatch.IgnitionOn, StringComparison.OrdinalIgnoreCase),
                                    ct,
                                    router: scope.ServiceProvider.GetRequiredService<INotificationRouter>(),
                                    eventTimeUtc: timestamp);
                            }
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex,
                                "Ignition notification failed for alert {AlertId} vehicle {VehicleId}",
                                alertId, device.VehicleId);
                        }
                    }

                    if (string.Equals(eventType, TraccarHarshEventMapper.HarshBraking, StringComparison.OrdinalIgnoreCase))
                    {
                        var decisionEngine = scope.ServiceProvider.GetRequiredService<INotificationDecisionEngine>();
                        var speedKmh = (decimal)(ev.SpeedKnots.HasValue ? ev.SpeedKnots.Value * 1.852 : 0);
                        try
                        {
                            await GpsHarshBrakingAlertDispatch.DispatchIfAllowedAsync(
                                decisionEngine,
                                connection,
                                device.VehicleId,
                                alertId,
                                speedKmh,
                                tenantId: null,
                                cancellationToken: ct);
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex,
                                "Harsh braking notification failed for alert {AlertId} vehicle {VehicleId}",
                                alertId, device.VehicleId);
                        }
                    }

                    // Power cut, tow, tamper, low battery and device alarms that arrive only as a Traccar event.
                    if (GpsAlertNotifyDispatch.Handles(eventType))
                    {
                        try
                        {
                            var rawAlarm = string.Equals(eventType, "alarm", StringComparison.OrdinalIgnoreCase)
                                ? ev.Attributes?.Alarm?.Trim()
                                : null;
                            await GpsAlertNotifyDispatch.DispatchAsync(
                                scope.ServiceProvider.GetRequiredService<INotificationDecisionEngine>(),
                                connection,
                                tenantId: null,
                                device.VehicleId,
                                alertId,
                                eventType,
                                string.IsNullOrWhiteSpace(rawAlarm) ? message : $"Device alarm ({rawAlarm})",
                                timestamp,
                                ct,
                                smsEvent: string.IsNullOrWhiteSpace(rawAlarm) ? null : $"Tracker alarm: {rawAlarm}");
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex,
                                "Notification failed for alert {AlertId} ({EventType}) vehicle {VehicleId}",
                                alertId, eventType, device.VehicleId);
                        }
                    }

                    if (DriverTelematicsEnforcementPolicy.ShouldCreateViolation(eventType))
                    {
                        var enforcement = scope.ServiceProvider.GetRequiredService<IDriverTelematicsEnforcementService>();
                        try
                        {
                            await enforcement.ProcessAlertAsync(connection, alertId, ct);
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex,
                                "Telematics enforcement failed for alert {AlertId} ({EventType})",
                                alertId, eventType);
                        }
                    }
                }

                _lastEventSync[device.TraccarDeviceId] = to;
            }

            var result = SingleJob("events", linked.Count, imported, 0, skipped);
            syncState.RecordJobComplete("events", result.Jobs[0]);
            if (imported > 0)
                logger.LogDebug("Traccar event sync: imported {Imported}, skipped {Skipped}", imported, skipped);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Traccar event sync failed");
            var failed = SingleJob("events", 0, 0, 0, 0, ex.Message);
            syncState.RecordJobComplete("events", failed.Jobs[0]);
            return failed;
        }
    }

    /// <summary>
    /// Ensures at most one active GpsDevices row owns a TraccarDeviceId (IMEI sync key).
    /// Clears the id from other rows — does not delete devices or history.
    /// </summary>
    private static Task ClearTraccarDeviceIdFromOthersAsync(
        IDbConnection connection,
        int traccarDeviceId,
        int? keepGpsDeviceId,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDevices
            SET TraccarDeviceId = NULL, UpdatedAt = GETUTCDATE()
            WHERE TraccarDeviceId = @TraccarDeviceId
              AND IsDeleted = 0
              AND (@KeepId IS NULL OR Id <> @KeepId)
            """,
            new { TraccarDeviceId = traccarDeviceId, KeepId = keepGpsDeviceId },
            cancellationToken: ct));

    /// <summary>
    /// Advances LastSeenAt / VCL.LastUpdate from Traccar server/device time so parked
    /// keepalives (frozen fixTime) stay Online. Does not move lat/lng.
    /// </summary>
    private static async Task RefreshConnectivityAsync(
        IDbConnection connection,
        int gpsDeviceId,
        int? vehicleId,
        DateTime seenAtUtc,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDevices
            SET LastSeenAt = CASE
                    WHEN LastSeenAt IS NULL OR LastSeenAt < @SeenAt THEN @SeenAt
                    ELSE LastSeenAt
                END,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @GpsDeviceId AND IsDeleted = 0
            """,
            new { GpsDeviceId = gpsDeviceId, SeenAt = seenAtUtc },
            cancellationToken: ct));

        if (!vehicleId.HasValue)
            return;

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE VehicleCurrentLocation
            SET LastUpdate = CASE
                    WHEN LastUpdate < @SeenAt THEN @SeenAt
                    ELSE LastUpdate
                END,
                -- Parked Jimi keepalives often lack sat/accuracy; clear sticky invalid from prior LBS heuristic.
                IsGpsValid = CASE
                    WHEN IsGpsValid = 0 AND ISNULL(Speed, 0) < 10 THEN CAST(1 AS BIT)
                    ELSE IsGpsValid
                END
            WHERE VehicleId = @VehicleId
            """,
            new { VehicleId = vehicleId.Value, SeenAt = seenAtUtc },
            cancellationToken: ct));
    }

    private static DateTime MaxUtc(params DateTime[] values)
    {
        var max = DateTime.MinValue;
        foreach (var v in values)
        {
            var utc = v.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(v, DateTimeKind.Utc)
                : v.ToUniversalTime();
            if (utc > max)
                max = utc;
        }

        return max;
    }

    private static TraccarSyncRunResult SingleJob(
        string job, int processed, int imported, int updated, int skipped, string? error = null) =>
        new(DateTime.UtcNow, [new TraccarSyncJobResult(job, processed, imported, updated, skipped, error)]);
}
