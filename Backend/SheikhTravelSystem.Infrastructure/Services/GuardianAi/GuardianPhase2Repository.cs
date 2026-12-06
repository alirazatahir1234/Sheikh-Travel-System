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
        int tenantId, int vehicleId, UpsertEmergencyContactDto dto, CancellationToken ct = default)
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

        return new EmergencyContactDto(
            id, tenantId, vehicleId, dto.Name.Trim(), dto.Relationship, dto.PhoneNumber.Trim(),
            dto.WhatsAppNumber, dto.Email, dto.PriorityOrder, dto.ReceiveSms, dto.ReceiveWhatsApp,
            dto.ReceiveVoiceCall, true);
    }

    public async Task<bool> DeleteEmergencyContactAsync(int tenantId, int contactId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.EmergencyContacts
            SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = contactId, TenantId = tenantId }, cancellationToken: ct));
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
        // Owner = the vehicle's owner (security profile) or the tenant's owners — not the first emergency contact.
        var owners = await GuardianAlertNotifier.ResolveOwnersAsync(connection, alert.TenantId, alert.VehicleId, ct);
        var primaryOwner = owners.FirstOrDefault();
        var ownerPhone = primaryOwner?.Phone;
        var ownerEmail = primaryOwner?.Email;
        var message = GuardianAlertingPolicy.BuildAlertMessage(
            alert.RiskLevel, alert.PlateNumber, alert.VehicleName, alert.Title);

        var effectiveScore = targetLevel switch
        {
            <= 1 => Math.Max(alert.RiskScore, 45),
            2 => Math.Max(alert.RiskScore, 70),
            _ => Math.Max(alert.RiskScore, 90)
        };

        // Skip channels already queued for this alert (e.g. the automatic levels 1–3, or a
        // keypad "2" on the owner's call) so escalating never re-calls or re-texts the owner.
        var alreadyQueued = (await connection.QueryAsync<(string Channel, string Recipient)>(new CommandDefinition("""
            SELECT Channel, Recipient
            FROM dbo.NotificationDeliveries
            WHERE SecurityAlertId = @AlertId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { AlertId = alert.Id, alert.TenantId }, cancellationToken: ct)))
            .Select(r => $"{r.Channel}|{r.Recipient}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var plan = escalationPlanner.BuildEscalationPlan(effectiveScore, ownerPhone, ownerEmail, contacts)
            .Where(s => s.EscalationLevel <= Math.Clamp(targetLevel, 1, 5))
            .Where(s => !alreadyQueued.Contains($"{s.Channel}|{s.Recipient}"))
            .ToList();

        var created = new List<NotificationDeliveryDto>();
        foreach (var step in plan)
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
            "AlertEscalated", actor, $"Escalated alert #{alert.Id} to Level {targetLevel} ({created.Count} delivery steps queued).", ct);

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
                ti.RecoveryNotes, ti.ClosedAt
            FROM dbo.TheftIncidents ti
            LEFT JOIN dbo.Vehicles v ON v.Id = ti.VehicleId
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

        var incidentNumber = $"SG-INC-{DateTime.UtcNow:yyyyMMdd}-{RandomNumberGenerator.GetInt32(1000, 9999)}";
        var shareToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)).ToLowerInvariant();
        var expiresAt = DateTime.UtcNow.AddDays(7);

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

        // Queue Level 4 Emergency Contacts + Level 5 SOC deliveries
        var contacts = await GetEmergencyContactsAsync(tenantId, request.VehicleId, ct);
        foreach (var contact in contacts.Where(c => c.IsActive))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.NotificationDeliveries
                    (TenantId, TheftIncidentId, Channel, EscalationLevel, Recipient, Message, Status, AttemptCount)
                VALUES
                    (@TenantId, @IncidentId, N'EmergencyContact', 4, @Recipient, @Msg, N'Queued', 0)
                """,
                new
                {
                    TenantId = tenantId,
                    IncidentId = incidentId,
                    Recipient = contact.PhoneNumber,
                    Msg = $"Theft Incident {incidentNumber} reported for {snapshot.PlateNumber}."
                },
                cancellationToken: ct));
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.NotificationDeliveries
                (TenantId, TheftIncidentId, Channel, EscalationLevel, Recipient, Message, Status, AttemptCount)
            VALUES
                (@TenantId, @IncidentId, N'Soc', 5, N'sheikhgo-soc', @Msg, N'Queued', 0)
            """,
            new
            {
                TenantId = tenantId,
                IncidentId = incidentId,
                Msg = $"Emergency theft incident {incidentNumber} opened for {snapshot.VehicleName} ({snapshot.PlateNumber})."
            },
            cancellationToken: ct));

        await WriteAuditAsync(
            connection, tenantId, request.VehicleId, incidentId, null,
            "VehicleReportedStolen", actorName, $"Incident {incidentNumber} created. Live share token generated.", ct);

        return new TheftIncidentDto(
            incidentId, tenantId, incidentNumber, request.VehicleId, snapshot.VehicleName, snapshot.PlateNumber,
            actorName, snapshot.DeviceImei, snapshot.Latitude, snapshot.Longitude, snapshot.Address,
            DateTime.UtcNow, "Open", null, shareToken, expiresAt, request.PoliceReportReference, request.Notes, null);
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

    public async Task<TheftIncidentDto?> GetLiveSharedIncidentAsync(string token, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QueryFirstOrDefaultAsync<TheftIncidentDto>(new CommandDefinition("""
            SELECT TOP 1
                ti.Id, ti.TenantId, ti.IncidentNumber, ti.VehicleId,
                ISNULL(v.Name, N'Vehicle') AS VehicleName,
                ISNULL(v.RegistrationNumber, N'') AS PlateNumber,
                ti.ReportedByName, ti.DeviceImei,
                COALESCE(vcl.Latitude, ti.LastKnownLatitude) AS LastKnownLatitude,
                COALESCE(vcl.Longitude, ti.LastKnownLongitude) AS LastKnownLongitude,
                COALESCE(vcl.Address, ti.LastKnownAddress) AS LastKnownAddress,
                ti.ReportedAt, ti.Status, ti.AssignedOperatorName,
                ti.LiveShareToken, ti.LiveShareExpiresAt, ti.PoliceReportReference,
                ti.RecoveryNotes, ti.ClosedAt
            FROM dbo.TheftIncidents ti
            LEFT JOIN dbo.Vehicles v ON v.Id = ti.VehicleId
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = ti.VehicleId
            WHERE ti.LiveShareToken = @Token
              AND ti.IsDeleted = 0
              AND (ti.LiveShareExpiresAt IS NULL OR ti.LiveShareExpiresAt >= SYSUTCDATETIME())
            """, new { Token = token }, cancellationToken: ct));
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
