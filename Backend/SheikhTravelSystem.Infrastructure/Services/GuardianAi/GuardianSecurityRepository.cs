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
                ISNULL(vsp.CurrentSecurityStatus, N'Protected') AS SecurityStatus,
                ISNULL(vsp.LastRiskScore, 0) AS LastRiskScore,
                vsp.LastEvaluatedAt,
                (SELECT COUNT(1) FROM dbo.SecurityAlerts sa
                 WHERE sa.VehicleId = v.Id AND sa.IsDeleted = 0 AND sa.Status = N'Active') AS ActiveAlertCount
            FROM dbo.Vehicles v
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

        return new GuardianOverviewDto(
            TotalProtectedVehicles: vehicles.Count,
            ArmedVehicles: vehicles.Count(v => v.IsArmed),
            OnlineDevices: vehicles.Count(v => v.IsOnline),
            OfflineDevices: vehicles.Count(v => !string.IsNullOrWhiteSpace(v.TrackerImei) && !v.IsOnline),
            ActiveSecurityAlerts: activeAlerts,
            CriticalAlerts: criticalAlerts,
            TamperEvents24h: tamper24h,
            Vehicles: vehicles);
    }

    public async Task<VehicleSecurityProfileDto> GetOrCreateProfileAsync(
        int tenantId, int vehicleId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        await EnsureVehicleBelongsToTenantAsync(connection, tenantId, vehicleId, ct);

        var existing = await connection.QueryFirstOrDefaultAsync<VehicleSecurityProfileDto>(new CommandDefinition("""
            SELECT Id, TenantId, VehicleId, IsArmed, ArmMode, AuthorizedStartHour, AuthorizedEndHour,
                   AlertOnUnauthorizedIgnition, AlertOnUnauthorizedMovement, AlertOnPowerCut,
                   AlertOnGeofenceExit, AlertOnOffline, AlertOnTamper,
                   CurrentSecurityStatus, LastRiskScore, LastEvaluatedAt
            FROM dbo.VehicleSecurityProfiles
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        if (existing is not null)
            return existing;

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.VehicleSecurityProfiles (TenantId, VehicleId)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @VehicleId)
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return new VehicleSecurityProfileDto(
            id, tenantId, vehicleId, false, "Manual", null, null,
            true, true, true, true, true, true, "Protected", 0, null);
    }

    public async Task<VehicleSecurityProfileDto> UpsertProfileAsync(
        int tenantId, int vehicleId, UpsertVehicleSecurityProfileDto dto, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        await EnsureVehicleBelongsToTenantAsync(connection, tenantId, vehicleId, ct);

        var armMode = string.IsNullOrWhiteSpace(dto.ArmMode) ? "Manual" : dto.ArmMode.Trim();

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
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled
                FROM dbo.SecurityRules
                WHERE IsDeleted = 0
                ORDER BY CASE WHEN TenantId IS NULL THEN 0 ELSE 1 END, RiskPoints DESC, Name ASC
                """, cancellationToken: ct));
            return allRows.ToList();
        }

        // Prefer tenant-specific override over global default per RuleKey.
        var scoped = await connection.QueryAsync<SecurityRuleDto>(new CommandDefinition("""
            WITH Ranked AS (
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled,
                       ROW_NUMBER() OVER (
                           PARTITION BY RuleKey
                           ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END, Id DESC
                       ) AS rn
                FROM dbo.SecurityRules
                WHERE IsDeleted = 0 AND (TenantId = @TenantId OR TenantId IS NULL)
            )
            SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled
            FROM Ranked
            WHERE rn = 1
            ORDER BY RiskPoints DESC, Name ASC
            """, new { TenantId = tenantId.Value }, cancellationToken: ct));

        return scoped.ToList();
    }

    public async Task<SecurityRuleDto?> UpdateRuleAsync(
        int? tenantId, int ruleId, UpdateSecurityRuleRequest request, CancellationToken ct = default)
    {
        var riskPoints = Math.Clamp(request.RiskPoints, 0, 100);
        var cooldown = Math.Clamp(request.CooldownMinutes, 1, 1440);

        using var connection = dbFactory.CreateConnection();
        var target = await connection.QueryFirstOrDefaultAsync<SecurityRuleDto>(new CommandDefinition("""
            SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled
            FROM dbo.SecurityRules
            WHERE Id = @RuleId AND IsDeleted = 0
            """, new { RuleId = ruleId }, cancellationToken: ct));

        if (target is null)
            return null;

        // Prevent tenant admins from mutating another tenant's rule.
        if (tenantId.HasValue && target.TenantId.HasValue && target.TenantId.Value != tenantId.Value)
            return null;

        // If a tenant admin edits a global default (TenantId IS NULL), upsert a tenant-scoped override instead.
        if (tenantId.HasValue && target.TenantId is null)
        {
            var existingOverrideId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
                SELECT TOP 1 Id FROM dbo.SecurityRules
                WHERE TenantId = @TenantId AND RuleKey = @RuleKey AND IsDeleted = 0
                """, new { TenantId = tenantId.Value, target.RuleKey }, cancellationToken: ct));

            int effectiveId;
            if (existingOverrideId.HasValue)
            {
                effectiveId = existingOverrideId.Value;
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.SecurityRules
                    SET RiskPoints = @RiskPoints, CooldownMinutes = @Cooldown, IsEnabled = @IsEnabled, UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                    """, new { Id = effectiveId, TenantId = tenantId.Value, RiskPoints = riskPoints, Cooldown = cooldown, request.IsEnabled }, cancellationToken: ct));
            }
            else
            {
                effectiveId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    INSERT INTO dbo.SecurityRules
                        (TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled)
                    OUTPUT INSERTED.Id
                    VALUES
                        (@TenantId, NULL, @RuleKey, @Name, @EventType, @Severity, @RiskPoints, @Cooldown, @IsEnabled)
                    """, new
                    {
                        TenantId = tenantId.Value,
                        target.RuleKey,
                        target.Name,
                        target.EventType,
                        target.Severity,
                        RiskPoints = riskPoints,
                        Cooldown = cooldown,
                        request.IsEnabled
                    }, cancellationToken: ct));
            }

            return await connection.QueryFirstOrDefaultAsync<SecurityRuleDto>(new CommandDefinition("""
                SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled
                FROM dbo.SecurityRules
                WHERE Id = @Id AND IsDeleted = 0
                """, new { Id = effectiveId }, cancellationToken: ct));
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.SecurityRules
            SET RiskPoints = @RiskPoints,
                CooldownMinutes = @Cooldown,
                IsEnabled = @IsEnabled,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @RuleId AND IsDeleted = 0
            """, new { RuleId = ruleId, RiskPoints = riskPoints, Cooldown = cooldown, request.IsEnabled }, cancellationToken: ct));

        return await connection.QueryFirstOrDefaultAsync<SecurityRuleDto>(new CommandDefinition("""
            SELECT Id, TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled
            FROM dbo.SecurityRules
            WHERE Id = @RuleId AND IsDeleted = 0
            """, new { RuleId = ruleId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<SecurityAlertDto>> GetAlertsAsync(
        int? tenantId, string? status, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<SecurityAlertDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                sa.Id, sa.TenantId, sa.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(sa.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                sa.SecurityEventId, sa.RiskScore, sa.RiskLevel, sa.Title, sa.Message,
                sa.Status, sa.CreatedAt, sa.AcknowledgedAt, sa.AcknowledgedBy, sa.ResolvedAt, sa.ResolvedBy
            FROM dbo.SecurityAlerts sa
            LEFT JOIN dbo.Vehicles v ON v.Id = sa.VehicleId
            WHERE sa.IsDeleted = 0
              AND (@TenantId IS NULL OR sa.TenantId = @TenantId)
              AND (@Status IS NULL OR sa.Status = @Status)
            ORDER BY sa.CreatedAt DESC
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
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.SecurityAlerts
            SET Status = N'Acknowledged',
                AcknowledgedAt = SYSUTCDATETIME(),
                AcknowledgedBy = @Actor
            WHERE Id = @AlertId
              AND IsDeleted = 0
              AND Status = N'Active'
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { AlertId = alertId, TenantId = tenantId, Actor = actor }, cancellationToken: ct));

        return affected > 0;
    }

    public async Task<bool> ResolveAlertAsync(int? tenantId, long alertId, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var vehicleId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT VehicleId FROM dbo.SecurityAlerts
            WHERE Id = @AlertId AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { AlertId = alertId, TenantId = tenantId }, cancellationToken: ct));

        if (vehicleId is null)
            return false;

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.SecurityAlerts
            SET Status = N'Resolved',
                ResolvedAt = SYSUTCDATETIME(),
                ResolvedBy = @Actor,
                AcknowledgedAt = COALESCE(AcknowledgedAt, SYSUTCDATETIME()),
                AcknowledgedBy = COALESCE(AcknowledgedBy, @Actor)
            WHERE Id = @AlertId AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId);

            IF NOT EXISTS (
                SELECT 1 FROM dbo.SecurityAlerts
                WHERE VehicleId = @VehicleId AND IsDeleted = 0 AND Status = N'Active')
            BEGIN
                UPDATE dbo.VehicleSecurityProfiles
                SET CurrentSecurityStatus = N'Protected',
                    LastRiskScore = 0,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE VehicleId = @VehicleId AND IsDeleted = 0;
            END
            """, new { AlertId = alertId, TenantId = tenantId, Actor = actor, VehicleId = vehicleId.Value }, cancellationToken: ct));

        return true;
    }

    public async Task<GuardianRiskEvaluationResult> EvaluateAndRecordEventAsync(
        int tenantId, EvaluateSecurityEventRequest request, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var occurredAt = request.OccurredAtUtc ?? DateTime.UtcNow;
        var profile = await GetOrCreateProfileAsync(tenantId, request.VehicleId, ct);

        var rule = await connection.QueryFirstOrDefaultAsync<RuleLookupRow>(new CommandDefinition("""
            SELECT TOP 1 Name, Severity, RiskPoints, CooldownMinutes
            FROM dbo.SecurityRules
            WHERE EventType = @EventType AND IsDeleted = 0 AND IsEnabled = 1
              AND (TenantId = @TenantId OR TenantId IS NULL)
            ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END
            """, new { request.EventType, TenantId = tenantId }, cancellationToken: ct));

        var basePoints = rule?.RiskPoints ?? 30;
        var severity = rule?.Severity ?? "Medium";
        var ruleTitle = rule?.Name ?? request.EventType;
        var cooldownMinutes = rule?.CooldownMinutes ?? 5;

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
        if (scoreOutput.RiskScore > 30)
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
                alertId = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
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
                        Message = request.Message ?? $"{ruleTitle} detected (Risk Score: {scoreOutput.RiskScore}/100). {scoreOutput.RecommendedAction}"
                    },
                    cancellationToken: ct));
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
                Status = scoreOutput.SecurityStatus,
                scoreOutput.RiskScore,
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
            scoreOutput.RiskScore,
            scoreOutput.RiskLevel,
            scoreOutput.SecurityStatus,
            alertId.HasValue,
            scoreOutput.RecommendedAction);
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
        int tenantId, int vehicleId, SetVehicleSecurityOwnerRequest request, CancellationToken ct = default)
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

        return await GetOwnerAsync(tenantId, vehicleId, ct);
    }

    public async Task<GuardianKpisDto> GetKpisAsync(int? tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstAsync<KpiRow>(new CommandDefinition("""
            SELECT
                (SELECT COUNT(1) FROM dbo.Vehicles WHERE IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalVehicles,
                (SELECT COUNT(1) FROM dbo.VehicleSecurityProfiles WHERE IsDeleted = 0 AND IsArmed = 1 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS ArmedVehicles,
                (SELECT COUNT(1) FROM dbo.GpsDevices WHERE IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalDevices,
                (SELECT COUNT(1) FROM dbo.GpsDevices WHERE IsDeleted = 0 AND LastSeenAt IS NOT NULL AND LastSeenAt > DATEADD(minute, -30, GETUTCDATE()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS OnlineDevices,
                (SELECT COUNT(1) FROM dbo.NotificationDeliveries WHERE IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalDeliveries,
                (SELECT COUNT(1) FROM dbo.NotificationDeliveries WHERE IsDeleted = 0 AND Status IN (N'Sent', N'Acknowledged') AND (@TenantId IS NULL OR TenantId = @TenantId)) AS SentDeliveries,
                (SELECT ISNULL(AVG(CAST(DATEDIFF(MINUTE, CreatedAt, AcknowledgedAt) AS DECIMAL(10,2))), 0)
                 FROM dbo.SecurityAlerts WHERE IsDeleted = 0 AND AcknowledgedAt IS NOT NULL AND (@TenantId IS NULL OR TenantId = @TenantId)) AS AvgAckMinutes,
                (SELECT COUNT(1) FROM dbo.SecurityAlerts WHERE IsDeleted = 0 AND CreatedAt >= DATEADD(DAY, -30, SYSUTCDATETIME()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalAlerts30d,
                (SELECT COUNT(1) FROM dbo.TheftIncidents WHERE IsDeleted = 0 AND ReportedAt >= DATEADD(DAY, -30, SYSUTCDATETIME()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS TotalIncidents30d,
                (SELECT COUNT(1) FROM dbo.TheftIncidents WHERE IsDeleted = 0 AND Status = N'Recovered' AND ReportedAt >= DATEADD(DAY, -30, SYSUTCDATETIME()) AND (@TenantId IS NULL OR TenantId = @TenantId)) AS RecoveredIncidents30d
            """, new { TenantId = tenantId }, cancellationToken: ct));

        var availability = row.TotalDevices > 0
            ? Math.Round((decimal)row.OnlineDevices / row.TotalDevices * 100m, 1)
            : 100m;
        var deliveryRate = row.TotalDeliveries > 0
            ? Math.Round((decimal)row.SentDeliveries / row.TotalDeliveries * 100m, 1)
            : 100m;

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

    private sealed record RuleLookupRow(string Name, string Severity, int RiskPoints, int CooldownMinutes);

    private sealed record KpiRow(
        int TotalVehicles, int ArmedVehicles, int TotalDevices, int OnlineDevices,
        int TotalDeliveries, int SentDeliveries, decimal AvgAckMinutes,
        int TotalAlerts30d, int TotalIncidents30d, int RecoveredIncidents30d);
}
