using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Queues Guardian notifications without an operator:
/// - Owner hierarchy: explicit vehicle owner → active rental customer → assigned driver → tenant OWNER/TENANT_ADMIN
/// - Enforces customer preferences (quiet hours, channel opt-outs, preferred language, automated voice consent)
/// - Supports incremental channel escalation when a grouped case's risk score climbs across tiers
/// - Escalates unanswered High (61–80, after 10m) and Critical (81–100, after 5m) alerts to emergency
///   contacts (SMS, WhatsApp, VoiceCall) + Level 5 SOC (SignalR + on-duty operator SMS/Voice paging).
/// Every query is strictly tenant-scoped.
/// </summary>
public static class GuardianAlertNotifier
{
    public static async Task<IReadOnlyList<GuardianOwnerRecipient>> ResolveOwnersAsync(
        IDbConnection connection, int tenantId, int vehicleId, CancellationToken ct)
    {
        var profile = await connection.QueryFirstOrDefaultAsync<ProfileOwnerRow>(new CommandDefinition("""
            SELECT OwnerUserId, OwnerPhone
            FROM dbo.VehicleSecurityProfiles
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        List<GuardianOwnerRecipient> owners = [];

        // 1) Explicit per-vehicle owner user
        if (profile?.OwnerUserId is int ownerUserId)
        {
            owners = (await connection.QueryAsync<GuardianOwnerRecipient>(new CommandDefinition("""
                SELECT Id AS UserId, Phone, Email
                FROM dbo.Users
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1
                """, new { Id = ownerUserId, TenantId = tenantId }, cancellationToken: ct))).ToList();
        }

        // 2) Active rental customer (if vehicle is currently out on an active rental)
        if (owners.Count == 0 && string.IsNullOrWhiteSpace(profile?.OwnerPhone))
        {
            var hasRentals = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN OBJECT_ID('dbo.RentalBookings', 'U') IS NOT NULL
                             AND OBJECT_ID('dbo.Customers', 'U') IS NOT NULL
                    THEN 1 ELSE 0 END
                """, cancellationToken: ct)) == 1;

            if (hasRentals)
            {
                var rentalCustomer = await connection.QueryFirstOrDefaultAsync<GuardianOwnerRecipient>(new CommandDefinition("""
                    SELECT TOP 1
                        CAST(NULL AS INT) AS UserId,
                        c.Phone,
                        c.Email
                    FROM dbo.RentalBookings rb
                    INNER JOIN dbo.Customers c ON c.Id = rb.CustomerId AND c.TenantId = rb.TenantId AND c.IsDeleted = 0
                    WHERE rb.TenantId = @TenantId
                      AND rb.VehicleId = @VehicleId
                      AND rb.IsDeleted = 0
                      AND rb.Status IN (N'Active', N'PickedUp', N'Confirmed')
                      AND rb.StartAt <= SYSUTCDATETIME()
                      AND rb.EndAt >= SYSUTCDATETIME()
                    ORDER BY rb.StartAt DESC
                    """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

                if (rentalCustomer is not null && (!string.IsNullOrWhiteSpace(rentalCustomer.Phone) || !string.IsNullOrWhiteSpace(rentalCustomer.Email)))
                    owners.Add(rentalCustomer);
            }
        }

        // 3) Currently assigned driver (from AssignmentHistory → Drivers)
        if (owners.Count == 0 && string.IsNullOrWhiteSpace(profile?.OwnerPhone))
        {
            var hasAssignments = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN OBJECT_ID('dbo.AssignmentHistory', 'U') IS NOT NULL
                             AND OBJECT_ID('dbo.Drivers', 'U') IS NOT NULL
                    THEN 1 ELSE 0 END
                """, cancellationToken: ct)) == 1;

            if (hasAssignments)
            {
                var assignedDriver = await connection.QueryFirstOrDefaultAsync<GuardianOwnerRecipient>(new CommandDefinition("""
                    SELECT TOP 1
                        d.UserId,
                        d.Phone,
                        d.Email
                    FROM dbo.AssignmentHistory a
                    INNER JOIN dbo.Drivers d ON d.Id = a.DriverId AND d.TenantId = a.TenantId AND d.IsDeleted = 0
                    WHERE a.TenantId = @TenantId
                      AND a.VehicleId = @VehicleId
                      AND a.IsDeleted = 0
                      AND a.Status = N'Active'
                      AND a.DriverId IS NOT NULL
                    ORDER BY a.StartAt DESC
                    """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

                if (assignedDriver is not null && (assignedDriver.UserId is > 0 || !string.IsNullOrWhiteSpace(assignedDriver.Phone)))
                    owners.Add(assignedDriver);
            }
        }

        // 4) Tenant OWNER fallback, then TENANT_ADMIN fallback (always also ensures a push-capable tenant owner when rental customer has no UserId)
        if (owners.Count == 0)
        {
            owners = await UsersWithRoleAsync(connection, tenantId, "OWNER", ct);
            if (owners.Count == 0)
                owners = await UsersWithRoleAsync(connection, tenantId, "TENANT_ADMIN", ct);
        }

        if (!string.IsNullOrWhiteSpace(profile?.OwnerPhone))
        {
            if (owners.Count == 0)
                owners.Add(new GuardianOwnerRecipient(null, profile!.OwnerPhone, null));
            else
                owners[0] = owners[0] with { Phone = profile!.OwnerPhone };
        }

        return owners;
    }

    public static async Task<IReadOnlyList<GuardianSocOperatorRecipient>> LoadOnDutyOperatorsAsync(
        IDbConnection connection, int tenantId, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.SecurityOperators', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return [];

        var tenantOps = (await connection.QueryAsync<GuardianSocOperatorRecipient>(new CommandDefinition("""
            SELECT Id, FullName, Phone, Email
            FROM dbo.SecurityOperators
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsOnDuty = 1
              AND Phone IS NOT NULL AND LTRIM(RTRIM(Phone)) <> N''
            ORDER BY ActiveIncidentCount ASC, Id ASC
            """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();

        return tenantOps;
    }

    public static async Task<GuardianNotificationPreferenceDto?> ResolvePreferenceAsync(
        IDbConnection connection, int tenantId, int? userId, int vehicleId, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.GuardianNotificationPreferences', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return null;

        // Specificity order: (User + Vehicle) → (User + Any) → (Any + Vehicle) → (Tenant Default)
        return await connection.QueryFirstOrDefaultAsync<GuardianNotificationPreferenceDto>(new CommandDefinition("""
            SELECT TOP 1
                Id, TenantId, UserId, VehicleId, AllowPush, AllowSms, AllowWhatsApp, AllowVoiceCall,
                QuietHoursStartHour, QuietHoursEndHour, BypassQuietHoursForCritical,
                PreferredLanguage, VoiceCallConsentGranted, VoiceCallConsentAt, VoiceCallConsentSource
            FROM dbo.GuardianNotificationPreferences
            WHERE TenantId = @TenantId
              AND IsDeleted = 0
              AND (UserId IS NULL OR (@UserId IS NOT NULL AND UserId = @UserId))
              AND (VehicleId IS NULL OR VehicleId = @VehicleId)
            ORDER BY
                CASE WHEN @UserId IS NOT NULL AND UserId = @UserId AND VehicleId = @VehicleId THEN 0
                     WHEN @UserId IS NOT NULL AND UserId = @UserId AND VehicleId IS NULL THEN 1
                     WHEN UserId IS NULL AND VehicleId = @VehicleId THEN 2
                     ELSE 3 END,
                Id DESC
            """, new { TenantId = tenantId, UserId = userId, VehicleId = vehicleId }, cancellationToken: ct));
    }

    /// <summary>Queues levels 1–3 for a newly raised alert, applying customer preferences & consent.</summary>
    public static async Task<int> QueueInitialAsync(
        IDbConnection connection,
        int tenantId,
        long alertId,
        CancellationToken ct,
        TimeZoneInfo? tenantZone = null,
        SheikhTravelSystem.Application.Features.GuardianAi.GuardianPackageTier? tier = null)
    {
        var alert = await LoadAlertAsync(connection, tenantId, alertId, ct);
        if (alert is null)
            return 0;

        var owners = await ResolveOwnersAsync(connection, tenantId, alert.VehicleId, ct);
        var pref = await ResolvePreferenceAsync(connection, tenantId, owners.FirstOrDefault()?.UserId, alert.VehicleId, ct);
        var localHour = GuardianAlertingPolicy.LocalHour(DateTime.UtcNow, tenantZone ?? TimeZoneInfo.Utc);

        var rawSteps = GuardianAlertingPolicy.BuildInitialSteps(alert.RiskScore, owners);
        var tierFiltered = GuardianAlertingPolicy.ApplyPackageTier(rawSteps, tier);
        var steps = GuardianAlertingPolicy.ApplyPreferences(tierFiltered, pref, alert.RiskScore, localHour);
        var message = GuardianAlertingPolicy.BuildAlertMessage(
            alert.RiskLevel, alert.PlateNumber, alert.VehicleName, alert.Title, pref?.PreferredLanguage);

        await InsertStepsAsync(connection, tenantId, alertId, null, steps, message, ct);
        await WriteAuditAsync(connection, tenantId, alert.VehicleId, alertId, "AlertAutoNotified",
            owners.Count == 0
                ? "No owner user or owner phone found; nothing sent. Set an owner on the vehicle's security profile."
                : steps.Count < rawSteps.Count
                    ? $"Queued {steps.Count}/{rawSteps.Count} owner notification(s) for {alert.RiskLevel} risk ({alert.RiskScore}/100); remaining suppressed by preferences/quiet hours/voice consent."
                    : $"Queued {steps.Count} owner notification(s) for {alert.RiskLevel} risk ({alert.RiskScore}/100).",
            ct);
        return steps.Count;
    }

    /// <summary>
    /// When an existing open alert case absorbs a correlated event and climbs into a higher risk tier,
    /// queues only the newly unlocked owner channels without re-sending already-queued channels.
    /// </summary>
    public static async Task<int> QueueIncrementalAsync(
        IDbConnection connection,
        int tenantId,
        long alertId,
        int previousScore,
        int newScore,
        CancellationToken ct,
        TimeZoneInfo? tenantZone = null,
        SheikhTravelSystem.Application.Features.GuardianAi.GuardianPackageTier? tier = null)
    {
        if (newScore <= previousScore)
            return 0;

        var alert = await LoadAlertAsync(connection, tenantId, alertId, ct);
        if (alert is null)
            return 0;

        var owners = await ResolveOwnersAsync(connection, tenantId, alert.VehicleId, ct);
        var pref = await ResolvePreferenceAsync(connection, tenantId, owners.FirstOrDefault()?.UserId, alert.VehicleId, ct);
        var localHour = GuardianAlertingPolicy.LocalHour(DateTime.UtcNow, tenantZone ?? TimeZoneInfo.Utc);

        var alreadyQueued = (await connection.QueryAsync<(string Channel, string Recipient)>(new CommandDefinition("""
            SELECT Channel, Recipient
            FROM dbo.NotificationDeliveries
            WHERE SecurityAlertId = @AlertId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { AlertId = alertId, TenantId = tenantId }, cancellationToken: ct)))
            .Select(r => $"{r.Channel}|{r.Recipient}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rawSteps = GuardianAlertingPolicy.BuildInitialSteps(newScore, owners)
            .Where(s => !alreadyQueued.Contains($"{s.Channel}|{s.Recipient}"))
            .ToList();

        var tierFiltered = GuardianAlertingPolicy.ApplyPackageTier(rawSteps, tier);
        var steps = GuardianAlertingPolicy.ApplyPreferences(tierFiltered, pref, newScore, localHour);
        if (steps.Count == 0)
            return 0;

        var message = GuardianAlertingPolicy.BuildAlertMessage(
            alert.RiskLevel, alert.PlateNumber, alert.VehicleName, alert.Title, pref?.PreferredLanguage);

        await InsertStepsAsync(connection, tenantId, alertId, null, steps, message, ct);
        await WriteAuditAsync(connection, tenantId, alert.VehicleId, alertId, "AlertCaseEscalated",
            $"Open case risk climbed from {previousScore} to {newScore}; queued {steps.Count} incremental channel(s).", ct);
        return steps.Count;
    }

    /// <summary>
    /// Escalates unanswered alerts:
    /// 1) High-risk (61–80) unanswered past 10 minutes → Level 3 owner follow-up (SMS + Voice if consented).
    /// 2) Critical (81–100) unanswered past 5 minutes → Level 4 emergency contacts (SMS, WhatsApp, Voice)
    ///    + Level 5 SOC (SignalR + on-duty operator SMS/Voice paging).
    /// </summary>
    public static async Task<int> QueueUnansweredEscalationsAsync(
        IDbConnection connection,
        DateTime utcNow,
        CancellationToken ct,
        ITenantTimeZoneResolver? timeZones = null,
        IGuardianEntitlementService? entitlements = null)
    {
        var queued = 0;

        // 1) High-risk (61–80) 10-minute unanswered follow-up (Level 3)
        var highRiskCandidates = (await connection.QueryAsync<AlertRow>(new CommandDefinition("""
            SELECT TOP 25
                sa.Id, sa.TenantId, sa.VehicleId, sa.RiskScore, sa.RiskLevel, sa.Title, sa.Status, sa.CreatedAt,
                v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber
            FROM dbo.SecurityAlerts sa
            INNER JOIN dbo.Vehicles v ON v.Id = sa.VehicleId AND v.TenantId = sa.TenantId
            WHERE sa.IsDeleted = 0
              AND sa.Status = N'Active'
              AND sa.RiskScore > 60 AND sa.RiskScore <= 80
              AND sa.CreatedAt <= @Due
              AND sa.CreatedAt >= @Oldest
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.NotificationDeliveries nd
                  WHERE nd.SecurityAlertId = sa.Id AND nd.TenantId = sa.TenantId
                    AND nd.IsDeleted = 0 AND nd.EscalationLevel >= 3)
            ORDER BY sa.CreatedAt ASC
            """,
            new
            {
                Due = utcNow - GuardianAlertingPolicy.HighRiskFollowUpTimeout,
                Oldest = utcNow - GuardianAlertingPolicy.MaxEscalationAge
            },
            cancellationToken: ct))).ToList();

        foreach (var alert in highRiskCandidates)
        {
            if (!GuardianAlertingPolicy.ShouldFollowUpHighRisk(alert.RiskScore, alert.Status, alert.CreatedAt, utcNow))
                continue;

            var owners = await ResolveOwnersAsync(connection, alert.TenantId, alert.VehicleId, ct);
            var pref = await ResolvePreferenceAsync(connection, alert.TenantId, owners.FirstOrDefault()?.UserId, alert.VehicleId, ct);
            var zone = timeZones is not null ? await timeZones.GetTenantTimeZoneAsync(alert.TenantId, ct) : TimeZoneInfo.Utc;
            var localHour = GuardianAlertingPolicy.LocalHour(utcNow, zone);
            var tier = entitlements is not null ? await entitlements.ResolveTierAsync(connection, alert.TenantId, ct) : null;

            var rawSteps = GuardianAlertingPolicy.BuildHighRiskFollowUpSteps(owners);
            var tierFiltered = GuardianAlertingPolicy.ApplyPackageTier(rawSteps, tier);
            var steps = GuardianAlertingPolicy.ApplyPreferences(tierFiltered, pref, alert.RiskScore, localHour);
            if (steps.Count == 0)
                continue;

            var vehicle = !string.IsNullOrWhiteSpace(alert.PlateNumber) ? alert.PlateNumber : alert.VehicleName;
            var message = $"SheikhGo Guardian FOLLOW-UP: High-risk alert on {vehicle} ({alert.Title}) " +
                          "remains unacknowledged after 10 minutes. Open SheikhGo immediately to verify.";

            await InsertStepsAsync(connection, alert.TenantId, alert.Id, null, steps, message, ct);
            await WriteAuditAsync(connection, alert.TenantId, alert.VehicleId, alert.Id, "HighRiskFollowUpQueued",
                $"High-risk alert unacknowledged after {GuardianAlertingPolicy.HighRiskFollowUpTimeout.TotalMinutes:0} minutes; " +
                $"queued {steps.Count} Level 3 follow-up notification(s).", ct);
            queued += steps.Count;
        }

        // 2) Critical (81–100) 5-minute unanswered escalation (Level 4 + Level 5)
        var criticalCandidates = (await connection.QueryAsync<AlertRow>(new CommandDefinition("""
            SELECT TOP 25
                sa.Id, sa.TenantId, sa.VehicleId, sa.RiskScore, sa.RiskLevel, sa.Title, sa.Status, sa.CreatedAt,
                v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber
            FROM dbo.SecurityAlerts sa
            INNER JOIN dbo.Vehicles v ON v.Id = sa.VehicleId AND v.TenantId = sa.TenantId
            WHERE sa.IsDeleted = 0
              AND sa.Status = N'Active'
              AND sa.RiskScore > 80
              AND sa.CreatedAt <= @Due
              AND sa.CreatedAt >= @Oldest
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.NotificationDeliveries nd
                  WHERE nd.SecurityAlertId = sa.Id AND nd.TenantId = sa.TenantId
                    AND nd.IsDeleted = 0 AND nd.EscalationLevel >= 4)
            ORDER BY sa.CreatedAt ASC
            """,
            new
            {
                Due = utcNow - GuardianAlertingPolicy.OwnerResponseTimeout,
                Oldest = utcNow - GuardianAlertingPolicy.MaxEscalationAge
            },
            cancellationToken: ct))).ToList();

        foreach (var alert in criticalCandidates)
        {
            if (!GuardianAlertingPolicy.ShouldEscalateUnanswered(alert.RiskScore, alert.Status, alert.CreatedAt, utcNow))
                continue;

            var contacts = (await connection.QueryAsync<EmergencyContactDto>(new CommandDefinition("""
                SELECT Id, TenantId, VehicleId, Name, Relationship, PhoneNumber, WhatsAppNumber,
                       Email, PriorityOrder, ReceiveSms, ReceiveWhatsApp, ReceiveVoiceCall, IsActive
                FROM dbo.EmergencyContacts
                WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
                ORDER BY PriorityOrder ASC, Id ASC
                """, new { alert.TenantId, alert.VehicleId }, cancellationToken: ct))).ToList();

            var onDutyOperators = await LoadOnDutyOperatorsAsync(connection, alert.TenantId, ct);
            var tier = entitlements is not null ? await entitlements.ResolveTierAsync(connection, alert.TenantId, ct) : null;
            var rawSteps = GuardianAlertingPolicy.BuildUnansweredSteps(contacts, onDutyOperators);
            var steps = GuardianAlertingPolicy.ApplyPackageTier(rawSteps, tier);
            if (steps.Count == 0)
                continue;
            var vehicle = !string.IsNullOrWhiteSpace(alert.PlateNumber) ? alert.PlateNumber : alert.VehicleName;
            var message = $"SheikhGo Guardian EMERGENCY: {alert.Title} on {vehicle}. " +
                          "The owner has not responded for 5 minutes. Please contact the owner or local police.";

            await InsertStepsAsync(connection, alert.TenantId, alert.Id, null, steps, message, ct);
            await WriteAuditAsync(connection, alert.TenantId, alert.VehicleId, alert.Id, "AlertAutoEscalated",
                $"Owner did not acknowledge within {GuardianAlertingPolicy.OwnerResponseTimeout.TotalMinutes:0} minutes; " +
                $"queued {steps.Count} emergency contact / SOC paging notification(s).", ct);
            queued += steps.Count;
        }

        return queued;
    }

    public static async Task InsertStepsAsync(
        IDbConnection connection,
        int tenantId,
        long? alertId,
        long? incidentId,
        IReadOnlyList<GuardianDeliveryStep> steps,
        string message,
        CancellationToken ct)
    {
        foreach (var step in steps)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.NotificationDeliveries
                    (TenantId, SecurityAlertId, TheftIncidentId, Channel, EscalationLevel, Recipient,
                     RecipientUserId, Message, Status, AttemptCount)
                VALUES
                    (@TenantId, @AlertId, @IncidentId, @Channel, @EscalationLevel, @Recipient,
                     @RecipientUserId, @Message, N'Queued', 0)
                """,
                new
                {
                    TenantId = tenantId,
                    AlertId = alertId,
                    IncidentId = incidentId,
                    step.Channel,
                    step.EscalationLevel,
                    step.Recipient,
                    step.RecipientUserId,
                    Message = message
                },
                cancellationToken: ct));
        }
    }

    private static async Task<List<GuardianOwnerRecipient>> UsersWithRoleAsync(
        IDbConnection connection, int tenantId, string roleCode, CancellationToken ct)
        => (await connection.QueryAsync<GuardianOwnerRecipient>(new CommandDefinition("""
            SELECT DISTINCT u.Id AS UserId, u.Phone, u.Email
            FROM dbo.Users u
            INNER JOIN dbo.UserRoles ur ON ur.UserId = u.Id
            INNER JOIN dbo.Roles r ON r.Id = ur.RoleId AND r.TenantId = u.TenantId AND r.IsActive = 1
            WHERE u.TenantId = @TenantId AND u.IsDeleted = 0 AND u.IsActive = 1 AND r.Code = @RoleCode
            """, new { TenantId = tenantId, RoleCode = roleCode }, cancellationToken: ct))).ToList();

    private static Task<AlertRow?> LoadAlertAsync(
        IDbConnection connection, int tenantId, long alertId, CancellationToken ct)
        => connection.QueryFirstOrDefaultAsync<AlertRow>(new CommandDefinition("""
            SELECT sa.Id, sa.TenantId, sa.VehicleId, sa.RiskScore, sa.RiskLevel, sa.Title, sa.Status, sa.CreatedAt,
                   v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber
            FROM dbo.SecurityAlerts sa
            INNER JOIN dbo.Vehicles v ON v.Id = sa.VehicleId AND v.TenantId = sa.TenantId
            WHERE sa.Id = @AlertId AND sa.TenantId = @TenantId AND sa.IsDeleted = 0
            """, new { AlertId = alertId, TenantId = tenantId }, cancellationToken: ct));

    private static Task WriteAuditAsync(
        IDbConnection connection, int tenantId, int vehicleId, long alertId,
        string action, string details, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.SecurityAuditLogs
                (TenantId, VehicleId, TheftIncidentId, SecurityAlertId, Action, Actor, Details)
            VALUES
                (@TenantId, @VehicleId, NULL, @AlertId, @Action, N'guardian-monitor', @Details)
            """,
            new { TenantId = tenantId, VehicleId = vehicleId, AlertId = alertId, Action = action, Details = details },
            cancellationToken: ct));

    private sealed record ProfileOwnerRow(int? OwnerUserId, string? OwnerPhone);

    private sealed record AlertRow(
        long Id, int TenantId, int VehicleId, int RiskScore, string RiskLevel, string Title,
        string Status, DateTime CreatedAt, string? VehicleName, string? PlateNumber);
}
