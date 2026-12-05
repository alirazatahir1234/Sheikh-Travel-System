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
        var rows = await connection.QueryAsync<ImmobilizationCommandDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                ic.Id, ic.TenantId, ic.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(ic.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ic.GpsDeviceId, ic.CommandType, ic.Status, ic.RequestedBy, ic.AuthorizedBy,
                ic.Reason, ic.VerifiedStationary, ic.SpeedAtRequest, ic.IgnitionAtRequest,
                ic.RejectionReason, ic.RequestedAt, ic.ExecutedAt, ic.AcknowledgedAt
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

        var hasFreshTelemetry = live.Speed.HasValue
            && live.LastUpdate.HasValue
            && live.LastUpdate.Value >= DateTime.UtcNow.AddMinutes(-5);
        var isStationary = hasFreshTelemetry && live.Speed!.Value <= MaxStationarySpeedKmh;
        var blockedForSafety = commandType == "engineStop" && !isStationary;

        var status = !blockedForSafety
            ? "Queued"
            : (!hasFreshTelemetry ? "BlockedUnverified" : "BlockedMoving");

        string? rejectionReason = !blockedForSafety
            ? null
            : (!hasFreshTelemetry
                ? "Safety block: no fresh GPS speed telemetry within the last 5 minutes. Remote engine cutoff requires verified stationary status."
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
                AuthorizedBy = blockedForSafety ? null : actor,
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
                Action = blockedForSafety ? "ImmobilizationBlockedMoving" : $"ImmobilizationQueued:{commandType}",
                Actor = actor,
                Details = rejectionReason ?? $"Command #{cmdId} ({commandType}) queued safely (stationary={isStationary})."
            },
            cancellationToken: ct));

        return new ImmobilizationCommandDto(
            cmdId, tenantId, request.VehicleId, live.VehicleName, live.PlateNumber, live.GpsDeviceId,
            commandType, status, actor, blockedForSafety ? null : actor, request.Reason,
            isStationary, live.Speed, live.Ignition, rejectionReason, DateTime.UtcNow, null, null);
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
            WHERE Id = @Id AND IsDeleted = 0 AND Status IN (N'Queued', N'Sent')
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { Id = commandId, TenantId = tenantId }, cancellationToken: ct));

        return affected > 0;
    }

    private sealed record VehicleLookupRow(string Name, string RegistrationNumber, int? GpsDeviceId);
    private sealed record LiveVehicleRow(int VehicleId, string VehicleName, string PlateNumber, int? GpsDeviceId, decimal? Speed, bool? Ignition, DateTime? LastUpdate);
}
