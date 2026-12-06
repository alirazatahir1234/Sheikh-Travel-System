using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Queues Guardian notifications without an operator:
/// levels 1–3 to the vehicle owner as soon as an alert is raised, and levels 4–5
/// (emergency contacts + SOC) when a critical alert stays unacknowledged past
/// <see cref="GuardianAlertingPolicy.OwnerResponseTimeout"/>. Every query is tenant-scoped.
/// </summary>
public static class GuardianAlertNotifier
{
    /// <summary>
    /// The vehicle's owner from its security profile; otherwise the tenant's active OWNER users,
    /// then TENANT_ADMIN users when the tenant has no OWNER. Profile OwnerPhone overrides the
    /// first recipient's phone.
    /// </summary>
    public static async Task<IReadOnlyList<GuardianOwnerRecipient>> ResolveOwnersAsync(
        IDbConnection connection, int tenantId, int vehicleId, CancellationToken ct)
    {
        var profile = await connection.QueryFirstOrDefaultAsync<ProfileOwnerRow>(new CommandDefinition("""
            SELECT OwnerUserId, OwnerPhone
            FROM dbo.VehicleSecurityProfiles
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        List<GuardianOwnerRecipient> owners;
        if (profile?.OwnerUserId is int ownerUserId)
        {
            owners = (await connection.QueryAsync<GuardianOwnerRecipient>(new CommandDefinition("""
                SELECT Id AS UserId, Phone, Email
                FROM dbo.Users
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1
                """, new { Id = ownerUserId, TenantId = tenantId }, cancellationToken: ct))).ToList();
        }
        else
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

    /// <summary>Queues levels 1–3 for a newly raised alert. Returns the number of deliveries queued.</summary>
    public static async Task<int> QueueInitialAsync(
        IDbConnection connection, int tenantId, long alertId, CancellationToken ct)
    {
        var alert = await LoadAlertAsync(connection, tenantId, alertId, ct);
        if (alert is null)
            return 0;

        var owners = await ResolveOwnersAsync(connection, tenantId, alert.VehicleId, ct);
        var steps = GuardianAlertingPolicy.BuildInitialSteps(alert.RiskScore, owners);
        var message = GuardianAlertingPolicy.BuildAlertMessage(
            alert.RiskLevel, alert.PlateNumber, alert.VehicleName, alert.Title);

        await InsertStepsAsync(connection, tenantId, alertId, null, steps, message, ct);
        await WriteAuditAsync(connection, tenantId, alert.VehicleId, alertId, "AlertAutoNotified",
            owners.Count == 0
                ? "No owner user or owner phone found; nothing sent. Set an owner on the vehicle's security profile."
                : $"Queued {steps.Count} owner notification(s) for {alert.RiskLevel} risk ({alert.RiskScore}/100).",
            ct);
        return steps.Count;
    }

    /// <summary>
    /// Queues levels 4–5 for critical alerts the owner has not acknowledged in time.
    /// Each alert escalates once (skipped when any level ≥ 4 delivery already exists).
    /// </summary>
    public static async Task<int> QueueUnansweredEscalationsAsync(
        IDbConnection connection, DateTime utcNow, CancellationToken ct)
    {
        var candidates = (await connection.QueryAsync<AlertRow>(new CommandDefinition("""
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

        var queued = 0;
        foreach (var alert in candidates)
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

            var steps = GuardianAlertingPolicy.BuildUnansweredSteps(contacts);
            var vehicle = !string.IsNullOrWhiteSpace(alert.PlateNumber) ? alert.PlateNumber : alert.VehicleName;
            var message = $"SheikhGo Guardian EMERGENCY: {alert.Title} on {vehicle}. " +
                          "The owner has not responded for 5 minutes. Please contact the owner or local police.";

            await InsertStepsAsync(connection, alert.TenantId, alert.Id, null, steps, message, ct);
            await WriteAuditAsync(connection, alert.TenantId, alert.VehicleId, alert.Id, "AlertAutoEscalated",
                $"Owner did not acknowledge within {GuardianAlertingPolicy.OwnerResponseTimeout.TotalMinutes:0} minutes; " +
                $"queued {steps.Count} emergency contact / SOC notification(s).", ct);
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
