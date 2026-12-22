using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianSecurityRepository(
    IDbConnectionFactory dbFactory,
    IGuardianRiskScorer riskScorer,
    ITenantTimeZoneResolver timeZoneResolver) : IGuardianSecurityRepository
{
    private const int ActiveCaseGroupingWindowMinutes = 60;

    private static readonly HashSet<string> SupportedLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "en", "ur", "ur-Latn", "ar"
    };

    private static readonly HashSet<string> TamperEventTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "power_disconnection",
        "device_tamper",
        "device_offline",
        "low_backup_battery",
        "gps_signal_loss",
        "towing"
    };

    public async Task<GuardianOverviewDto> GetOverviewAsync(int? tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();

        var vehicles = (await connection.QueryAsync<GuardianVehicleSummaryDto>(new CommandDefinition("""
            SELECT
                v.Id AS VehicleId,
                v.TenantId,
                v.Name AS VehicleName,
                v.RegistrationNumber AS PlateNumber,
                gd.UniqueId AS TrackerImei,
                gd.Model AS TrackerModel,
                CASE WHEN gd.LastSeenAt IS NOT NULL AND gd.LastSeenAt > DATEADD(minute, -30, GETUTCDATE())
                     THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsOnline,
                gd.LastSeenAt,
                vcl.Ignition,
                vcl.Speed,
                vcl.Latitude,
                vcl.Longitude,
                CAST(ISNULL(vsp.IsArmed, 0) AS BIT) AS IsArmed,
                ISNULL(vsp.ArmMode, N'Manual') AS ArmMode,
                ISNULL(vsp.ArmingMode, N'ManualDisarmed') AS ArmingMode,
                ISNULL(vsp.AutoArmDelayMinutes, 10) AS AutoArmDelayMinutes,
                vsp.AutoArmAt,
                ISNULL(vsp.CurrentSecurityStatus, N'Protected') AS SecurityStatus,
                ISNULL(vsp.LastRiskScore, 0) AS LastRiskScore,
                vsp.LastEvaluatedAt,
                (SELECT COUNT(1) FROM dbo.SecurityAlerts sa
                 WHERE sa.VehicleId = v.Id AND sa.IsDeleted = 0 AND sa.Status = N'Active') AS ActiveAlertCount,
                t.Name AS CompanyName
            FROM dbo.Vehicles v
            LEFT JOIN dbo.Tenants t ON t.Id = v.TenantId
            LEFT JOIN dbo.GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            LEFT JOIN dbo.VehicleSecurityProfiles vsp ON vsp.VehicleId = v.Id AND vsp.IsDeleted = 0
            WHERE v.IsDeleted = 0
              AND (@TenantId IS NULL OR v.TenantId = @TenantId)
            ORDER BY
                CASE ISNULL(vsp.CurrentSecurityStatus, N'Protected')
                    WHEN N'Critical' THEN 0
                    WHEN N'Warning' THEN 1
                    ELSE 2
                END,
                ISNULL(vsp.LastRiskScore, 0) DESC,
                v.Name ASC
            """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();

        var activeAlerts = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM dbo.SecurityAlerts
            WHERE IsDeleted = 0 AND Status = N'Active'
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { TenantId = tenantId }, cancellationToken: ct));

        var criticalAlerts = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM dbo.SecurityAlerts
            WHERE IsDeleted = 0 AND Status = N'Active' AND RiskLevel = N'Critical'
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { TenantId = tenantId }, cancellationToken: ct));

        var tamper24h = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM dbo.DeviceTamperEvents
            WHERE IsDeleted = 0 AND OccurredAt >= DATEADD(HOUR, -24, SYSUTCDATETIME())
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { TenantId = tenantId }, cancellationToken: ct));

        var openIncidents = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID('dbo.TheftIncidents', 'U') IS NOT NULL THEN (
                SELECT COUNT(1) FROM dbo.TheftIncidents
                WHERE IsDeleted = 0
                  AND Status IN (N'Open', N'Investigating', N'RecoveryInProgress')
                  AND (@TenantId IS NULL OR TenantId = @TenantId)
            ) ELSE 0 END
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return new GuardianOverviewDto(
            TotalProtectedVehicles: vehicles.Count,
            ArmedVehicles: vehicles.Count(v => v.IsArmed),
            OnlineDevices: vehicles.Count(v => v.IsOnline),
            OfflineDevices: vehicles.Count(v => !string.IsNullOrWhiteSpace(v.TrackerImei) && !v.IsOnline),
            ActiveSecurityAlerts: activeAlerts,
            CriticalAlerts: criticalAlerts,
            TamperEvents24h: tamper24h,
            Vehicles: vehicles,
            OpenTheftIncidents: openIncidents);
    }

    public async Task<VehicleSecurityProfileDto> GetOrCreateProfileAsync(
        int tenantId, int vehicleId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        await EnsureVehicleBelongsToTenantAsync(connection, tenantId, vehicleId, ct);

        var hasParkingCols = await HasColumnAsync(connection, "VehicleSecurityProfiles", "ParkingGeofenceEnabled", ct);
        var hasArmingCols = await HasColumnAsync(connection, "VehicleSecurityProfiles", "ArmingMode", ct);

        var parkingSelect = hasParkingCols
            ? "ParkingGeofenceEnabled, ParkingRadiusMeters, ArmedLatitude, ArmedLongitude, ArmedAt"
            : "CAST(1 AS BIT) AS ParkingGeofenceEnabled, 100 AS ParkingRadiusMeters, "
            + "CAST(NULL AS FLOAT) AS ArmedLatitude, CAST(NULL AS FLOAT) AS ArmedLongitude, "
            + "CAST(NULL AS DATETIME2) AS ArmedAt";
        var armingSelect = hasArmingCols
            ? "ArmingMode, AutoArmDelayMinutes, AutoArmAt, LastAuthorizedDriverId, LastAuthorizedAt"
            : "N'ManualDisarmed' AS ArmingMode, 10 AS AutoArmDelayMinutes, "
            + "CAST(NULL AS DATETIME2) AS AutoArmAt, CAST(NULL AS INT) AS LastAuthorizedDriverId, "
            + "CAST(NULL AS DATETIME2) AS LastAuthorizedAt";

        var selectSql = $"""
            SELECT Id, TenantId, VehicleId, IsArmed, ArmMode, AuthorizedStartHour, AuthorizedEndHour,
                   AlertOnUnauthorizedIgnition, AlertOnUnauthorizedMovement, AlertOnPowerCut,
                   AlertOnGeofenceExit, AlertOnOffline, AlertOnTamper,
                   CurrentSecurityStatus, LastRiskScore, LastEvaluatedAt,
                   {parkingSelect},
                   {armingSelect}
            FROM dbo.VehicleSecurityProfiles
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """;

        var existing = await connection.QueryFirstOrDefaultAsync<VehicleSecurityProfileDto>(new CommandDefinition(
            selectSql, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        if (existing is not null)
            return existing;

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.VehicleSecurityProfiles (TenantId, VehicleId)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @VehicleId)
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return new VehicleSecurityProfileDto(
            id, tenantId, vehicleId, false, "Manual", null, null,
            true, true, true, true, true, true, "Protected", 0, null,
            true, 100, null, null, null,
            GuardianArmingModes.ManualDisarmed, 10, null, null, null);
    }

    public async Task<VehicleSecurityProfileDto> UpsertProfileAsync(
        int tenantId, int vehicleId, UpsertVehicleSecurityProfileDto dto, string actor = "system", CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        await EnsureVehicleBelongsToTenantAsync(connection, tenantId, vehicleId, ct);

        var armMode = string.IsNullOrWhiteSpace(dto.ArmMode) ? "Manual" : dto.ArmMode.Trim();
        var parkingRadius = Math.Clamp(dto.ParkingRadiusMeters <= 0 ? 100 : dto.ParkingRadiusMeters, 25, 5000);
        var hasParkingCols = await HasColumnAsync(connection, "VehicleSecurityProfiles", "ParkingGeofenceEnabled", ct);

        var previous = hasParkingCols
            ? await connection.QueryFirstOrDefaultAsync<(bool IsArmed, double? ArmedLat, double? ArmedLon, DateTime? ArmedAt)?>(new CommandDefinition("""
                SELECT IsArmed, ArmedLatitude AS ArmedLat, ArmedLongitude AS ArmedLon, ArmedAt
                FROM dbo.VehicleSecurityProfiles
                WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
                """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct))
            : await connection.QueryFirstOrDefaultAsync<(bool IsArmed, double? ArmedLat, double? ArmedLon, DateTime? ArmedAt)?>(new CommandDefinition("""
                SELECT IsArmed, CAST(NULL AS FLOAT) AS ArmedLat, CAST(NULL AS FLOAT) AS ArmedLon, CAST(NULL AS DATETIME2) AS ArmedAt
                FROM dbo.VehicleSecurityProfiles
                WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
                """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        double? armedLat = previous?.ArmedLat;
        double? armedLon = previous?.ArmedLon;
        DateTime? armedAt = previous?.ArmedAt;

        if (dto.IsArmed)
        {
            // Capture current GPS coordinates as the automatic parking anchor on arm transition (or if missing).
            if (previous is null || !previous.Value.IsArmed || armedLat is null || armedLon is null)
            {
                var loc = await connection.QueryFirstOrDefaultAsync<(double? Latitude, double? Longitude)?>(new CommandDefinition("""
                    SELECT Latitude, Longitude
                    FROM dbo.VehicleCurrentLocation
                    WHERE VehicleId = @VehicleId
                      AND Latitude IS NOT NULL AND Longitude IS NOT NULL
                      AND NOT (Latitude = 0 AND Longitude = 0)
                    """, new { VehicleId = vehicleId }, cancellationToken: ct));

                if (loc is not null)
                {
                    armedLat = loc.Value.Latitude;
                    armedLon = loc.Value.Longitude;
                }
                armedAt = DateTime.UtcNow;
            }
        }
        else
        {
            armedLat = null;
            armedLon = null;
            armedAt = null;
        }

        if (hasParkingCols)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM dbo.VehicleSecurityProfiles WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0)
                BEGIN
                    UPDATE dbo.VehicleSecurityProfiles
                    SET IsArmed = @IsArmed,
                        ArmMode = @ArmMode,
                        AuthorizedStartHour = @AuthorizedStartHour,
                        AuthorizedEndHour = @AuthorizedEndHour,
                        AlertOnUnauthorizedIgnition = @AlertOnUnauthorizedIgnition,
                        AlertOnUnauthorizedMovement = @AlertOnUnauthorizedMovement,
                        AlertOnPowerCut = @AlertOnPowerCut,
                        AlertOnGeofenceExit = @AlertOnGeofenceExit,
                        AlertOnOffline = @AlertOnOffline,
                        AlertOnTamper = @AlertOnTamper,
                        ParkingGeofenceEnabled = @ParkingGeofenceEnabled,
                        ParkingRadiusMeters = @ParkingRadiusMeters,
                        ArmedLatitude = @ArmedLatitude,
                        ArmedLongitude = @ArmedLongitude,
                        ArmedAt = @ArmedAt,
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0;
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.VehicleSecurityProfiles (
                        TenantId, VehicleId, IsArmed, ArmMode, AuthorizedStartHour, AuthorizedEndHour,
                        AlertOnUnauthorizedIgnition, AlertOnUnauthorizedMovement, AlertOnPowerCut,
                        AlertOnGeofenceExit, AlertOnOffline, AlertOnTamper,
                        ParkingGeofenceEnabled, ParkingRadiusMeters, ArmedLatitude, ArmedLongitude, ArmedAt)
                    VALUES (
                        @TenantId, @VehicleId, @IsArmed, @ArmMode, @AuthorizedStartHour, @AuthorizedEndHour,
                        @AlertOnUnauthorizedIgnition, @AlertOnUnauthorizedMovement, @AlertOnPowerCut,
                        @AlertOnGeofenceExit, @AlertOnOffline, @AlertOnTamper,
                        @ParkingGeofenceEnabled, @ParkingRadiusMeters, @ArmedLatitude, @ArmedLongitude, @ArmedAt);
                END
                """,
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    dto.IsArmed,
                    ArmMode = armMode,
                    dto.AuthorizedStartHour,
                    dto.AuthorizedEndHour,
                    dto.AlertOnUnauthorizedIgnition,
                    dto.AlertOnUnauthorizedMovement,
                    dto.AlertOnPowerCut,
                    dto.AlertOnGeofenceExit,
                    dto.AlertOnOffline,
                    dto.AlertOnTamper,
                    dto.ParkingGeofenceEnabled,
                    ParkingRadiusMeters = parkingRadius,
                    ArmedLatitude = armedLat,
                    ArmedLongitude = armedLon,
                    ArmedAt = armedAt
                },
                cancellationToken: ct));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM dbo.VehicleSecurityProfiles WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0)
                BEGIN
                    UPDATE dbo.VehicleSecurityProfiles
                    SET IsArmed = @IsArmed,
                        ArmMode = @ArmMode,
                        AuthorizedStartHour = @AuthorizedStartHour,
                        AuthorizedEndHour = @AuthorizedEndHour,
                        AlertOnUnauthorizedIgnition = @AlertOnUnauthorizedIgnition,
                        AlertOnUnauthorizedMovement = @AlertOnUnauthorizedMovement,
                        AlertOnPowerCut = @AlertOnPowerCut,
                        AlertOnGeofenceExit = @AlertOnGeofenceExit,
                        AlertOnOffline = @AlertOnOffline,
                        AlertOnTamper = @AlertOnTamper,
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0;
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.VehicleSecurityProfiles (
                        TenantId, VehicleId, IsArmed, ArmMode, AuthorizedStartHour, AuthorizedEndHour,
                        AlertOnUnauthorizedIgnition, AlertOnUnauthorizedMovement, AlertOnPowerCut,
                        AlertOnGeofenceExit, AlertOnOffline, AlertOnTamper)
                    VALUES (
                        @TenantId, @VehicleId, @IsArmed, @ArmMode, @AuthorizedStartHour, @AuthorizedEndHour,
                        @AlertOnUnauthorizedIgnition, @AlertOnUnauthorizedMovement, @AlertOnPowerCut,
                        @AlertOnGeofenceExit, @AlertOnOffline, @AlertOnTamper);
                END
                """,
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    dto.IsArmed,
                    ArmMode = armMode,
                    dto.AuthorizedStartHour,
                    dto.AuthorizedEndHour,
                    dto.AlertOnUnauthorizedIgnition,
                    dto.AlertOnUnauthorizedMovement,
                    dto.AlertOnPowerCut,
                    dto.AlertOnGeofenceExit,
                    dto.AlertOnOffline,
                    dto.AlertOnTamper
                },
                cancellationToken: ct));
        }

        var action = previous is null || previous.Value.IsArmed != dto.IsArmed
            ? (dto.IsArmed ? "VehicleArmed" : "VehicleDisarmed")
            : "SecurityProfileUpdated";
        var anchorNote = dto.IsArmed && armedLat.HasValue && armedLon.HasValue
            ? $" Parking anchor captured ({armedLat.Value:F5}, {armedLon.Value:F5}, radius {parkingRadius}m)."
            : string.Empty;
        await WriteAuditInternalAsync(connection, tenantId, vehicleId, null, null, action, actor,
            $"Profile saved (IsArmed={dto.IsArmed}, ArmMode={armMode}, ParkingGeofence={dto.ParkingGeofenceEnabled}).{anchorNote}", ct);

        // Automatic arming columns were added by a later migration; set them only when present.
        var hasArmingCols = await HasColumnAsync(connection, "VehicleSecurityProfiles", "ArmingMode", ct);
        if (hasArmingCols)
        {
            var armingMode = GuardianArmingModes.Normalize(dto.ArmingMode);
            var delayMinutes = Math.Clamp(dto.AutoArmDelayMinutes <= 0 ? 10 : dto.AutoArmDelayMinutes, 1, 240);
            // Changing mode out of Automatic clears any pending countdown; dropping to ManualArmed
            // or ManualDisarmed also clears it. Only Automatic keeps the countdown alive.
            var clearAutoArmAt = !string.Equals(armingMode, GuardianArmingModes.Automatic, StringComparison.Ordinal);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.VehicleSecurityProfiles
                SET ArmingMode = @ArmingMode,
                    AutoArmDelayMinutes = @DelayMinutes,
                    AutoArmAt = CASE WHEN @ClearAutoArmAt = 1 THEN NULL ELSE AutoArmAt END,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
                """,
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    ArmingMode = armingMode,
                    DelayMinutes = delayMinutes,
                    ClearAutoArmAt = clearAutoArmAt
                },
                cancellationToken: ct));

            await WriteAuditInternalAsync(connection, tenantId, vehicleId, null, null,
                "ArmingModeChanged", actor,
                $"ArmingMode={armingMode}, AutoArmDelayMinutes={delayMinutes}.", ct);
        }

        return await GetOrCreateProfileAsync(tenantId, vehicleId, ct);
    }

    private static async Task EnsureVehicleBelongsToTenantAsync(
        System.Data.IDbConnection connection, int tenantId, int vehicleId, CancellationToken ct)
    {
        var ownsVehicle = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM dbo.Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            ) THEN 1 ELSE 0 END
            """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct)) == 1;

        if (!ownsVehicle)
            throw new KeyNotFoundException($"Vehicle {vehicleId} was not found for tenant {tenantId}.");
    }

    public async Task<IReadOnlyList<SecurityRuleDto>> GetRulesAsync(int? tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (tenantId is null)
        {
            var allRows = await connection.QueryAsync<SecurityRuleDto>(new CommandDefinition("""
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson
                FROM dbo.SecurityRules
                WHERE IsDeleted = 0
                ORDER BY CASE WHEN TenantId IS NULL THEN 0 ELSE 1 END, RiskPoints DESC, Name ASC
                """, cancellationToken: ct));
            return allRows.ToList();
        }

        var scoped = await connection.QueryAsync<SecurityRuleDto>(new CommandDefinition("""
            WITH Ranked AS (
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson,
                       ROW_NUMBER() OVER (
                           PARTITION BY RuleKey, ISNULL(VehicleId, 0)
                           ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END, Id DESC
                       ) AS rn
                FROM dbo.SecurityRules
                WHERE IsDeleted = 0 AND (TenantId = @TenantId OR TenantId IS NULL)
            )
            SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson
            FROM Ranked
            WHERE rn = 1
            ORDER BY RiskPoints DESC, Name ASC
            """, new { TenantId = tenantId.Value }, cancellationToken: ct));

        return scoped.ToList();
    }

    public async Task<SecurityRuleDto?> UpdateRuleAsync(
        int? tenantId, int ruleId, UpdateSecurityRuleRequest request, string actor = "system", CancellationToken ct = default)
    {
        var riskPoints = Math.Clamp(request.RiskPoints, 0, 100);
        var cooldown = Math.Clamp(request.CooldownMinutes, 1, 1440);

        using var connection = dbFactory.CreateConnection();
        var target = await connection.QueryFirstOrDefaultAsync<SecurityRuleDto>(new CommandDefinition("""
            SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson
            FROM dbo.SecurityRules
            WHERE Id = @RuleId AND IsDeleted = 0
            """, new { RuleId = ruleId }, cancellationToken: ct));

        if (target is null)
            return null;

        if (tenantId.HasValue && target.TenantId.HasValue && target.TenantId.Value != tenantId.Value)
            return null;

        SecurityRuleDto? updated;
        if (tenantId.HasValue && target.TenantId is null)
        {
            var existingOverrideId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
                SELECT TOP 1 Id FROM dbo.SecurityRules
                WHERE TenantId = @TenantId AND VehicleId IS NULL AND RuleKey = @RuleKey AND IsDeleted = 0
                """, new { TenantId = tenantId.Value, target.RuleKey }, cancellationToken: ct));

            int effectiveId;
            if (existingOverrideId.HasValue)
            {
                effectiveId = existingOverrideId.Value;
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.SecurityRules
                    SET RiskPoints = @RiskPoints, CooldownMinutes = @Cooldown, IsEnabled = @IsEnabled,
                        ConfigJson = COALESCE(@ConfigJson, ConfigJson), UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                    """, new { Id = effectiveId, TenantId = tenantId.Value, RiskPoints = riskPoints, Cooldown = cooldown, request.IsEnabled, request.ConfigJson }, cancellationToken: ct));
            }
            else
            {
                effectiveId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    INSERT INTO dbo.SecurityRules
                        (TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson)
                    OUTPUT INSERTED.Id
                    VALUES
                        (@TenantId, NULL, @RuleKey, @Name, @EventType, @Severity, @RiskPoints, @Cooldown, @IsEnabled, @ConfigJson)
                    """, new
                    {
                        TenantId = tenantId.Value,
                        target.RuleKey,
                        target.Name,
                        target.EventType,
                        target.Severity,
                        RiskPoints = riskPoints,
                        Cooldown = cooldown,
                        request.IsEnabled,
                        request.ConfigJson
                    }, cancellationToken: ct));
            }

            updated = await connection.QueryFirstOrDefaultAsync<SecurityRuleDto>(new CommandDefinition("""
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson
                FROM dbo.SecurityRules
                WHERE Id = @Id AND IsDeleted = 0
                """, new { Id = effectiveId }, cancellationToken: ct));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.SecurityRules
                SET RiskPoints = @RiskPoints,
                    CooldownMinutes = @Cooldown,
                    IsEnabled = @IsEnabled,
                    ConfigJson = COALESCE(@ConfigJson, ConfigJson),
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @RuleId AND IsDeleted = 0
                """, new { RuleId = ruleId, RiskPoints = riskPoints, Cooldown = cooldown, request.IsEnabled, request.ConfigJson }, cancellationToken: ct));

            updated = await connection.QueryFirstOrDefaultAsync<SecurityRuleDto>(new CommandDefinition("""
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled, ConfigJson
                FROM dbo.SecurityRules
                WHERE Id = @RuleId AND IsDeleted = 0
                """, new { RuleId = ruleId }, cancellationToken: ct));
        }

        if (updated is not null && (updated.TenantId ?? tenantId) is int auditTenantId)
        {
            await WriteAuditInternalAsync(connection, auditTenantId, updated.VehicleId, null, null,
                "SecurityRuleUpdated", actor,
                $"Rule '{updated.RuleKey}' updated: RiskPoints={updated.RiskPoints}, Cooldown={updated.CooldownMinutes}m, Enabled={updated.IsEnabled}.", ct);
        }

        return updated;
    }

    public async Task<IReadOnlyList<SecurityAlertDto>> GetAlertsAsync(
        int? tenantId, string? status, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var hasEventCount = await HasColumnAsync(connection, "SecurityAlerts", "EventCount", ct);
        var extraCols = hasEventCount
            ? "ISNULL(sa.EventCount, 1) AS EventCount, sa.LastEventAt"
            : "1 AS EventCount, CAST(NULL AS DATETIME2) AS LastEventAt";
        var orderByCol = hasEventCount ? "COALESCE(sa.LastEventAt, sa.CreatedAt)" : "sa.CreatedAt";

        var rows = await connection.QueryAsync<SecurityAlertDto>(new CommandDefinition($"""
            SELECT TOP (@Limit)
                sa.Id, sa.TenantId, sa.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(sa.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                sa.SecurityEventId, sa.RiskScore, sa.RiskLevel, sa.Title, sa.Message,
                sa.Status, sa.CreatedAt, sa.AcknowledgedAt, sa.AcknowledgedBy, sa.ResolvedAt, sa.ResolvedBy,
                {extraCols},
                t.Name AS CompanyName
            FROM dbo.SecurityAlerts sa
            LEFT JOIN dbo.Vehicles v ON v.Id = sa.VehicleId
            LEFT JOIN dbo.Tenants t ON t.Id = sa.TenantId
            WHERE sa.IsDeleted = 0
              AND (@TenantId IS NULL OR sa.TenantId = @TenantId)
              AND (@Status IS NULL OR sa.Status = @Status)
            ORDER BY {orderByCol} DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, Status = status }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<IReadOnlyList<DeviceTamperEventDto>> GetTamperEventsAsync(
        int? tenantId, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<DeviceTamperEventDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                dt.Id, dt.TenantId, dt.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(dt.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                dt.GpsDeviceId, dt.TamperType, dt.Severity, dt.Details,
                dt.Latitude, dt.Longitude, dt.OccurredAt, dt.ResolvedAt
            FROM dbo.DeviceTamperEvents dt
            LEFT JOIN dbo.Vehicles v ON v.Id = dt.VehicleId
            WHERE dt.IsDeleted = 0
              AND (@TenantId IS NULL OR dt.TenantId = @TenantId)
            ORDER BY dt.OccurredAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<bool> AcknowledgeAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstOrDefaultAsync<(int VehicleId, int TenantId)?>(new CommandDefinition("""
            UPDATE dbo.SecurityAlerts
            SET Status = N'Acknowledged',
                AcknowledgedAt = SYSUTCDATETIME(),
                AcknowledgedBy = @Actor
            OUTPUT INSERTED.VehicleId, INSERTED.TenantId
            WHERE Id = @AlertId
              AND IsDeleted = 0
              AND Status = N'Active'
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { AlertId = alertId, TenantId = tenantId, Actor = actor }, cancellationToken: ct));

        if (row is null)
            return false;

        await WriteAuditInternalAsync(connection, row.Value.TenantId, row.Value.VehicleId, null, alertId,
            "AlertAcknowledged", actor, $"Alert #{alertId} acknowledged.", ct);
        return true;
    }

    public async Task<bool> ResolveAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var alertRow = await connection.QueryFirstOrDefaultAsync<(int VehicleId, int TenantId)?>(new CommandDefinition("""
            SELECT VehicleId, TenantId FROM dbo.SecurityAlerts
            WHERE Id = @AlertId AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { AlertId = alertId, TenantId = tenantId }, cancellationToken: ct));

        if (alertRow is null)
            return false;

        var effectiveTenantId = alertRow.Value.TenantId;
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.SecurityAlerts
            SET Status = N'Resolved',
                ResolvedAt = SYSUTCDATETIME(),
                ResolvedBy = @Actor,
                AcknowledgedAt = COALESCE(AcknowledgedAt, SYSUTCDATETIME()),
                AcknowledgedBy = COALESCE(AcknowledgedBy, @Actor)
            WHERE Id = @AlertId AND TenantId = @EffectiveTenantId AND IsDeleted = 0;

            IF NOT EXISTS (
                SELECT 1 FROM dbo.SecurityAlerts
                WHERE VehicleId = @VehicleId AND TenantId = @EffectiveTenantId AND IsDeleted = 0 AND Status = N'Active')
            BEGIN
                UPDATE dbo.VehicleSecurityProfiles
                SET CurrentSecurityStatus = N'Protected',
                    LastRiskScore = 0,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE VehicleId = @VehicleId AND TenantId = @EffectiveTenantId AND IsDeleted = 0;
            END
            """,
            new
            {
                AlertId = alertId,
                EffectiveTenantId = effectiveTenantId,
                Actor = actor,
                VehicleId = alertRow.Value.VehicleId
            },
            cancellationToken: ct));

        await WriteAuditInternalAsync(connection, effectiveTenantId, alertRow.Value.VehicleId, null, alertId,
            "AlertResolved", actor, $"Alert #{alertId} resolved.", ct);

        return true;
    }

    public async Task<GuardianRiskEvaluationResult> EvaluateAndRecordEventAsync(
        int tenantId, EvaluateSecurityEventRequest request, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var occurredAt = request.OccurredAtUtc ?? DateTime.UtcNow;
        var profile = await GetOrCreateProfileAsync(tenantId, request.VehicleId, ct);

        // Prefer per-vehicle override -> tenant override -> global default.
        var rule = await connection.QueryFirstOrDefaultAsync<RuleLookupRow>(new CommandDefinition("""
            SELECT TOP 1 Name, Severity, RiskPoints, CooldownMinutes, ConfigJson
            FROM dbo.SecurityRules
            WHERE EventType = @EventType AND IsDeleted = 0 AND IsEnabled = 1
              AND (
                  (TenantId = @TenantId AND VehicleId = @VehicleId)
                  OR (TenantId = @TenantId AND VehicleId IS NULL)
                  OR (TenantId IS NULL AND VehicleId IS NULL)
              )
            ORDER BY
                CASE WHEN TenantId = @TenantId AND VehicleId = @VehicleId THEN 0
                     WHEN TenantId = @TenantId AND VehicleId IS NULL THEN 1
                     ELSE 2 END,
                Id DESC
            """, new { request.EventType, TenantId = tenantId, request.VehicleId }, cancellationToken: ct));

        var basePoints = rule?.RiskPoints ?? 30;
        var severity = rule?.Severity ?? "Medium";
        var ruleTitle = rule?.Name ?? request.EventType;
        var cooldownMinutes = rule?.CooldownMinutes ?? 5;
        ApplyRuleConfigOverrides(rule?.ConfigJson, ref basePoints, ref cooldownMinutes);

        var recentEventTypes = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT DISTINCT EventType
            FROM dbo.SecurityEvents
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
              AND OccurredAt >= DATEADD(MINUTE, -30, @OccurredAt)
            """, new { TenantId = tenantId, request.VehicleId, OccurredAt = occurredAt }, cancellationToken: ct))).ToList();

        var gpsDeviceId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT GpsDeviceId FROM dbo.Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { request.VehicleId, TenantId = tenantId }, cancellationToken: ct));

        var eventId = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO dbo.SecurityEvents
                (TenantId, VehicleId, GpsDeviceId, EventType, Severity, RiskPoints, Latitude, Longitude, Speed, Message, MetadataJson, OccurredAt)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @VehicleId, @GpsDeviceId, @EventType, @Severity, @RiskPoints, @Latitude, @Longitude, @Speed, @Message, @MetadataJson, @OccurredAt)
            """,
            new
            {
                TenantId = tenantId,
                request.VehicleId,
                GpsDeviceId = gpsDeviceId,
                request.EventType,
                Severity = severity,
                RiskPoints = basePoints,
                request.Latitude,
                request.Longitude,
                request.Speed,
                Message = request.Message ?? ruleTitle,
                request.MetadataJson,
                OccurredAt = occurredAt
            },
            cancellationToken: ct));

        if (TamperEventTypes.Contains(request.EventType))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.DeviceTamperEvents
                    (TenantId, VehicleId, GpsDeviceId, TamperType, Severity, Details, Latitude, Longitude, OccurredAt)
                VALUES
                    (@TenantId, @VehicleId, @GpsDeviceId, @TamperType, @Severity, @Details, @Latitude, @Longitude, @OccurredAt)
                """,
                new
                {
                    TenantId = tenantId,
                    request.VehicleId,
                    GpsDeviceId = gpsDeviceId,
                    TamperType = request.EventType,
                    Severity = severity,
                    Details = request.Message ?? ruleTitle,
                    request.Latitude,
                    request.Longitude,
                    OccurredAt = occurredAt
                },
                cancellationToken: ct));
        }

        // Authorized hours are the owner's local clock (e.g. Asia/Karachi), not UTC.
        var tenantZone = await timeZoneResolver.GetTenantTimeZoneAsync(tenantId, ct);
        var localHour = GuardianAlertingPolicy.LocalHour(occurredAt, tenantZone);
        var withinHours = riskScorer.IsWithinAuthorizedHours(
            localHour, profile.AuthorizedStartHour, profile.AuthorizedEndHour);

        var scoreOutput = riskScorer.Evaluate(
            request.EventType, basePoints, profile.IsArmed, withinHours, recentEventTypes);

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.SecurityRiskAssessments', 'U') IS NOT NULL
            INSERT INTO dbo.SecurityRiskAssessments
                (TenantId, VehicleId, SecurityEventId, RiskScore, RiskLevel, CorrelatedFactorsJson, AssessmentSummary, AssessedAt)
            VALUES
                (@TenantId, @VehicleId, @EventId, @RiskScore, @RiskLevel, @FactorsJson, @Summary, @AssessedAt)
            """,
            new
            {
                TenantId = tenantId,
                request.VehicleId,
                EventId = eventId,
                scoreOutput.RiskScore,
                scoreOutput.RiskLevel,
                FactorsJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    eventType = request.EventType,
                    isArmed = profile.IsArmed,
                    withinAuthorizedHours = withinHours,
                    correlatedRecentEvents = recentEventTypes
                }),
                Summary = $"{scoreOutput.RiskLevel} ({scoreOutput.RiskScore}/100): {ruleTitle}. {scoreOutput.RecommendedAction}",
                AssessedAt = occurredAt
            },
            cancellationToken: ct));

        long? alertId = null;
        var alertCreated = false;
        var alertUpdated = false;
        var previousRiskScore = 0;
        var effectiveRiskScore = scoreOutput.RiskScore;
        var effectiveRiskLevel = scoreOutput.RiskLevel;
        var effectiveStatus = scoreOutput.SecurityStatus;

        if (scoreOutput.RiskScore > 30)
        {
            var hasCaseCols = await HasColumnAsync(connection, "SecurityAlerts", "EventCount", ct);

            // Case grouping (T2.3): correlate ongoing events for this vehicle into the single open Active case
            // instead of spawning duplicate alerts every 10 minutes or a 2nd alert on a follow-on power cut.
            var openCase = await connection.QueryFirstOrDefaultAsync<OpenAlertCaseRow>(new CommandDefinition(
                hasCaseCols
                    ? """
                      SELECT TOP 1 Id, RiskScore, RiskLevel, Title, Message
                      FROM dbo.SecurityAlerts
                      WHERE TenantId = @TenantId AND VehicleId = @VehicleId
                        AND IsDeleted = 0 AND Status = N'Active'
                        AND COALESCE(LastEventAt, CreatedAt) >= DATEADD(MINUTE, -@WindowMinutes, SYSUTCDATETIME())
                      ORDER BY Id DESC
                      """
                    : """
                      SELECT TOP 1 Id, RiskScore, RiskLevel, Title, Message
                      FROM dbo.SecurityAlerts
                      WHERE TenantId = @TenantId AND VehicleId = @VehicleId
                        AND IsDeleted = 0 AND Status = N'Active'
                        AND CreatedAt >= DATEADD(MINUTE, -@WindowMinutes, SYSUTCDATETIME())
                      ORDER BY Id DESC
                      """,
                new { TenantId = tenantId, request.VehicleId, WindowMinutes = ActiveCaseGroupingWindowMinutes },
                cancellationToken: ct));

            if (openCase is not null)
            {
                alertId = openCase.Id;
                alertUpdated = true;
                previousRiskScore = openCase.RiskScore;
                effectiveRiskScore = Math.Max(openCase.RiskScore, scoreOutput.RiskScore);
                effectiveRiskLevel = effectiveRiskScore > 80 ? "Critical" : effectiveRiskScore > 60 ? "High" : "Medium";
                effectiveStatus = effectiveRiskScore > 80 ? "Critical" : "Warning";

                var escalatedTitle = effectiveRiskScore > openCase.RiskScore
                    ? $"{effectiveRiskLevel} Risk: {ruleTitle}"
                    : openCase.Title;

                var addition = request.Message ?? ruleTitle;
                var updatedMessage = openCase.Message.Contains(addition, StringComparison.OrdinalIgnoreCase)
                    ? openCase.Message
                    : $"{openCase.Message} | + {addition}";
                if (updatedMessage.Length > 1000)
                    updatedMessage = updatedMessage[..1000];

                if (hasCaseCols)
                {
                    await connection.ExecuteAsync(new CommandDefinition("""
                        UPDATE dbo.SecurityAlerts
                        SET RiskScore = @RiskScore,
                            RiskLevel = @RiskLevel,
                            Title = @Title,
                            Message = @Message,
                            EventCount = EventCount + 1,
                            LastEventAt = @OccurredAt,
                            LastEscalatedScore = CASE WHEN @RiskScore > LastEscalatedScore THEN @RiskScore ELSE LastEscalatedScore END,
                            UpdatedAt = SYSUTCDATETIME()
                        WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                        """,
                        new
                        {
                            Id = openCase.Id,
                            TenantId = tenantId,
                            RiskScore = effectiveRiskScore,
                            RiskLevel = effectiveRiskLevel,
                            Title = escalatedTitle,
                            Message = updatedMessage,
                            OccurredAt = occurredAt
                        },
                        cancellationToken: ct));
                }
                else
                {
                    await connection.ExecuteAsync(new CommandDefinition("""
                        UPDATE dbo.SecurityAlerts
                        SET RiskScore = @RiskScore,
                            RiskLevel = @RiskLevel,
                            Title = @Title,
                            Message = @Message
                        WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                        """,
                        new
                        {
                            Id = openCase.Id,
                            TenantId = tenantId,
                            RiskScore = effectiveRiskScore,
                            RiskLevel = effectiveRiskLevel,
                            Title = escalatedTitle,
                            Message = updatedMessage
                        },
                        cancellationToken: ct));
                }
            }
            else
            {
                var title = $"{scoreOutput.RiskLevel} Risk: {ruleTitle}";
                var inCooldown = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT CASE WHEN EXISTS (
                        SELECT 1 FROM dbo.SecurityAlerts
                        WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND Title = @Title
                          AND IsDeleted = 0 AND CreatedAt >= DATEADD(MINUTE, -@CooldownMinutes, SYSUTCDATETIME())
                    ) THEN 1 ELSE 0 END
                    """, new { TenantId = tenantId, request.VehicleId, Title = title, CooldownMinutes = cooldownMinutes }, cancellationToken: ct)) == 1;

                if (!inCooldown)
                {
                    alertId = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                        hasCaseCols
                            ? """
                              INSERT INTO dbo.SecurityAlerts
                                  (TenantId, VehicleId, SecurityEventId, RiskScore, RiskLevel, Title, Message, Status,
                                   EventCount, LastEventAt, LastEscalatedScore)
                              OUTPUT INSERTED.Id
                              VALUES
                                  (@TenantId, @VehicleId, @EventId, @RiskScore, @RiskLevel, @Title, @Message, N'Active',
                                   1, @OccurredAt, @RiskScore)
                              """
                            : """
                              INSERT INTO dbo.SecurityAlerts
                                  (TenantId, VehicleId, SecurityEventId, RiskScore, RiskLevel, Title, Message, Status)
                              OUTPUT INSERTED.Id
                              VALUES
                                  (@TenantId, @VehicleId, @EventId, @RiskScore, @RiskLevel, @Title, @Message, N'Active')
                              """,
                        new
                        {
                            TenantId = tenantId,
                            request.VehicleId,
                            EventId = eventId,
                            scoreOutput.RiskScore,
                            scoreOutput.RiskLevel,
                            Title = title,
                            Message = request.Message ?? $"{ruleTitle} detected (Risk Score: {scoreOutput.RiskScore}/100). {scoreOutput.RecommendedAction}",
                            OccurredAt = occurredAt
                        },
                        cancellationToken: ct));
                    alertCreated = alertId.HasValue;
                }
            }
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET CurrentSecurityStatus = @Status,
                LastRiskScore = @RiskScore,
                LastEvaluatedAt = @EvaluatedAt,
                UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """,
            new
            {
                Status = effectiveStatus,
                RiskScore = effectiveRiskScore,
                EvaluatedAt = occurredAt,
                request.VehicleId,
                TenantId = tenantId
            },
            cancellationToken: ct));

        return new GuardianRiskEvaluationResult(
            eventId,
            alertId,
            request.VehicleId,
            request.EventType,
            effectiveRiskScore,
            effectiveRiskLevel,
            effectiveStatus,
            alertCreated,
            scoreOutput.RecommendedAction,
            alertUpdated,
            previousRiskScore);
    }

    public async Task<VehicleSecurityOwnerDto> GetOwnerAsync(
        int tenantId, int vehicleId, CancellationToken ct = default)
    {
        await GetOrCreateProfileAsync(tenantId, vehicleId, ct);
        using var connection = dbFactory.CreateConnection();
        return await connection.QueryFirstAsync<VehicleSecurityOwnerDto>(new CommandDefinition("""
            SELECT vsp.VehicleId, vsp.OwnerUserId, u.FullName AS OwnerName, vsp.OwnerPhone
            FROM dbo.VehicleSecurityProfiles vsp
            LEFT JOIN dbo.Users u ON u.Id = vsp.OwnerUserId AND u.TenantId = vsp.TenantId AND u.IsDeleted = 0
            WHERE vsp.VehicleId = @VehicleId AND vsp.TenantId = @TenantId AND vsp.IsDeleted = 0
            """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<VehicleSecurityOwnerDto> SetOwnerAsync(
        int tenantId, int vehicleId, SetVehicleSecurityOwnerRequest request, string actor = "system", CancellationToken ct = default)
    {
        await GetOrCreateProfileAsync(tenantId, vehicleId, ct);
        using var connection = dbFactory.CreateConnection();

        if (request.OwnerUserId is int ownerId)
        {
            var sameTenant = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.Users
                    WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1
                ) THEN 1 ELSE 0 END
                """, new { Id = ownerId, TenantId = tenantId }, cancellationToken: ct)) == 1;
            if (!sameTenant)
                throw new KeyNotFoundException($"User {ownerId} not found for tenant {tenantId}.");
        }

        var phone = string.IsNullOrWhiteSpace(request.OwnerPhone) ? null : request.OwnerPhone.Trim();
        if (phone is { Length: > 20 })
            throw new ArgumentException("Owner phone must be at most 20 characters.");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET OwnerUserId = @OwnerUserId, OwnerPhone = @OwnerPhone, UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """,
            new { request.OwnerUserId, OwnerPhone = phone, VehicleId = vehicleId, TenantId = tenantId },
            cancellationToken: ct));

        await WriteAuditInternalAsync(connection, tenantId, vehicleId, null, null,
            "VehicleOwnerUpdated", actor,
            $"Security owner updated (OwnerUserId={request.OwnerUserId?.ToString() ?? "default"}, Phone={PhoneMasker.MaskLastThree(phone)}).", ct);

        return await GetOwnerAsync(tenantId, vehicleId, ct);
    }

    public async Task<GuardianNotificationPreferenceDto> GetNotificationPreferenceAsync(
        int tenantId, int? userId, int? vehicleId = null, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.GuardianNotificationPreferences', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        if (hasTable)
        {
            var existing = await connection.QueryFirstOrDefaultAsync<GuardianNotificationPreferenceDto>(new CommandDefinition("""
                SELECT TOP 1
                    Id, TenantId, UserId, VehicleId, AllowPush, AllowSms, AllowWhatsApp, AllowVoiceCall,
                    QuietHoursStartHour, QuietHoursEndHour, BypassQuietHoursForCritical,
                    PreferredLanguage, VoiceCallConsentGranted, VoiceCallConsentAt, VoiceCallConsentSource
                FROM dbo.GuardianNotificationPreferences
                WHERE TenantId = @TenantId AND IsDeleted = 0
                  AND ((@UserId IS NULL AND UserId IS NULL) OR UserId = @UserId)
                  AND ((@VehicleId IS NULL AND VehicleId IS NULL) OR VehicleId = @VehicleId)
                ORDER BY Id DESC
                """, new { TenantId = tenantId, UserId = userId, VehicleId = vehicleId }, cancellationToken: ct));

            if (existing is not null)
                return existing;
        }

        return new GuardianNotificationPreferenceDto(
            0, tenantId, userId, vehicleId,
            AllowPush: true, AllowSms: true, AllowWhatsApp: true, AllowVoiceCall: true,
            QuietHoursStartHour: null, QuietHoursEndHour: null, BypassQuietHoursForCritical: true,
            PreferredLanguage: "en", VoiceCallConsentGranted: false, VoiceCallConsentAt: null, VoiceCallConsentSource: null);
    }

    public async Task<GuardianNotificationPreferenceDto> UpsertNotificationPreferenceAsync(
        int tenantId, int? userId, UpsertGuardianNotificationPreferenceRequest request, string actor = "system", CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (request.VehicleId is int vid)
            await EnsureVehicleBelongsToTenantAsync(connection, tenantId, vid, ct);

        var language = string.IsNullOrWhiteSpace(request.PreferredLanguage) ? "en" : request.PreferredLanguage.Trim();
        if (!SupportedLanguages.Contains(language))
            throw new ArgumentException($"Unsupported language '{language}'. Allowed: en, ur, ur-Latn, ar.");

        if (request.QuietHoursStartHour is < 0 or > 23 || request.QuietHoursEndHour is < 0 or > 23)
            throw new ArgumentException("Quiet hours must be between 0 and 23.");

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, bool VoiceCallConsentGranted, DateTime? VoiceCallConsentAt)?>(new CommandDefinition("""
            SELECT TOP 1 Id, VoiceCallConsentGranted, VoiceCallConsentAt
            FROM dbo.GuardianNotificationPreferences
            WHERE TenantId = @TenantId AND IsDeleted = 0
              AND ((@UserId IS NULL AND UserId IS NULL) OR UserId = @UserId)
              AND ((@VehicleId IS NULL AND VehicleId IS NULL) OR VehicleId = @VehicleId)
            ORDER BY Id DESC
            """, new { TenantId = tenantId, UserId = userId, request.VehicleId }, cancellationToken: ct));

        DateTime? consentAt = request.VoiceCallConsentGranted
            ? (existing is { VoiceCallConsentGranted: true, VoiceCallConsentAt: not null } ? existing.Value.VoiceCallConsentAt : DateTime.UtcNow)
            : null;
        var consentSource = request.VoiceCallConsentGranted
            ? (string.IsNullOrWhiteSpace(request.VoiceCallConsentSource) ? "app-settings" : request.VoiceCallConsentSource.Trim())
            : null;

        if (existing is not null)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.GuardianNotificationPreferences
                SET AllowPush = @AllowPush,
                    AllowSms = @AllowSms,
                    AllowWhatsApp = @AllowWhatsApp,
                    AllowVoiceCall = @AllowVoiceCall,
                    QuietHoursStartHour = @QuietHoursStartHour,
                    QuietHoursEndHour = @QuietHoursEndHour,
                    BypassQuietHoursForCritical = @BypassQuietHoursForCritical,
                    PreferredLanguage = @PreferredLanguage,
                    VoiceCallConsentGranted = @VoiceCallConsentGranted,
                    VoiceCallConsentAt = @VoiceCallConsentAt,
                    VoiceCallConsentSource = @VoiceCallConsentSource,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """,
                new
                {
                    existing.Value.Id,
                    TenantId = tenantId,
                    request.AllowPush,
                    request.AllowSms,
                    request.AllowWhatsApp,
                    request.AllowVoiceCall,
                    request.QuietHoursStartHour,
                    request.QuietHoursEndHour,
                    request.BypassQuietHoursForCritical,
                    PreferredLanguage = language,
                    request.VoiceCallConsentGranted,
                    VoiceCallConsentAt = consentAt,
                    VoiceCallConsentSource = consentSource
                },
                cancellationToken: ct));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.GuardianNotificationPreferences
                    (TenantId, UserId, VehicleId, AllowPush, AllowSms, AllowWhatsApp, AllowVoiceCall,
                     QuietHoursStartHour, QuietHoursEndHour, BypassQuietHoursForCritical,
                     PreferredLanguage, VoiceCallConsentGranted, VoiceCallConsentAt, VoiceCallConsentSource)
                VALUES
                    (@TenantId, @UserId, @VehicleId, @AllowPush, @AllowSms, @AllowWhatsApp, @AllowVoiceCall,
                     @QuietHoursStartHour, @QuietHoursEndHour, @BypassQuietHoursForCritical,
                     @PreferredLanguage, @VoiceCallConsentGranted, @VoiceCallConsentAt, @VoiceCallConsentSource)
                """,
                new
                {
                    TenantId = tenantId,
                    UserId = userId,
                    request.VehicleId,
                    request.AllowPush,
                    request.AllowSms,
                    request.AllowWhatsApp,
                    request.AllowVoiceCall,
                    request.QuietHoursStartHour,
                    request.QuietHoursEndHour,
                    request.BypassQuietHoursForCritical,
                    PreferredLanguage = language,
                    request.VoiceCallConsentGranted,
                    VoiceCallConsentAt = consentAt,
                    VoiceCallConsentSource = consentSource
                },
                cancellationToken: ct));
        }

        await WriteAuditInternalAsync(connection, tenantId, request.VehicleId, null, null,
            "NotificationPreferenceUpdated", actor,
            $"Preferences updated (Push={request.AllowPush}, SMS={request.AllowSms}, WA={request.AllowWhatsApp}, Voice={request.AllowVoiceCall}, VoiceConsent={request.VoiceCallConsentGranted}, Lang={language}).", ct);

        return await GetNotificationPreferenceAsync(tenantId, userId, request.VehicleId, ct);
    }

    public async Task WriteAuditAsync(
        int tenantId, int? vehicleId, long? incidentId, long? alertId,
        string action, string actor, string details, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        await WriteAuditInternalAsync(connection, tenantId, vehicleId, incidentId, alertId, action, actor, details, ct);
    }

    /// <summary>Escalation deliveries that reached their recipient: they count for the "alert delivery" rate.</summary>
    internal static readonly IReadOnlyList<string> DeliveredDeliveryStatuses = ["Sent", "Acknowledged"];

    /// <summary>
    /// Deliveries whose attempt is over, delivered or not: the rate's denominator. Rows still Queued, Dispatching or
    /// RetryPending (or the column default Pending) have not finished yet, so they count neither for nor against it.
    /// Unconfigured counts against: nobody got the alert, and setting up the channel is the owner's step.
    /// </summary>
    internal static readonly IReadOnlyList<string> FinishedDeliveryStatuses =
        ["Sent", "Acknowledged", "Failed", "NoAnswer", "Unconfigured"];

    /// <summary>Share of finished deliveries that reached someone; 100 when none has finished, as nothing has failed.</summary>
    internal static decimal DeliveryRatePercent(int delivered, int finished) =>
        finished > 0 ? Math.Round((decimal)delivered / finished * 100m, 1) : 100m;

    public async Task<GuardianKpisDto> GetKpisAsync(int? tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstAsync<KpiRow>(new CommandDefinition("""
            SELECT
                (SELECT COUNT(1) FROM dbo.Vehicles WHERE IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalVehicles,
                (SELECT COUNT(1) FROM dbo.VehicleSecurityProfiles WHERE IsDeleted = 0 AND IsArmed = 1 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS ArmedVehicles,
                (SELECT COUNT(1) FROM dbo.GpsDevices WHERE IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalDevices,
                (SELECT COUNT(1) FROM dbo.GpsDevices WHERE IsDeleted = 0 AND LastSeenAt IS NOT NULL AND LastSeenAt > DATEADD(minute, -30, GETUTCDATE()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS OnlineDevices,
                (SELECT COUNT(1) FROM dbo.NotificationDeliveries WHERE IsDeleted = 0 AND Status IN @FinishedStatuses AND (@TenantId IS NULL OR TenantId = @TenantId)) AS FinishedDeliveries,
                (SELECT COUNT(1) FROM dbo.NotificationDeliveries WHERE IsDeleted = 0 AND Status IN @DeliveredStatuses AND (@TenantId IS NULL OR TenantId = @TenantId)) AS SentDeliveries,
                (SELECT ISNULL(AVG(CAST(DATEDIFF(MINUTE, CreatedAt, AcknowledgedAt) AS DECIMAL(10,2))), 0)
                 FROM dbo.SecurityAlerts WHERE IsDeleted = 0 AND AcknowledgedAt IS NOT NULL AND (@TenantId IS NULL OR TenantId = @TenantId)) AS AvgAckMinutes,
                (SELECT COUNT(1) FROM dbo.SecurityAlerts WHERE IsDeleted = 0 AND CreatedAt >= DATEADD(DAY, -30, SYSUTCDATETIME()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalAlerts30d,
                (SELECT COUNT(1) FROM dbo.TheftIncidents WHERE IsDeleted = 0 AND ReportedAt >= DATEADD(DAY, -30, SYSUTCDATETIME()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalIncidents30d,
                (SELECT COUNT(1) FROM dbo.TheftIncidents WHERE IsDeleted = 0 AND Status = N'Recovered' AND ReportedAt >= DATEADD(DAY, -30, SYSUTCDATETIME()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS RecoveredIncidents30d
            """, new
            {
                TenantId = tenantId,
                FinishedStatuses = FinishedDeliveryStatuses,
                DeliveredStatuses = DeliveredDeliveryStatuses
            }, cancellationToken: ct));

        var availability = row.TotalDevices > 0
            ? Math.Round((decimal)row.OnlineDevices / row.TotalDevices * 100m, 1)
            : 100m;
        var deliveryRate = DeliveryRatePercent(row.SentDeliveries, row.FinishedDeliveries);

        return new GuardianKpisDto(
            row.TotalVehicles,
            row.ArmedVehicles,
            availability,
            deliveryRate,
            Math.Round(row.AvgAckMinutes, 1),
            row.TotalAlerts30d,
            row.TotalIncidents30d,
            row.RecoveredIncidents30d);
    }

    private static async Task<bool> HasColumnAsync(
        System.Data.IDbConnection connection, string tableName, string columnName, CancellationToken ct)
        => await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH(@TableName, @ColumnName) IS NOT NULL THEN 1 ELSE 0 END",
            new { TableName = $"dbo.{tableName}", ColumnName = columnName },
            cancellationToken: ct)) == 1;

    private static Task WriteAuditInternalAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        int? vehicleId,
        long? incidentId,
        long? alertId,
        string action,
        string actor,
        string details,
        CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.SecurityAuditLogs', 'U') IS NOT NULL
            INSERT INTO dbo.SecurityAuditLogs
                (TenantId, VehicleId, TheftIncidentId, SecurityAlertId, Action, Actor, Details)
            VALUES
                (@TenantId, @VehicleId, @IncidentId, @AlertId, @Action, @Actor, @Details)
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, IncidentId = incidentId, AlertId = alertId, Action = action, Actor = actor, Details = details },
            cancellationToken: ct));

    private static void ApplyRuleConfigOverrides(string? configJson, ref int riskPoints, ref int cooldownMinutes)
    {
        if (string.IsNullOrWhiteSpace(configJson))
            return;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(configJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("riskPointsOverride", out var rp) && rp.TryGetInt32(out var rpVal))
                riskPoints = Math.Clamp(rpVal, 0, 100);
            if (root.TryGetProperty("cooldownMinutesOverride", out var cd) && cd.TryGetInt32(out var cdVal))
                cooldownMinutes = Math.Clamp(cdVal, 1, 1440);
        }
        catch
        {
            // Malformed ConfigJson falls back to rule columns.
        }
    }

    private sealed record RuleLookupRow(string Name, string Severity, int RiskPoints, int CooldownMinutes, string? ConfigJson);

    private sealed record OpenAlertCaseRow(long Id, int RiskScore, string RiskLevel, string Title, string Message);

    private sealed record KpiRow(
        int TotalVehicles, int ArmedVehicles, int TotalDevices, int OnlineDevices,
        int FinishedDeliveries, int SentDeliveries, decimal AvgAckMinutes,
        int TotalAlerts30d, int TotalIncidents30d, int RecoveredIncidents30d);

    // ------------------------------------------------------------------
    // Guardian AI auto-arming — tenant settings and scheduling helpers.
    // ------------------------------------------------------------------

    public async Task<GuardianAiSettingsDto> GetSettingsAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstOrDefaultAsync<GuardianAiSettingsDto>(new CommandDefinition("""
            IF OBJECT_ID('dbo.GuardianAiSettings', 'U') IS NOT NULL
            SELECT TenantId, AutoArmEnabled, DefaultAutoArmDelayMinutes, UpdatedAt, UpdatedBy
            FROM dbo.GuardianAiSettings
            WHERE TenantId = @TenantId;
            """,
            new { TenantId = tenantId },
            cancellationToken: ct));

        return row ?? new GuardianAiSettingsDto(tenantId, false, 10, DateTime.UtcNow, null);
    }

    public async Task<GuardianAiSettingsDto> UpsertSettingsAsync(
        int tenantId, UpsertGuardianAiSettingsRequest request, string actor = "system", CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var delay = Math.Clamp(request.DefaultAutoArmDelayMinutes <= 0 ? 10 : request.DefaultAutoArmDelayMinutes, 1, 240);
        var auditActor = string.IsNullOrWhiteSpace(actor) ? "system" : actor;

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.GuardianAiSettings', 'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM dbo.GuardianAiSettings WHERE TenantId = @TenantId)
                BEGIN
                    UPDATE dbo.GuardianAiSettings
                    SET AutoArmEnabled = @AutoArmEnabled,
                        DefaultAutoArmDelayMinutes = @Delay,
                        UpdatedAt = SYSUTCDATETIME(),
                        UpdatedBy = @Actor
                    WHERE TenantId = @TenantId;
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.GuardianAiSettings
                        (TenantId, AutoArmEnabled, DefaultAutoArmDelayMinutes, UpdatedBy)
                    VALUES (@TenantId, @AutoArmEnabled, @Delay, @Actor);
                END
            END
            """,
            new { TenantId = tenantId, request.AutoArmEnabled, Delay = delay, Actor = auditActor },
            cancellationToken: ct));

        await WriteAuditInternalAsync(connection, tenantId, null, null, null,
            "GuardianAiSettingsChanged", auditActor,
            $"AutoArmEnabled={request.AutoArmEnabled}, DefaultAutoArmDelayMinutes={delay}.", ct);

        return await GetSettingsAsync(tenantId, ct);
    }

    public async Task ScheduleAutoArmAsync(
        int tenantId, int vehicleId, DateTime autoArmAtUtc, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (!await HasColumnAsync(connection, "VehicleSecurityProfiles", "AutoArmAt", ct))
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET AutoArmAt = @AutoArmAt,
                UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
              AND ArmingMode = N'Automatic' AND IsArmed = 0;
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, AutoArmAt = autoArmAtUtc },
            cancellationToken: ct));
    }

    public async Task CancelAutoArmAsync(int tenantId, int vehicleId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (!await HasColumnAsync(connection, "VehicleSecurityProfiles", "AutoArmAt", ct))
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET AutoArmAt = NULL,
                UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
              AND AutoArmAt IS NOT NULL;
            """,
            new { TenantId = tenantId, VehicleId = vehicleId },
            cancellationToken: ct));
    }

    public async Task<bool> RecordAuthorizedIgnitionAsync(
        int tenantId, int vehicleId, int driverId, DateTime occurredAtUtc, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (!await HasColumnAsync(connection, "VehicleSecurityProfiles", "LastAuthorizedDriverId", ct))
            return false;

        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET IsArmed = 0,
                AutoArmAt = NULL,
                ArmedLatitude = NULL,
                ArmedLongitude = NULL,
                ArmedAt = NULL,
                LastAuthorizedDriverId = @DriverId,
                LastAuthorizedAt = @OccurredAt,
                CurrentSecurityStatus = N'Driving',
                UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
              AND ArmingMode = N'Automatic';
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, DriverId = driverId, OccurredAt = occurredAtUtc },
            cancellationToken: ct));

        if (rows > 0)
        {
            await WriteAuditInternalAsync(connection, tenantId, vehicleId, null, null,
                "AutoDisarmAuthorizedDriver", "guardian:auto-arm",
                $"Authorised driver {driverId} started vehicle; vehicle disarmed.", ct);
        }

        return rows > 0;
    }

    public async Task<IReadOnlyList<AutoArmCandidateRow>> GetDueAutoArmCandidatesAsync(
        DateTime nowUtc, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (!await HasColumnAsync(connection, "VehicleSecurityProfiles", "AutoArmAt", ct))
            return Array.Empty<AutoArmCandidateRow>();

        var rows = await connection.QueryAsync<AutoArmCandidateRow>(new CommandDefinition("""
            SELECT vsp.TenantId, vsp.VehicleId, vsp.AutoArmAt
            FROM dbo.VehicleSecurityProfiles vsp
            INNER JOIN dbo.GuardianAiSettings gas
                    ON gas.TenantId = vsp.TenantId AND gas.AutoArmEnabled = 1
            INNER JOIN dbo.Tenants tn ON tn.Id = vsp.TenantId AND tn.DeletedAt IS NULL
            WHERE vsp.IsDeleted = 0
              AND vsp.ArmingMode = N'Automatic'
              AND vsp.IsArmed = 0
              AND vsp.AutoArmAt IS NOT NULL
              AND vsp.AutoArmAt <= @Now;
            """,
            new { Now = nowUtc },
            cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<bool> MarkAutoArmedAsync(
        int tenantId, int vehicleId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (!await HasColumnAsync(connection, "VehicleSecurityProfiles", "AutoArmAt", ct))
            return false;

        // Snapshot the current location as the parking anchor (same shape as manual arm).
        var loc = await connection.QueryFirstOrDefaultAsync<(double? Latitude, double? Longitude)?>(new CommandDefinition("""
            SELECT Latitude, Longitude
            FROM dbo.VehicleCurrentLocation
            WHERE VehicleId = @VehicleId
              AND Latitude IS NOT NULL AND Longitude IS NOT NULL
              AND NOT (Latitude = 0 AND Longitude = 0)
            """, new { VehicleId = vehicleId }, cancellationToken: ct));

        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET IsArmed = 1,
                AutoArmAt = NULL,
                ArmedLatitude = COALESCE(@Lat, ArmedLatitude),
                ArmedLongitude = COALESCE(@Lon, ArmedLongitude),
                ArmedAt = @Now,
                CurrentSecurityStatus = N'Protected',
                UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
              AND ArmingMode = N'Automatic'
              AND IsArmed = 0
              AND AutoArmAt IS NOT NULL
              AND AutoArmAt <= @Now;
            """,
            new
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                Now = nowUtc,
                Lat = loc?.Latitude,
                Lon = loc?.Longitude
            },
            cancellationToken: ct));

        if (rows > 0)
        {
            var anchor = loc is not null
                ? $" Anchor ({loc.Value.Latitude:F5}, {loc.Value.Longitude:F5})."
                : string.Empty;
            await WriteAuditInternalAsync(connection, tenantId, vehicleId, null, null,
                "AutoArmFired", "guardian:auto-arm",
                $"Auto-arm countdown elapsed; vehicle armed at {nowUtc:u}.{anchor}", ct);
        }

        return rows > 0;
    }
}
