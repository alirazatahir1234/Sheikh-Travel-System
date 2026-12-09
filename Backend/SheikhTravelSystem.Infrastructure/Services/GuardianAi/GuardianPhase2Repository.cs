using System.Security.Cryptography;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianPhase2Repository(
    IDbConnectionFactory dbFactory,
    IGuardianEscalationPlanner escalationPlanner) : IGuardianPhase2Repository
{
    public async Task<IReadOnlyList<SecurityRiskAssessmentDto>> GetRiskAssessmentsAsync(
        int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<SecurityRiskAssessmentDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                ra.Id, ra.TenantId, ra.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(ra.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ra.SecurityEventId, ra.RiskScore, ra.RiskLevel,
                ra.CorrelatedFactorsJson, ra.AssessmentSummary, ra.AssessedAt
            FROM dbo.SecurityRiskAssessments ra
            LEFT JOIN dbo.Vehicles v ON v.Id = ra.VehicleId
            WHERE ra.IsDeleted = 0
              AND (@TenantId IS NULL OR ra.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR ra.VehicleId = @VehicleId)
            ORDER BY ra.AssessedAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<IReadOnlyList<EmergencyContactDto>> GetEmergencyContactsAsync(
        int tenantId, int vehicleId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<EmergencyContactDto>(new CommandDefinition("""
            SELECT Id, TenantId, VehicleId, Name, Relationship, PhoneNumber, WhatsAppNumber,
                   Email, PriorityOrder, ReceiveSms, ReceiveWhatsApp, ReceiveVoiceCall, IsActive
            FROM dbo.EmergencyContacts
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0
            ORDER BY PriorityOrder ASC, Id ASC
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<EmergencyContactDto> AddEmergencyContactAsync(
        int tenantId, int vehicleId, UpsertEmergencyContactDto dto, string actor = "operator", CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.EmergencyContacts
                (TenantId, VehicleId, Name, Relationship, PhoneNumber, WhatsAppNumber, Email,
                 PriorityOrder, ReceiveSms, ReceiveWhatsApp, ReceiveVoiceCall, IsActive)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @VehicleId, @Name, @Relationship, @PhoneNumber, @WhatsAppNumber, @Email,
                 @PriorityOrder, @ReceiveSms, @ReceiveWhatsApp, @ReceiveVoiceCall, 1)
            """,
            new
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                Name = dto.Name.Trim(),
                dto.Relationship,
                PhoneNumber = dto.PhoneNumber.Trim(),
                dto.WhatsAppNumber,
                dto.Email,
                dto.PriorityOrder,
                dto.ReceiveSms,
                dto.ReceiveWhatsApp,
                dto.ReceiveVoiceCall
            },
            cancellationToken: ct));

        await WriteAuditAsync(
            connection, tenantId, vehicleId, null, null,
            "EmergencyContactAdded", actor,
            $"Added emergency contact '{dto.Name.Trim()}' ({PhoneMasker.MaskLastThree(dto.PhoneNumber)}, SMS={dto.ReceiveSms}, WA={dto.ReceiveWhatsApp}, Voice={dto.ReceiveVoiceCall}).",
            ct);

        return new EmergencyContactDto(
            id, tenantId, vehicleId, dto.Name.Trim(), dto.Relationship, dto.PhoneNumber.Trim(),
            dto.WhatsAppNumber, dto.Email, dto.PriorityOrder, dto.ReceiveSms, dto.ReceiveWhatsApp,
            dto.ReceiveVoiceCall, true);
    }

    public async Task<bool> DeleteEmergencyContactAsync(
        int tenantId, int contactId, string actor = "operator", CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var existing = await connection.QueryFirstOrDefaultAsync<(int VehicleId, string Name, string PhoneNumber)?>(new CommandDefinition("""
            SELECT VehicleId, Name, PhoneNumber
            FROM dbo.EmergencyContacts
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = contactId, TenantId = tenantId }, cancellationToken: ct));

        if (existing is null)
            return false;

        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.EmergencyContacts
            SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = contactId, TenantId = tenantId }, cancellationToken: ct));

        if (affected > 0)
        {
            await WriteAuditAsync(
                connection, tenantId, existing.Value.VehicleId, null, null,
                "EmergencyContactDeleted", actor,
                $"Removed emergency contact #{contactId} ('{existing.Value.Name}', {PhoneMasker.MaskLastThree(existing.Value.PhoneNumber)}).",
                ct);
        }

        return affected > 0;
    }

    public async Task<IReadOnlyList<NotificationDeliveryDto>> GetDeliveriesAsync(
        int? tenantId, long? alertId = null, long? incidentId = null, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<NotificationDeliveryDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                Id, TenantId, SecurityAlertId, TheftIncidentId, Channel, EscalationLevel,
                Recipient, Status, AttemptCount, ProviderReference, LastAttemptAt, CreatedAt
            FROM dbo.NotificationDeliveries
            WHERE IsDeleted = 0
              AND (@TenantId IS NULL OR TenantId = @TenantId)
              AND (@AlertId IS NULL OR SecurityAlertId = @AlertId)
              AND (@IncidentId IS NULL OR TheftIncidentId = @IncidentId)
            ORDER BY CreatedAt DESC, EscalationLevel ASC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, AlertId = alertId, IncidentId = incidentId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<IReadOnlyList<NotificationDeliveryDto>> EscalateAlertAsync(
        int? tenantId, long alertId, int targetLevel, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var alert = await connection.QueryFirstOrDefaultAsync<AlertRow>(new CommandDefinition("""
            SELECT sa.Id, sa.TenantId, sa.VehicleId, sa.RiskScore, sa.RiskLevel, sa.Title,
                   v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber
            FROM dbo.SecurityAlerts sa
            LEFT JOIN dbo.Vehicles v ON v.Id = sa.VehicleId AND v.TenantId = sa.TenantId
            WHERE sa.Id = @AlertId AND sa.IsDeleted = 0 AND (@TenantId IS NULL OR sa.TenantId = @TenantId)
            """, new { AlertId = alertId, TenantId = tenantId }, cancellationToken: ct));

        if (alert is null)
            return [];

        var contacts = await GetEmergencyContactsAsync(alert.TenantId, alert.VehicleId, ct);
        var owners = await GuardianAlertNotifier.ResolveOwnersAsync(connection, alert.TenantId, alert.VehicleId, ct);
        var primaryOwner = owners.FirstOrDefault();
        var ownerPhone = primaryOwner?.Phone;
        var ownerEmail = primaryOwner?.Email;
        var message = GuardianAlertingPolicy.BuildAlertMessage(
            alert.RiskLevel, alert.PlateNumber, alert.VehicleName, alert.Title);

        var clampedTarget = Math.Clamp(targetLevel, 1, 5);
        var effectiveScore = clampedTarget switch
        {
            <= 1 => Math.Max(alert.RiskScore, 45),
            2 => Math.Max(alert.RiskScore, 70),
            _ => Math.Max(alert.RiskScore, 90)
        };

        var alreadyQueued = (await connection.QueryAsync<(string Channel, string Recipient)>(new CommandDefinition("""
            SELECT Channel, Recipient
            FROM dbo.NotificationDeliveries
            WHERE SecurityAlertId = @AlertId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { AlertId = alert.Id, alert.TenantId }, cancellationToken: ct)))
            .Select(r => $"{r.Channel}|{r.Recipient}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var plan = escalationPlanner.BuildEscalationPlan(effectiveScore, ownerPhone, ownerEmail, contacts)
            .Where(s => s.EscalationLevel <= clampedTarget)
            .ToList();

        // Level 5 also pages on-duty SOC operators via SMS + VoiceCall alongside the SignalR broadcast.
        if (clampedTarget >= 5)
        {
            var onDutyOps = await GuardianAlertNotifier.LoadOnDutyOperatorsAsync(connection, alert.TenantId, ct);
            foreach (var op in onDutyOps.Where(o => !string.IsNullOrWhiteSpace(o.Phone)))
            {
                var phone = op.Phone!.Trim();
                plan.Add(new PlannedEscalationStep(5, "Sms", phone, $"Level 5: SOC SMS page to {op.FullName}"));
                plan.Add(new PlannedEscalationStep(5, "VoiceCall", phone, $"Level 5: SOC voice page to {op.FullName}"));
            }
        }

        var dedupedPlan = plan
            .Where(s => alreadyQueued.Add($"{s.Channel}|{s.Recipient}"))
            .ToList();

        var created = new List<NotificationDeliveryDto>();
        foreach (var step in dedupedPlan)
        {
            var recipientUserId = string.Equals(step.Channel, "Push", StringComparison.OrdinalIgnoreCase)
                ? primaryOwner?.UserId
                : null;
            var deliveryId = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
                INSERT INTO dbo.NotificationDeliveries
                    (TenantId, SecurityAlertId, Channel, EscalationLevel, Recipient, RecipientUserId,
                     Message, Status, AttemptCount, ResponsePayload)
                OUTPUT INSERTED.Id
                VALUES
                    (@TenantId, @AlertId, @Channel, @EscalationLevel, @Recipient, @RecipientUserId,
                     @Message, N'Queued', 0, @Summary)
                """,
                new
                {
                    alert.TenantId,
                    AlertId = alert.Id,
                    step.Channel,
                    step.EscalationLevel,
                    step.Recipient,
                    RecipientUserId = recipientUserId,
                    Message = message,
                    step.Summary
                },
                cancellationToken: ct));

            created.Add(new NotificationDeliveryDto(
                deliveryId, alert.TenantId, alert.Id, null, step.Channel, step.EscalationLevel,
                step.Recipient, "Queued", 0, null, null, DateTime.UtcNow));
        }

        await WriteAuditAsync(
            connection, alert.TenantId, alert.VehicleId, null, alert.Id,
            "AlertEscalated", actor, $"Escalated alert #{alert.Id} to Level {clampedTarget} ({created.Count} delivery steps queued).", ct);

        return created;
    }

    public async Task<IReadOnlyList<TheftIncidentDto>> GetTheftIncidentsAsync(
        int? tenantId, string? status = null, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<TheftIncidentDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                ti.Id, ti.TenantId, ti.IncidentNumber, ti.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(ti.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ti.ReportedByName, ti.DeviceImei, ti.LastKnownLatitude, ti.LastKnownLongitude,
                ti.LastKnownAddress, ti.ReportedAt, ti.Status, ti.AssignedOperatorName,
                ti.LiveShareToken, ti.LiveShareExpiresAt, ti.PoliceReportReference,
                ti.RecoveryNotes, ti.ClosedAt, t.Name AS CompanyName
            FROM dbo.TheftIncidents ti
            LEFT JOIN dbo.Vehicles v ON v.Id = ti.VehicleId
            LEFT JOIN dbo.Tenants t ON t.Id = ti.TenantId
            WHERE ti.IsDeleted = 0
              AND (@TenantId IS NULL OR ti.TenantId = @TenantId)
              AND (@Status IS NULL OR ti.Status = @Status)
            ORDER BY ti.ReportedAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId, Status = status }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<TheftIncidentDto> ReportVehicleStolenAsync(
        int tenantId, int? userId, string actorName, ReportVehicleStolenRequest request, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();

        var snapshot = await connection.QueryFirstOrDefaultAsync<VehicleSnapshotRow>(new CommandDefinition("""
            SELECT TOP 1
                v.Id AS VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                gd.UniqueId AS DeviceImei,
                vcl.Latitude, vcl.Longitude, vcl.Address, vcl.Speed, vcl.Heading, vcl.Ignition
            FROM dbo.Vehicles v
            LEFT JOIN dbo.GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """, new { request.VehicleId, TenantId = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException($"Vehicle {request.VehicleId} not found for tenant {tenantId}.");

        var hasSeq = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.Seq_GuardianIncidentNumber', 'SO') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        string incidentNumber;
        if (hasSeq)
        {
            var seqVal = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                "SELECT NEXT VALUE FOR dbo.Seq_GuardianIncidentNumber", cancellationToken: ct));
            incidentNumber = $"SG-INC-{DateTime.UtcNow:yyyyMMdd}-{seqVal:D6}";
        }
        else
        {
            var randHex = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
            incidentNumber = $"SG-INC-{DateTime.UtcNow:yyyyMMdd}-{randHex}";
        }

        var shareToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)).ToLowerInvariant();
        // Configurable TTL (default 24 hours, max 7 days) instead of an unconditional 7-day public link.
        var ttlHours = Math.Clamp(request.LiveShareTtlHours ?? 24, 1, 168);
        var expiresAt = DateTime.UtcNow.AddHours(ttlHours);

        var incidentId = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO dbo.TheftIncidents
                (TenantId, IncidentNumber, VehicleId, ReportedByUserId, ReportedByName, DeviceImei,
                 LastKnownLatitude, LastKnownLongitude, LastKnownAddress, ReportedAt, Status,
                 LiveShareToken, LiveShareExpiresAt, PoliceReportReference, RecoveryNotes)
            OUTPUT INSERTED.Id
            VALUES
                (@TenantId, @IncidentNumber, @VehicleId, @UserId, @ActorName, @DeviceImei,
                 @Latitude, @Longitude, @Address, SYSUTCDATETIME(), N'Open',
                 @ShareToken, @ExpiresAt, @PoliceRef, @Notes)
            """,
            new
            {
                TenantId = tenantId,
                IncidentNumber = incidentNumber,
                request.VehicleId,
                UserId = userId,
                ActorName = actorName,
                snapshot.DeviceImei,
                snapshot.Latitude,
                snapshot.Longitude,
                snapshot.Address,
                ShareToken = shareToken,
                ExpiresAt = expiresAt,
                PoliceRef = request.PoliceReportReference,
                Notes = request.Notes
            },
            cancellationToken: ct));

        if (snapshot.Latitude.HasValue && snapshot.Longitude.HasValue)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.IncidentLocations
                    (TenantId, TheftIncidentId, Latitude, Longitude, Speed, Heading, Ignition, RecordedAt)
                VALUES
                    (@TenantId, @IncidentId, @Latitude, @Longitude, @Speed, @Heading, @Ignition, SYSUTCDATETIME())
                """,
                new
                {
                    TenantId = tenantId,
                    IncidentId = incidentId,
                    Latitude = snapshot.Latitude.Value,
                    Longitude = snapshot.Longitude.Value,
                    snapshot.Speed,
                    snapshot.Heading,
                    snapshot.Ignition
                },
                cancellationToken: ct));
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.VehicleSecurityProfiles
            SET CurrentSecurityStatus = N'Critical',
                LastRiskScore = 100,
                LastEvaluatedAt = SYSUTCDATETIME(),
                UpdatedAt = SYSUTCDATETIME()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0;
            """, new { request.VehicleId, TenantId = tenantId }, cancellationToken: ct));

        // Queue Level 4 Emergency Contacts (SMS, WhatsApp, VoiceCall) + Level 5 SOC (SignalR + on-duty operator SMS/Voice paging)
        var contacts = await GetEmergencyContactsAsync(tenantId, request.VehicleId, ct);
        var onDutyOps = await GuardianAlertNotifier.LoadOnDutyOperatorsAsync(connection, tenantId, ct);
        var emergencySteps = GuardianAlertingPolicy.BuildUnansweredSteps(contacts, onDutyOps);
        var incidentMsg = $"Emergency theft incident {incidentNumber} reported for {snapshot.VehicleName} ({snapshot.PlateNumber}).";
        await GuardianAlertNotifier.InsertStepsAsync(connection, tenantId, null, incidentId, emergencySteps, incidentMsg, ct);

        await WriteAuditAsync(
            connection, tenantId, request.VehicleId, incidentId, null,
            "VehicleReportedStolen", actorName,
            $"Incident {incidentNumber} created (share TTL {ttlHours}h; {emergencySteps.Count} escalation deliveries queued).", ct);

        return new TheftIncidentDto(
            incidentId, tenantId, incidentNumber, request.VehicleId, snapshot.VehicleName, snapshot.PlateNumber,
            actorName, snapshot.DeviceImei, snapshot.Latitude, snapshot.Longitude, snapshot.Address,
            DateTime.UtcNow, "Open", null, shareToken, expiresAt, request.PoliceReportReference, request.Notes, null);
    }

    public async Task<TheftIncidentDto?> OpenIncidentFromAlertAsync(
        long alertId, string actor, string? notes = null, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var alert = await connection.QueryFirstOrDefaultAsync<AlertRow>(new CommandDefinition("""
            SELECT sa.Id, sa.TenantId, sa.VehicleId, sa.RiskScore, sa.RiskLevel, sa.Title,
                   v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber
            FROM dbo.SecurityAlerts sa
            LEFT JOIN dbo.Vehicles v ON v.Id = sa.VehicleId AND v.TenantId = sa.TenantId
            WHERE sa.Id = @AlertId AND sa.IsDeleted = 0
            """, new { AlertId = alertId }, cancellationToken: ct));

        if (alert is null)
            return null;

        // Idempotent: if an active theft incident already exists for this vehicle, return it instead of duplicating.
        var existing = await connection.QueryFirstOrDefaultAsync<TheftIncidentDto>(new CommandDefinition("""
            SELECT TOP 1
                ti.Id, ti.TenantId, ti.IncidentNumber, ti.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(ti.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ti.ReportedByName, ti.DeviceImei, ti.LastKnownLatitude, ti.LastKnownLongitude,
                ti.LastKnownAddress, ti.ReportedAt, ti.Status, ti.AssignedOperatorName,
                ti.LiveShareToken, ti.LiveShareExpiresAt, ti.PoliceReportReference,
                ti.RecoveryNotes, ti.ClosedAt
            FROM dbo.TheftIncidents ti
            LEFT JOIN dbo.Vehicles v ON v.Id = ti.VehicleId
            WHERE ti.TenantId = @TenantId AND ti.VehicleId = @VehicleId AND ti.IsDeleted = 0
              AND ti.Status IN (N'Open', N'Investigating', N'RecoveryInProgress')
            ORDER BY ti.ReportedAt DESC
            """, new { alert.TenantId, alert.VehicleId }, cancellationToken: ct));

        if (existing is not null)
            return existing;

        var incidentNotes = string.IsNullOrWhiteSpace(notes)
            ? $"Confirmed emergency from Alert #{alertId}: {alert.Title}"
            : notes.Trim();

        return await ReportVehicleStolenAsync(
            alert.TenantId,
            userId: null,
            actorName: actor,
            new ReportVehicleStolenRequest(alert.VehicleId, incidentNotes),
            ct);
    }

    public async Task<bool> HandleVoiceCallStatusAsync(
        long alertId, string? callSid, string? callStatus, CancellationToken ct = default)
    {
        if (alertId <= 0 || string.IsNullOrWhiteSpace(callStatus))
            return false;

        var normalized = callStatus.Trim().ToLowerInvariant();
        var mappedDeliveryStatus = normalized switch
        {
            "no-answer" => "NoAnswer",
            "busy" => "NoAnswer",
            "failed" => "Failed",
            "canceled" => "Failed",
            "completed" => "Sent",
            _ => "Sent"
        };

        using var connection = dbFactory.CreateConnection();
        var alert = await connection.QueryFirstOrDefaultAsync<(long Id, int TenantId, int VehicleId, string Status)?>(new CommandDefinition("""
            SELECT Id, TenantId, VehicleId, Status
            FROM dbo.SecurityAlerts
            WHERE Id = @AlertId AND IsDeleted = 0
            """, new { AlertId = alertId }, cancellationToken: ct));

        if (alert is null)
            return false;

        if (!string.IsNullOrWhiteSpace(callSid))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.NotificationDeliveries
                SET Status = @Status,
                    ResponsePayload = CONCAT(COALESCE(ResponsePayload, N''), N' [Twilio status: ', @CallStatus, N']'),
                    LastAttemptAt = SYSUTCDATETIME()
                WHERE TenantId = @TenantId
                  AND SecurityAlertId = @AlertId
                  AND ProviderReference = @CallSid
                  AND IsDeleted = 0
                """,
                new { Status = mappedDeliveryStatus, CallStatus = normalized, alert.Value.TenantId, AlertId = alertId, CallSid = callSid.Trim() },
                cancellationToken: ct));
        }

        // Immediate escalation on no-answer / busy / failed without waiting for the 5-minute timeout.
        if (normalized is "no-answer" or "busy" or "failed"
            && string.Equals(alert.Value.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            var alreadyEscalated = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.NotificationDeliveries
                    WHERE TenantId = @TenantId AND SecurityAlertId = @AlertId
                      AND IsDeleted = 0 AND EscalationLevel >= 4
                ) THEN 1 ELSE 0 END
                """, new { alert.Value.TenantId, AlertId = alertId }, cancellationToken: ct)) == 1;

            if (!alreadyEscalated)
            {
                await EscalateAlertAsync(alert.Value.TenantId, alertId, 5, $"twilio-status:{normalized}", ct);
                await WriteAuditAsync(
                    connection, alert.Value.TenantId, alert.Value.VehicleId, null, alertId,
                    "VoiceCallUnansweredEscalated", $"twilio-status:{normalized}",
                    $"Owner voice call ended with '{normalized}' (CallSid={callSid ?? "unknown"}); escalated immediately to emergency contacts + SOC.",
                    ct);
            }
        }

        return true;
    }

    public async Task<TheftIncidentDto?> UpdateTheftIncidentAsync(
        int? tenantId, long incidentId, UpdateTheftIncidentRequest request, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var isClosed = string.Equals(request.Status, "Recovered", StringComparison.OrdinalIgnoreCase)
            || string.Equals(request.Status, "Closed", StringComparison.OrdinalIgnoreCase);

        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.TheftIncidents
            SET Status = @Status,
                AssignedOperatorName = COALESCE(@AssignedOperatorName, AssignedOperatorName),
                PoliceReportReference = COALESCE(@PoliceReportReference, PoliceReportReference),
                RecoveryNotes = COALESCE(@RecoveryNotes, RecoveryNotes),
                ClosedAt = CASE WHEN @IsClosed = 1 THEN COALESCE(ClosedAt, SYSUTCDATETIME()) ELSE NULL END,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """,
            new
            {
                Id = incidentId,
                TenantId = tenantId,
                request.Status,
                request.AssignedOperatorName,
                request.PoliceReportReference,
                request.RecoveryNotes,
                IsClosed = isClosed
            },
            cancellationToken: ct));

        if (affected == 0)
            return null;

        var updated = (await GetTheftIncidentsAsync(tenantId, null, 200, ct))
            .FirstOrDefault(i => i.Id == incidentId);

        if (updated is not null)
        {
            await WriteAuditAsync(
                connection, updated.TenantId, updated.VehicleId, updated.Id, null,
                "TheftIncidentUpdated", actor, $"Status updated to {request.Status}.", ct);
        }

        return updated;
    }

    public async Task<IReadOnlyList<IncidentLocationDto>> GetIncidentLocationsAsync(
        int? tenantId, long incidentId, int limit = 200, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<IncidentLocationDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                Id, TheftIncidentId, Latitude, Longitude, Speed, Heading, Ignition, RecordedAt
            FROM dbo.IncidentLocations
            WHERE TheftIncidentId = @IncidentId
              AND (@TenantId IS NULL OR TenantId = @TenantId)
            ORDER BY RecordedAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 1000), IncidentId = incidentId, TenantId = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<TheftIncidentReportDto?> GetIncidentReportAsync(
        int? tenantId, long incidentId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var incident = await connection.QueryFirstOrDefaultAsync<TheftIncidentDto>(new CommandDefinition("""
            SELECT TOP 1
                ti.Id, ti.TenantId, ti.IncidentNumber, ti.VehicleId,
                ISNULL(v.Name, N'Vehicle #' + CAST(ti.VehicleId AS NVARCHAR(20))) AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ti.ReportedByName, ti.DeviceImei, ti.LastKnownLatitude, ti.LastKnownLongitude,
                ti.LastKnownAddress, ti.ReportedAt, ti.Status, ti.AssignedOperatorName,
                ti.LiveShareToken, ti.LiveShareExpiresAt, ti.PoliceReportReference,
                ti.RecoveryNotes, ti.ClosedAt, t.Name AS CompanyName
            FROM dbo.TheftIncidents ti
            LEFT JOIN dbo.Vehicles v ON v.Id = ti.VehicleId
            LEFT JOIN dbo.Tenants t ON t.Id = ti.TenantId
            WHERE ti.Id = @Id AND ti.IsDeleted = 0
              AND (@TenantId IS NULL OR ti.TenantId = @TenantId)
            """, new { Id = incidentId, TenantId = tenantId }, cancellationToken: ct));

        if (incident is null)
            return null;

        var timeline = (await connection.QueryAsync<SecurityAuditLogDto>(new CommandDefinition("""
            SELECT TOP 200
                Id, TenantId, VehicleId, TheftIncidentId, SecurityAlertId, Action, Actor, Details, CreatedAt
            FROM dbo.SecurityAuditLogs
            WHERE TenantId = @TenantId
              AND (TheftIncidentId = @IncidentId OR (VehicleId = @VehicleId AND CreatedAt >= DATEADD(HOUR, -2, @ReportedAt)))
            ORDER BY CreatedAt ASC
            """, new { incident.TenantId, IncidentId = incidentId, incident.VehicleId, incident.ReportedAt }, cancellationToken: ct))).ToList();

        var locations = await GetIncidentLocationsAsync(incident.TenantId, incidentId, 500, ct);
        return new TheftIncidentReportDto(incident, timeline, locations, DateTime.UtcNow);
    }

    public async Task<PublicSharedIncidentDto?> GetLiveSharedIncidentAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length < 16 || token.Length > 128)
            return null;

        using var connection = dbFactory.CreateConnection();
        var hasRevokedCol = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.TheftIncidents', 'LiveShareRevokedAt') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        var revokedClause = hasRevokedCol ? "AND ti.LiveShareRevokedAt IS NULL" : "";
        return await connection.QueryFirstOrDefaultAsync<PublicSharedIncidentDto>(new CommandDefinition($"""
            SELECT TOP 1
                ti.IncidentNumber,
                ISNULL(v.Name, N'Vehicle') AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ti.Status,
                ti.ReportedAt,
                COALESCE(vcl.Latitude, ti.LastKnownLatitude) AS LastKnownLatitude,
                COALESCE(vcl.Longitude, ti.LastKnownLongitude) AS LastKnownLongitude,
                COALESCE(vcl.Address, ti.LastKnownAddress) AS LastKnownAddress,
                ti.LiveShareExpiresAt
            FROM dbo.TheftIncidents ti
            LEFT JOIN dbo.Vehicles v ON v.Id = ti.VehicleId
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ti.VehicleId
            WHERE ti.LiveShareToken = @Token
              AND ti.IsDeleted = 0
              {revokedClause}
              AND (ti.LiveShareExpiresAt IS NULL OR ti.LiveShareExpiresAt >= SYSUTCDATETIME())
            """, new { Token = token.Trim() }, cancellationToken: ct));
    }

    public async Task<bool> RevokeLiveShareTokenAsync(
        int? tenantId, long incidentId, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstOrDefaultAsync<(int TenantId, int VehicleId, string IncidentNumber)?>(new CommandDefinition("""
            SELECT TenantId, VehicleId, IncidentNumber
            FROM dbo.TheftIncidents
            WHERE Id = @Id AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { Id = incidentId, TenantId = tenantId }, cancellationToken: ct));

        if (row is null)
            return false;

        var hasRevokedCol = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.TheftIncidents', 'LiveShareRevokedAt') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;

        if (hasRevokedCol)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.TheftIncidents
                SET LiveShareRevokedAt = SYSUTCDATETIME(),
                    LiveShareRevokedBy = @Actor,
                    LiveShareExpiresAt = SYSUTCDATETIME(),
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """, new { Id = incidentId, row.Value.TenantId, Actor = actor }, cancellationToken: ct));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.TheftIncidents
                SET LiveShareExpiresAt = SYSUTCDATETIME(),
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """, new { Id = incidentId, row.Value.TenantId }, cancellationToken: ct));
        }

        await WriteAuditAsync(
            connection, row.Value.TenantId, row.Value.VehicleId, incidentId, null,
            "LiveShareRevoked", actor, $"Revoked live tracking share link for {row.Value.IncidentNumber}.", ct);

        return true;
    }

    public async Task<IReadOnlyList<SecurityAuditLogDto>> GetAuditLogsAsync(
        int? tenantId, int limit = 100, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<SecurityAuditLogDto>(new CommandDefinition("""
            SELECT TOP (@Limit)
                Id, TenantId, VehicleId, TheftIncidentId, SecurityAlertId, Action, Actor, Details, CreatedAt
            FROM dbo.SecurityAuditLogs
            WHERE (@TenantId IS NULL OR TenantId = @TenantId)
            ORDER BY CreatedAt DESC
            """, new { Limit = Math.Clamp(limit, 1, 500), TenantId = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<IReadOnlyList<SecurityOperatorDto>> GetOperatorsAsync(int? tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<SecurityOperatorDto>(new CommandDefinition("""
            SELECT
                o.Id, o.TenantId, o.UserId, o.FullName, o.Email, o.Phone, o.IsOnDuty,
                (SELECT COUNT(1) FROM dbo.TheftIncidents ti
                 WHERE ti.AssignedOperatorId = o.Id AND ti.IsDeleted = 0
                   AND ti.Status IN (N'Open', N'Investigating', N'RecoveryInProgress')) AS ActiveIncidentCount,
                o.CreatedAt
            FROM dbo.SecurityOperators o
            WHERE o.IsDeleted = 0
              AND (@TenantId IS NULL OR o.TenantId = @TenantId)
            ORDER BY o.IsOnDuty DESC, o.FullName ASC
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<SecurityOperatorDto> AddOperatorAsync(
        int tenantId, CreateSecurityOperatorRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new ArgumentException("Operator full name is required.", nameof(request));

        using var connection = dbFactory.CreateConnection();
        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.SecurityOperators (TenantId, UserId, FullName, Email, Phone, IsOnDuty, ActiveIncidentCount)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @UserId, @FullName, @Email, @Phone, @IsOnDuty, 0)
            """,
            new
            {
                TenantId = tenantId,
                request.UserId,
                FullName = request.FullName.Trim(),
                Email = request.Email?.Trim(),
                Phone = request.Phone?.Trim(),
                request.IsOnDuty
            },
            cancellationToken: ct));

        return new SecurityOperatorDto(
            id, tenantId, request.UserId, request.FullName.Trim(), request.Email?.Trim(),
            request.Phone?.Trim(), request.IsOnDuty, 0, DateTime.UtcNow);
    }

    public async Task<bool> SetOperatorDutyAsync(
        int? tenantId, int operatorId, bool isOnDuty, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.SecurityOperators
            SET IsOnDuty = @IsOnDuty
            WHERE Id = @Id AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { Id = operatorId, TenantId = tenantId, IsOnDuty = isOnDuty }, cancellationToken: ct));

        return affected > 0;
    }

    public async Task<TheftIncidentDto?> AssignOperatorToIncidentAsync(
        int? tenantId, long incidentId, int operatorId, string actor, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var op = await connection.QueryFirstOrDefaultAsync<OperatorLookupRow>(new CommandDefinition("""
            SELECT Id, TenantId, FullName
            FROM dbo.SecurityOperators
            WHERE Id = @OperatorId AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { OperatorId = operatorId, TenantId = tenantId }, cancellationToken: ct));

        if (op is null)
            return null;

        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.TheftIncidents
            SET AssignedOperatorId = @OperatorId,
                AssignedOperatorName = @FullName,
                Status = CASE WHEN Status = N'Open' THEN N'Investigating' ELSE Status END,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @IncidentId AND IsDeleted = 0 AND (@TenantId IS NULL OR TenantId = @TenantId)
            """, new { IncidentId = incidentId, OperatorId = op.Id, op.FullName, TenantId = tenantId }, cancellationToken: ct));

        if (affected == 0)
            return null;

        var updated = (await GetTheftIncidentsAsync(tenantId, null, 200, ct))
            .FirstOrDefault(i => i.Id == incidentId);

        if (updated is not null)
        {
            await WriteAuditAsync(
                connection, updated.TenantId, updated.VehicleId, updated.Id, null,
                "OperatorAssigned", actor, $"Assigned SOC operator '{op.FullName}' to {updated.IncidentNumber}.", ct);
        }

        return updated;
    }

    private static Task WriteAuditAsync(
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

    private sealed record AlertRow(
        long Id, int TenantId, int VehicleId, int RiskScore, string RiskLevel, string Title,
        string? VehicleName, string? PlateNumber);

    private sealed record OperatorLookupRow(int Id, int TenantId, string FullName);

    private sealed record VehicleSnapshotRow(
        int VehicleId, string VehicleName, string PlateNumber, string? DeviceImei,
        double? Latitude, double? Longitude, string? Address,
        decimal? Speed, decimal? Heading, bool? Ignition);
}
