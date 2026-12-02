using SheikhTravelSystem.Application.Features.GpsTracking.Trackers.Commands;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers.Commands;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers.Queries;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class GpsDeviceRepository(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IAppCache cache,
    ITraccarClient traccar,
    IOptions<TraccarOptions> traccarOptions,
    IGpsCommandSafetyChecker commandSafetyChecker,
    IGpsCommandTranslator commandTranslator,
    IGpsTransportRouter transportRouter,
    INotificationDecisionEngine decisionEngine,
    IOptions<GpsSettings> gpsSettings,
    ITraccarSyncOrchestrator traccarSync,
    ILogger<GpsDeviceRepository> logger) : IGpsDeviceRepository
{
    public async Task<int> CountTraccarLinkedAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(*)
            FROM GpsDevices d
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE d.IsDeleted = 0
              AND d.TraccarDeviceId IS NOT NULL
              {TrackerTenantSql.DeviceScopeFilter}
            """,
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));
    }

    public async Task<ApiResponse<bool>> CancelDeviceCommandAsync(CancelDeviceCommandCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE c
            SET Status = 'cancelled',
                ApprovalStatus = CASE WHEN c.Status = N'PendingApproval' THEN N'Cancelled' ELSE c.ApprovalStatus END,
                CancelledAt = GETUTCDATE(),
                CancelledBy = @CancelledBy,
                UpdatedAt = GETUTCDATE()
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE c.Id = @Id
              AND c.Status IN (N'pending', N'PendingApproval', N'armed')
              AND c.IsDeleted = 0
              AND (d.TenantId = @TenantId OR (d.TenantId IS NULL AND v.TenantId = @TenantId))
            """,
            new { request.Id, CancelledBy = currentUser.UserId?.ToString(), TenantId = tenantId },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Command cancelled.")
            : ApiResponse<bool>.FailResponse("Only commands that are waiting (approval, armed or queued) can be cancelled.");
        }

    public async Task<ApiResponse<bool>> ApproveDeviceCommandAsync(
        ApproveDeviceCommandCommand request, CancellationToken cancellationToken = default)
    {
        if (!currentUser.HasPermission(GpsPermissions.CommandApprove)
            && !currentUser.HasPermission(PlatformPermissions.GpsApprove))
            return ApiResponse<bool>.FailResponse("Insufficient permission to approve GPS commands.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var row = await connection.QueryFirstOrDefaultAsync<PendingCommandRow>(new CommandDefinition(
            $"""
            SELECT c.Id, c.CommandType, c.CommandKey, c.Transport, c.RenderedPayload, c.Attributes,
                   c.Status, c.Reason, c.TenantId, d.Name AS DeviceName, d.TraccarDeviceId, d.VehicleId,
                   c.RequestedBy, d.RelayPurpose, c.ExpiresAt, d.SimNumber
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE c.Id = @Id AND c.IsDeleted = 0 AND c.Status = N'PendingApproval'
              {TrackerTenantSql.DeviceScopeFilter}
            """,
            new { request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (row is null || row.Id == 0)
            return ApiResponse<bool>.FailResponse("Command not found or not awaiting approval.");

        // Two-person rule: whoever asked for a command cannot approve it. Rejecting your own is allowed.
        var approverId = currentUser.UserId?.ToString();
        if (request.Approve
            && !string.IsNullOrWhiteSpace(row.RequestedBy)
            && string.Equals(row.RequestedBy, approverId, StringComparison.Ordinal))
            return ApiResponse<bool>.FailResponse("You requested this command, so someone else must approve it.");

        return await FinalizeApprovalAndDispatchAsync(
            connection, row, request.Approve, request.Note, approverId, cancellationToken);
    }

    public async Task<ApiResponse<bool>> PlatformApproveDeviceCommandAsync(
        int commandId, bool approve, string? note, string? approvedBy, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstOrDefaultAsync<PendingCommandRow>(new CommandDefinition(
            """
            SELECT c.Id, c.CommandType, c.CommandKey, c.Transport, c.RenderedPayload, c.Attributes,
                   c.Status, c.Reason, c.TenantId, d.Name AS DeviceName, d.TraccarDeviceId, d.VehicleId,
                   c.RequestedBy, d.RelayPurpose, c.ExpiresAt, d.SimNumber
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            WHERE c.Id = @Id AND c.IsDeleted = 0 AND c.Status = N'PendingApproval'
            """,
            new { Id = commandId },
            cancellationToken: cancellationToken));

        if (row is null || row.Id == 0)
            return ApiResponse<bool>.FailResponse("Command not found or not awaiting approval.");

        return await FinalizeApprovalAndDispatchAsync(
            connection, row, approve, note, approvedBy, cancellationToken);
    }

    private async Task<ApiResponse<bool>> FinalizeApprovalAndDispatchAsync(
        System.Data.IDbConnection connection,
        PendingCommandRow row,
        bool approve,
        string? note,
        string? approvedBy,
        CancellationToken cancellationToken)
    {
        if (!approve)
        {
            var rejected = await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE GpsDeviceCommands
                SET Status = N'cancelled',
                    ApprovalStatus = N'Rejected',
                    ApprovedBy = @By,
                    ApprovedAt = SYSUTCDATETIME(),
                    ErrorMessage = COALESCE(@Note, N'Rejected'),
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND Status = N'PendingApproval' AND IsDeleted = 0
                """,
                new { Id = row.Id, By = approvedBy, Note = note },
                cancellationToken: cancellationToken));

            return rejected > 0
                ? ApiResponse<bool>.SuccessResponse(true, "Rejected")
                : ApiResponse<bool>.FailResponse("Command not found or not awaiting approval.");
        }

        if (row.ExpiresAt is { } approvalDeadline && approvalDeadline <= DateTime.UtcNow)
            return ApiResponse<bool>.FailResponse("This request has expired. Send the command again if it is still needed.");

        // Automation queues commands without the engine safety check (a geofence exit happens while the vehicle
        // moves), so it runs here, before anything is sent. A refusal leaves the command waiting for a later approval.
        // Command Center schedules ("schedule:N") and automations ("automation:N") queue the same way.
        if ((row.RequestedBy?.StartsWith("system:", StringComparison.OrdinalIgnoreCase) == true
             || row.RequestedBy?.StartsWith("automation:", StringComparison.OrdinalIgnoreCase) == true
             || row.RequestedBy?.StartsWith("schedule:", StringComparison.OrdinalIgnoreCase) == true)
            && GpsCommandCatalog.Find(row.CommandType)?.RequiresEngineSafetyCheck == true)
        {
            var safetyError = await commandSafetyChecker.CheckEngineCutoffPreconditionAsync(row.VehicleId, cancellationToken);
            if (safetyError is not null)
            {
                logger.LogWarning(
                    "Approval of automated command {CommandId} ({CommandType}) held back: {Reason}",
                    row.Id, row.CommandType, safetyError);
                return ApiResponse<bool>.FailResponse($"Not sent yet: {safetyError} Approve again once it is safe.");
            }
        }

        // The vehicle may have started moving while the request waited, so the speed interlock is
        // checked again now. A vehicle that is not safely slow is armed, not refused.
        var settings = await LoadCommandCenterSettingsAsync(connection, row.TenantId, cancellationToken);
        CutoffDecision? armDecision = null;
        if (GpsCommandPolicy.IsEngineSafetyCommand(row.CommandType, row.RelayPurpose))
        {
            var decision = await EvaluateCutoffForVehicleAsync(connection, row.VehicleId, settings, cancellationToken);
            if (!decision.Allowed) armDecision = decision;
        }

        var nextStatus = armDecision is null ? GpsCommandStatuses.Pending : GpsCommandStatuses.Armed;
        var expiryMinutes = armDecision is null
            ? GpsCommandPolicy.ExpiryMinutes(row.CommandType, settings)
            : settings.ArmedMaxMinutes;

        var marked = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDeviceCommands
            SET ApprovalStatus = N'Approved',
                ApprovedBy = @By,
                ApprovedAt = SYSUTCDATETIME(),
                Status = @NextStatus,
                ArmedAt = CASE WHEN @NextStatus = N'armed' THEN SYSUTCDATETIME() ELSE ArmedAt END,
                ArmedReason = @ArmedReason,
                ExpiresAt = DATEADD(MINUTE, @ExpiryMinutes, SYSUTCDATETIME()),
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND Status = N'PendingApproval' AND IsDeleted = 0
            """,
            new
            {
                Id = row.Id,
                By = approvedBy,
                NextStatus = nextStatus,
                ArmedReason = Trim(armDecision?.Reason, 200),
                ExpiryMinutes = expiryMinutes
            },
            cancellationToken: cancellationToken));

        if (marked == 0)
            return ApiResponse<bool>.FailResponse("Command not found or not awaiting approval.");

        if (armDecision is not null)
        {
            logger.LogInformation(
                "GPS command {CommandId} ({CommandType}) approved and armed: {Reason}",
                row.Id, row.CommandType, armDecision.Reason);
            return ApiResponse<bool>.SuccessResponse(true, $"Approved and armed — {armDecision.Reason}");
        }

        var (dispatched, message) = await DispatchStoredCommandAsync(connection, row, cancellationToken);
        logger.LogInformation(
            "GPS command {CommandId} ({CommandType}) approved; Traccar dispatch {Outcome}: {Message}",
            row.Id, row.CommandType, dispatched ? "succeeded" : "pending/failed", message);

        return ApiResponse<bool>.SuccessResponse(true, message);
    }

    private sealed class PendingCommandRow
    {
        public int Id { get; init; }
        public string CommandType { get; init; } = "";
        public string? CommandKey { get; init; }
        public string? Transport { get; init; }
        public string? RenderedPayload { get; init; }
        public string? Attributes { get; init; }
        public string Status { get; init; } = "";
        public string? Reason { get; init; }
        public int? TenantId { get; init; }
        public string? DeviceName { get; init; }
        public int? TraccarDeviceId { get; init; }
        public int? VehicleId { get; init; }
        public string? RequestedBy { get; init; }
        public string? RelayPurpose { get; init; }
        public DateTime? ExpiresAt { get; init; }
        public string? SimNumber { get; init; }
    }

    private async Task<(bool Dispatched, string Message)> DispatchStoredCommandAsync(
        System.Data.IDbConnection connection,
        PendingCommandRow row,
        CancellationToken cancellationToken)
    {
        var definition = GpsCommandCatalog.Find(row.CommandType);
        var transport = row.Transport;
        var traccarType = definition?.TraccarType ?? row.CommandType;
        Dictionary<string, object>? attrs = null;
        if (!string.IsNullOrWhiteSpace(row.Attributes))
        {
            try
            {
                attrs = JsonSerializer.Deserialize<Dictionary<string, object>>(row.Attributes);
            }
            catch (JsonException)
            {
                attrs = null;
            }
        }

        if (string.Equals(transport, "Sms", StringComparison.OrdinalIgnoreCase)
            || (definition?.TraccarType is null && string.IsNullOrWhiteSpace(transport)))
        {
            var smsResult = await transportRouter.SendAsync(new GpsTransportSendRequest(
                "Sms", null, null, row.RenderedPayload ?? row.CommandType, null, row.SimNumber), cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE GpsDeviceCommands SET Status = @Status, ErrorMessage = @Err, UpdatedAt = GETUTCDATE() WHERE Id = @Id",
                new
                {
                    Id = row.Id,
                    Status = smsResult.Success ? GpsCommandStatuses.Sent : GpsCommandStatuses.NotConfigured,
                    Err = smsResult.Success ? null : smsResult.Error ?? "No SMS gateway configured."
                },
                cancellationToken: cancellationToken));

            return smsResult.Success
                ? (true, "Sent by SMS.")
                : (false, smsResult.Error ?? "Command logged — SMS delivery not configured.");
        }

        if (row.TraccarDeviceId is > 0)
        {
            var payloadAttrs = attrs;
            if (string.Equals(traccarType, "custom", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(row.RenderedPayload))
            {
                payloadAttrs ??= new Dictionary<string, object>();
                if (!payloadAttrs.ContainsKey("data"))
                    payloadAttrs["data"] = row.RenderedPayload;
            }

            var useRouter = !string.IsNullOrWhiteSpace(transport)
                && !string.Equals(transport, "Sms", StringComparison.OrdinalIgnoreCase);

            bool sent;
            string? err;
            if (useRouter)
            {
                var result = await transportRouter.SendAsync(new GpsTransportSendRequest(
                    transport!,
                    row.TraccarDeviceId,
                    traccarType,
                    row.RenderedPayload ?? traccarType,
                    payloadAttrs), cancellationToken);
                sent = result.Success;
                err = result.Error;
            }
            else
            {
                sent = await traccar.SendCommandAsync(
                    row.TraccarDeviceId.Value, traccarType!, payloadAttrs, cancellationToken);
                err = sent ? null : "Traccar dispatch failed";
            }

            if (sent)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE GpsDeviceCommands SET Status = N'sent', ErrorMessage = NULL, NextRetryAt = NULL, UpdatedAt = GETUTCDATE() WHERE Id = @Id",
                    new { Id = row.Id },
                    cancellationToken: cancellationToken));

                if (definition?.NotifyAllUsers == true)
                {
                    var verb = row.CommandType == "engineStop" ? "cut off" : "restored";
                    await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
                        "vehicle_offline",
                        $"Engine {verb} — {row.DeviceName}",
                        $"Reason: {row.Reason ?? "Not specified"}",
                        NotificationType.EngineCommandSent,
                        ReferenceId: row.Id,
                        TenantId: row.TenantId ?? tenantContext.TenantId,
                        SuggestedPriority: 3,
                        RequestedChannels: [NotificationChannels.InApp, NotificationChannels.Browser],
                        Broadcast: false), cancellationToken);
                }

                return (true, "Sent to device.");
            }

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE GpsDeviceCommands
                SET ErrorMessage = @Err,
                    NextRetryAt = DATEADD(SECOND, @RetrySeconds, GETUTCDATE()),
                    UpdatedAt = GETUTCDATE()
                WHERE Id = @Id
                """,
                new
                {
                    Id = row.Id,
                    Err = err ?? "Traccar dispatch failed",
                    RetrySeconds = gpsSettings.Value.CommandRetryIntervalSeconds
                },
                cancellationToken: cancellationToken));

            return (false, "Approved — queued for retry (Traccar dispatch failed).");
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDeviceCommands
            SET Status = N'failed', ErrorMessage = N'Device is not linked to Traccar', UpdatedAt = GETUTCDATE()
            WHERE Id = @Id
            """,
            new { Id = row.Id },
            cancellationToken: cancellationToken));

        return (false, "Approved but device is not linked to Traccar.");
    }

    public async Task<ApiResponse<bool>> CompleteDeviceCommandAsync(CompleteDeviceCommandCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE c
            SET c.Status = @Status, c.CompletedAt = GETUTCDATE(), c.ErrorMessage = @ErrorMessage, c.UpdatedAt = GETUTCDATE()
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            WHERE c.Id = @Id AND c.IsDeleted = 0 AND d.UniqueId = @UniqueId
            """,
            new { request.Id, request.UniqueId, request.Status, request.ErrorMessage },
            cancellationToken: cancellationToken));

        if (rows == 0)
            return ApiResponse<bool>.FailResponse("Command not found.");

        if (!string.IsNullOrWhiteSpace(request.ResponseText) || !string.IsNullOrWhiteSpace(request.ErrorMessage))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO GpsCommandResponses (CommandId, Source, ResponseText, ReceivedAt, CreatedAt)
                VALUES (@CommandId, 'device', @ResponseText, GETUTCDATE(), GETUTCDATE())
                """,
                new { CommandId = request.Id, ResponseText = request.ResponseText ?? request.ErrorMessage },
                cancellationToken: cancellationToken));
        }

        return ApiResponse<bool>.SuccessResponse(true, "Command updated.");
        }

    public async Task<ApiResponse<List<GpsDeviceDto>>> GetGpsDevicesAsync(GetGpsDevicesQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.QueryAsync<GpsDeviceDto>(new CommandDefinition(
            $@"SELECT d.Id, d.VehicleId,
                     CASE WHEN v.Status = 5 THEN NULL ELSE v.Name END AS VehicleName,
                     CASE WHEN v.Status = 5 OR v.RegistrationNumber LIKE 'DRAFT-%' THEN NULL
                          ELSE v.RegistrationNumber END AS PlateNumber,
                     COALESCE(assignDrv.DriverName, drVcl.FullName) AS DriverName,
                     d.UniqueId, d.Name, d.Protocol,
                     d.SupportsEngineCutoff, d.SupportsRelay, d.LastIgnition, d.LastSeenAt, d.IsActive,
                     CASE WHEN d.LastSeenAt IS NOT NULL AND d.LastSeenAt > DATEADD(minute, -30, GETUTCDATE())
                          THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsOnline,
                     COALESCE(d.LastSpeed, vcl.Speed) AS LastSpeed,
                     d.LastBatteryLevel, d.LastRssi,
                     d.TraccarDeviceId,
                     CASE WHEN d.TraccarDeviceId IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsTraccarLinked,
                     CASE WHEN d.UniqueId NOT LIKE '%[^0-9]%' AND LEN(d.UniqueId) BETWEEN 14 AND 20
                          THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsValidImei,
                     d.Model, d.SimNumber, d.Phone, d.Vendor,
                     d.SerialNumber, d.InstallationDate, d.InstalledBy, d.InstallationNotes, d.RelayOutput,
                     d.TrackerAnnualPlanCode,
                     tp.DisplayName AS TrackerAnnualPlanDisplayName,
                     COALESCE(d.TrackerAnnualAmountPkr, tp.AnnualAmountPkr) AS TrackerAnnualAmountPkr,
                     d.TrackerSubscriptionEndUtc
              FROM GpsDevices d
              LEFT JOIN SubscriptionPlans tp ON tp.SubscriptionCode = d.TrackerAnnualPlanCode
                  AND tp.PlanType = N'TrackerAnnual'
              LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
              LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = d.VehicleId
              LEFT JOIN Drivers drVcl ON drVcl.Id = vcl.DriverId AND drVcl.IsDeleted = 0
              OUTER APPLY (
                  SELECT TOP 1 dr.FullName AS DriverName
                  FROM AssignmentHistory a
                  INNER JOIN Drivers dr ON dr.Id = a.DriverId AND dr.IsDeleted = 0
                  WHERE a.VehicleId = d.VehicleId AND a.IsDeleted = 0
                    AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
                  ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC
              ) assignDrv
              WHERE d.IsDeleted = 0
                {TrackerTenantSql.DeviceScopeFilter}
              ORDER BY CASE WHEN v.Name IS NULL THEN 1 ELSE 0 END, v.Name, d.Name",
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));

        var items = rows
            .Select(r => r with
            {
                LastSeenAt = GpsUtcDateTime.AsUtc(r.LastSeenAt),
                InstallationDate = GpsUtcDateTime.AsUtc(r.InstallationDate)
            })
            .ToList();

        return ApiResponse<List<GpsDeviceDto>>.SuccessResponse(items);
        }

    public async Task<ApiResponse<List<GpsDeviceCommandDto>>> GetDeviceCommandsAsync(GetDeviceCommandsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var sql = $"""
            SELECT c.Id, c.GpsDeviceId, d.Name AS DeviceName, c.CommandType, c.Status,
                   c.RequestedBy, c.RequestedAt, c.CompletedAt,
                   c.RetryCount, c.MaxRetries, c.ErrorMessage, c.NextRetryAt, c.Reason
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE c.GpsDeviceId = @GpsDeviceId AND c.IsDeleted = 0
              {TrackerTenantSql.DeviceScopeFilter}
            """;

        if (!string.IsNullOrWhiteSpace(request.Status)) sql += " AND c.Status = @Status";
        if (!string.IsNullOrWhiteSpace(request.CommandType)) sql += " AND c.CommandType = @CommandType";
        if (request.From.HasValue) sql += " AND c.RequestedAt >= @From";
        if (request.To.HasValue) sql += " AND c.RequestedAt <= @To";

        sql += " ORDER BY c.RequestedAt DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";

        var rows = await connection.QueryAsync<GpsDeviceCommandDto>(new CommandDefinition(
            sql,
            new
            {
                request.GpsDeviceId,
                request.Status,
                request.CommandType,
                request.From,
                request.To,
                Offset = (Math.Max(request.Page, 1) - 1) * request.PageSize,
                request.PageSize,
                TenantId = tenantId
            },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsDeviceCommandDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<GpsDeviceCommandDetailDto>> GetDeviceCommandByIdAsync(GetDeviceCommandByIdQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var raw = await connection.QueryFirstOrDefaultAsync<(
            int Id, int GpsDeviceId, string? DeviceName, string CommandType, string Status,
            string? RequestedBy, DateTime RequestedAt, DateTime? CompletedAt,
            int RetryCount, int MaxRetries, string? ErrorMessage, DateTime? NextRetryAt, string? Reason,
            string? Attributes)>(
            new CommandDefinition(
                $"""
                SELECT c.Id, c.GpsDeviceId, d.Name AS DeviceName, c.CommandType, c.Status,
                       c.RequestedBy, c.RequestedAt, c.CompletedAt,
                       c.RetryCount, c.MaxRetries, c.ErrorMessage, c.NextRetryAt, c.Reason,
                       c.Attributes
                FROM GpsDeviceCommands c
                INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
                LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                WHERE c.Id = @Id AND c.IsDeleted = 0
                  {TrackerTenantSql.DeviceScopeFilter}
                """,
                new { request.Id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (raw.Id == 0)
            return ApiResponse<GpsDeviceCommandDetailDto>.FailResponse("Command not found.");

        var dto = new GpsDeviceCommandDto(raw.Id, raw.GpsDeviceId, raw.DeviceName, raw.CommandType, raw.Status,
            raw.RequestedBy, raw.RequestedAt, raw.CompletedAt, raw.RetryCount, raw.MaxRetries,
            raw.ErrorMessage, raw.NextRetryAt, raw.Reason);

        var responses = (await connection.QueryAsync<GpsCommandResponseDto>(new CommandDefinition(
            """
            SELECT Id, Source, ResponseCode, ResponseText, ReceivedAt
            FROM GpsCommandResponses
            WHERE CommandId = @Id
            ORDER BY ReceivedAt
            """,
            new { request.Id },
            cancellationToken: cancellationToken))).ToList();

        return ApiResponse<GpsDeviceCommandDetailDto>.SuccessResponse(
            new GpsDeviceCommandDetailDto(dto, raw.Attributes, responses));
        }

    public async Task<ApiResponse<List<GpsDeviceCommandDto>>> GetVehicleCommandsAsync(GetVehicleCommandsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.QueryAsync<GpsDeviceCommandDto>(new CommandDefinition(
            $"""
            SELECT c.Id, c.GpsDeviceId, d.Name AS DeviceName, c.CommandType, c.Status,
                   c.RequestedBy, c.RequestedAt, c.CompletedAt,
                   c.RetryCount, c.MaxRetries, c.ErrorMessage, c.NextRetryAt, c.Reason
            FROM GpsDeviceCommands c
            INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
            INNER JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0 AND v.TenantId = @TenantId
            WHERE d.VehicleId = @VehicleId AND c.IsDeleted = 0
            ORDER BY c.RequestedAt DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            new { request.VehicleId, Offset = (Math.Max(request.Page, 1) - 1) * request.PageSize, request.PageSize, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsDeviceCommandDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<List<GpsDeviceCommandDto>>> GetPendingDeviceCommandsAsync(GetPendingDeviceCommandsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<GpsDeviceCommandDto>(new CommandDefinition(
            @"SELECT c.Id, c.GpsDeviceId, d.Name AS DeviceName, c.CommandType, c.Status,
                     c.RequestedBy, c.RequestedAt, c.CompletedAt
              FROM GpsDeviceCommands c
              INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
              WHERE d.UniqueId = @UniqueId AND c.Status = 'pending' AND c.IsDeleted = 0
                AND (c.ExpiresAt IS NULL OR c.ExpiresAt > GETUTCDATE())
              ORDER BY c.RequestedAt ASC",
            new { request.UniqueId },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsDeviceCommandDto>>.SuccessResponse(rows.ToList());
        }

    public Task<ApiResponse<List<TrackerBrandDto>>> GetTrackerBrandsAsync(GetTrackerBrandsQuery request, CancellationToken cancellationToken = default)
        => cache.GetOrCreateAsync(
            "trackers:brands",
            AppCacheTtl.TrackerCatalog,
            async ct =>
            {
                using var connection = dbFactory.CreateConnection();
                var rows = await connection.QueryAsync<TrackerBrandDto>(new CommandDefinition(
                    """
                    SELECT Id, Name, LogoUrl, IsActive
                    FROM TrackerBrands
                    WHERE IsActive = 1
                    ORDER BY Name
                    """,
                    cancellationToken: ct));
                return ApiResponse<List<TrackerBrandDto>>.SuccessResponse(rows.ToList());
            },
            cancellationToken);

    public Task<ApiResponse<List<TrackerModelDto>>> GetTrackerModelsAsync(GetTrackerModelsQuery request, CancellationToken cancellationToken = default)
    {
        var key = request.BrandId.HasValue
            ? $"trackers:models:brand:{request.BrandId.Value}"
            : "trackers:models:all";

        return cache.GetOrCreateAsync(
            key,
            AppCacheTtl.TrackerCatalog,
            async ct =>
            {
                using var connection = dbFactory.CreateConnection();
                var sql = """
                    SELECT m.Id, m.TrackerBrandId, b.Name AS BrandName, m.Name, m.Protocol, m.ProtocolLabel,
                           m.DefaultPort, m.SupportsEngineCutOff, m.SupportsFuelSensor, m.SupportsTemperatureSensor,
                           m.SupportsDriverIdentification, m.SupportsCanBus, m.SupportsObd, m.SupportsBle,
                           m.SupportsCamera, m.SupportsRelay, m.SupportsDoorSensor, m.SupportsIgnition,
                           m.SupportsOdometer, m.SupportsBatteryMonitoring, m.DefaultRelayOutput,
                           m.CatalogKey, m.Description, m.IsActive
                    FROM TrackerModels m
                    INNER JOIN TrackerBrands b ON b.Id = m.TrackerBrandId AND b.IsActive = 1
                    WHERE m.IsActive = 1
                    """;

                if (request.BrandId.HasValue)
                    sql += " AND m.TrackerBrandId = @BrandId";

                sql += " ORDER BY b.Name, m.Name";

                var rows = await connection.QueryAsync<TrackerModelDto>(new CommandDefinition(
                    sql,
                    new { request.BrandId },
                    cancellationToken: ct));

                return ApiResponse<List<TrackerModelDto>>.SuccessResponse(rows.ToList());
            },
            cancellationToken);
    }

    public async Task<ApiResponse<bool>> RetryDeviceCommandAsync(RetryDeviceCommandCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var row = await connection.QueryFirstOrDefaultAsync<(int Id, string CommandType, string Status, int GpsDeviceId, string? Attributes, int? TraccarDeviceId, int? VehicleId, string? RelayPurpose)>(
            new CommandDefinition(
                $"""
                SELECT c.Id, c.CommandType, c.Status, c.GpsDeviceId, c.Attributes, d.TraccarDeviceId, d.VehicleId, d.RelayPurpose
                FROM GpsDeviceCommands c
                INNER JOIN GpsDevices d ON d.Id = c.GpsDeviceId
                LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                WHERE c.Id = @Id AND c.IsDeleted = 0
                  {TrackerTenantSql.DeviceScopeFilter}
                """,
                new { request.Id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (row.Id == 0)
            return ApiResponse<bool>.FailResponse("Command not found.");

        if (row.Status is not ("failed" or "timeout"))
            return ApiResponse<bool>.FailResponse("Only failed or timed-out commands can be retried.");

        var definition = GpsCommandCatalog.Find(row.CommandType);
        if (definition is null || definition.TraccarType is null)
            return ApiResponse<bool>.FailResponse("Command type cannot be retried.");

        if (!currentUser.HasPermission(GpsPermissions.CommandRetry))
            return ApiResponse<bool>.FailResponse("Insufficient permission to retry commands.");

        if (!row.TraccarDeviceId.HasValue)
            return ApiResponse<bool>.FailResponse("Device is not linked to Traccar.");

        if (definition.RequiresEngineSafetyCheck)
        {
            var isRelayCommand = row.CommandType is "relayOn" or "relayOff";
            var needsSafetyCheck = !isRelayCommand
                || GpsCommandSafetyRules.RelayNeedsEngineSafetyCheck(row.CommandType, row.RelayPurpose);

            if (needsSafetyCheck)
            {
                // Vehicle state may have changed since the original (failed/timed-out) attempt.
                // A manual retry is refused (not armed) when unsafe — the operator can send it again.
                var retrySettings = await LoadCommandCenterSettingsAsync(connection, tenantId, cancellationToken);
                var retryDecision = await EvaluateCutoffForVehicleAsync(connection, row.VehicleId, retrySettings, cancellationToken);
                var safetyError = retryDecision.Allowed ? null : $"Not safe to retry now. {retryDecision.Reason}";
                if (safetyError is not null)
                {
                    logger.LogWarning(
                        "Engine cut-off retry refused for command {CommandId} vehicle {VehicleId}: {Reason}",
                        row.Id, row.VehicleId, safetyError);
                    return ApiResponse<bool>.FailResponse(safetyError);
                }
            }
        }

        var attributes = string.IsNullOrWhiteSpace(row.Attributes)
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, object>>(row.Attributes);

        var sent = await traccar.SendCommandAsync(row.TraccarDeviceId.Value, definition.TraccarType, attributes, cancellationToken);

        if (sent)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE GpsDeviceCommands
                SET Status = 'sent', RetryCount = RetryCount + 1, ErrorMessage = NULL, UpdatedAt = GETUTCDATE()
                WHERE Id = @Id
                """,
                new { request.Id },
                cancellationToken: cancellationToken));

            return ApiResponse<bool>.SuccessResponse(true, "Command retried.");
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDeviceCommands
            SET Status = 'failed', RetryCount = RetryCount + 1, ErrorMessage = 'Retry dispatch failed', UpdatedAt = GETUTCDATE()
            WHERE Id = @Id
            """,
            new { request.Id },
            cancellationToken: cancellationToken));

        return ApiResponse<bool>.FailResponse("Retry dispatch failed.");
        }

    public async Task<ApiResponse<List<SupportedCommandDto>>> GetDeviceSupportedCommandsAsync(GetDeviceSupportedCommandsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var device = await connection.QueryFirstOrDefaultAsync<(
            int Id, bool SupportsEngineCutoff, bool SupportsRelay, int? TraccarDeviceId,
            int? TrackerModelId, string? TrackerModelKey, string? Protocol, string? Model, string? Vendor, string? Name)>(
            new CommandDefinition(
                $"""
                SELECT d.Id, d.SupportsEngineCutoff, d.SupportsRelay, d.TraccarDeviceId,
                       d.TrackerModelId, d.TrackerModelKey, d.Protocol, d.Model, d.Vendor, d.Name
                FROM GpsDevices d
                LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                WHERE d.Id = @Id AND d.IsDeleted = 0
                  {TrackerTenantSql.DeviceScopeFilter}
                """,
                new { Id = request.GpsDeviceId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (device.Id == 0)
            return ApiResponse<List<SupportedCommandDto>>.FailResponse("Device not found.");

        var isGt06 = GpsGt06CommandMap.LooksLikeGt06Family(
            device.Protocol, device.Model, device.Vendor, device.TrackerModelKey, device.Name);

        Dictionary<string, (string? TraccarType, string Transport)> templatesByKey = new(StringComparer.OrdinalIgnoreCase);
        if (device.TrackerModelId is > 0)
        {
            var rows = await connection.QueryAsync<(string CommandKey, string? TraccarType, string Transport)>(
                new CommandDefinition(
                    """
                    SELECT CommandKey, TraccarType, Transport
                    FROM GpsCommandTemplates
                    WHERE TrackerModelId = @ModelId AND IsActive = 1
                    """,
                    new { ModelId = device.TrackerModelId.Value },
                    cancellationToken: cancellationToken));
            foreach (var row in rows)
                templatesByKey[row.CommandKey] = (row.TraccarType, row.Transport);
        }

        IReadOnlyList<string> traccarTypes = [];
        var traccarChecked = false;
        if (device.TraccarDeviceId.HasValue)
        {
            traccarTypes = await traccar.GetSupportedCommandTypesAsync(device.TraccarDeviceId.Value, cancellationToken);
            traccarChecked = traccarTypes.Count > 0;
        }

        var result = GpsCommandCatalog.All.Select(def =>
        {
            var hasCapability = def.CapabilityColumn switch
            {
                "SupportsEngineCutoff" => device.SupportsEngineCutoff,
                "SupportsRelay" => device.SupportsRelay,
                _ => true
            };

            if (!hasCapability)
                return new SupportedCommandDto(def.Type, def.Label, false, "Not supported by this device model.");

            // Model templates are authoritative when present — hide commands without a template.
            if (device.TrackerModelId is > 0)
            {
                if (!templatesByKey.TryGetValue(def.Type, out var tmpl))
                    return new SupportedCommandDto(def.Type, def.Label, false, "No command template for this tracker model.");

                var neededType = tmpl.TraccarType ?? def.TraccarType;
                if (neededType is null
                    || string.Equals(tmpl.Transport, "Sms", StringComparison.OrdinalIgnoreCase))
                    return new SupportedCommandDto(def.Type, def.Label, true, null);

                if (!traccarChecked)
                    return new SupportedCommandDto(def.Type, def.Label, true, "Traccar unreachable — showing model templates.");

                var ok = traccarTypes.Contains(neededType, StringComparer.OrdinalIgnoreCase)
                    || (string.Equals(neededType, "custom", StringComparison.OrdinalIgnoreCase)
                        && traccarTypes.Contains("custom", StringComparer.OrdinalIgnoreCase));
                return ok
                    ? new SupportedCommandDto(def.Type, def.Label, true, null)
                    : new SupportedCommandDto(def.Type, def.Label, false, "Not supported by this device's Traccar profile.");
            }

            // No model linked: GT06 heuristics so restart/position are not advertised as rebootDevice/positionSingle.
            if (isGt06)
            {
                var catalogKey = device.TrackerModelKey
                    ?? (GpsGt06CommandMap.LooksLikeVg03(null, device.Model, device.Name)
                        ? GpsGt06CommandMap.CatalogKeyVg03
                        : null);
                var panelKeys = GpsGt06CommandMap.PanelKeysForCatalog(catalogKey);
                var mapped = GpsGt06CommandMap.TryMap(def.Type, catalogKey);
                if (mapped is null
                    && !panelKeys.Contains(def.Type, StringComparer.OrdinalIgnoreCase))
                    return new SupportedCommandDto(def.Type, def.Label, false, "Not in this model's command panel.");

                if (!panelKeys.Contains(def.Type, StringComparer.OrdinalIgnoreCase))
                    return new SupportedCommandDto(def.Type, def.Label, false, "Not supported on this tracker model.");

                var needed = mapped?.TraccarType ?? def.TraccarType;
                if (needed is null)
                    return new SupportedCommandDto(def.Type, def.Label, true, null);

                if (!traccarChecked)
                    return new SupportedCommandDto(def.Type, def.Label, true, "Traccar unreachable — showing model defaults.");

                var ok = traccarTypes.Contains(needed, StringComparer.OrdinalIgnoreCase);
                return ok
                    ? new SupportedCommandDto(def.Type, def.Label, true, null)
                    : new SupportedCommandDto(def.Type, def.Label, false, "Not supported by this device's Traccar profile.");
            }

            if (def.TraccarType is null)
                return new SupportedCommandDto(def.Type, def.Label, true, "Delivery channel not yet configured for this tenant.");

            if (!traccarChecked)
                return new SupportedCommandDto(def.Type, def.Label, true, "Traccar unreachable — showing catalog defaults.");

            var supportedByTraccar = traccarTypes.Contains(def.TraccarType, StringComparer.OrdinalIgnoreCase);
            return supportedByTraccar
                ? new SupportedCommandDto(def.Type, def.Label, true, null)
                : new SupportedCommandDto(def.Type, def.Label, false, "Not supported by this device's Traccar profile.");
        }).ToList();

        return ApiResponse<List<SupportedCommandDto>>.SuccessResponse(result);
        }

    public async Task<ApiResponse<TraccarSyncRunResult>> SyncTrackerAsync(SyncTrackerCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var allowed = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            TrackerTenantSql.DeviceExistsForTenant,
            new { Id = request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (!allowed)
            return ApiResponse<TraccarSyncRunResult>.FailResponse("Tracker not found.");

        var result = await traccarSync.SyncTrackerAsync(request.Id, cancellationToken);
        return ApiResponse<TraccarSyncRunResult>.SuccessResponse(result);
        }


    public async Task<ApiResponse<int>> CreateGpsDeviceAsync(CreateGpsDeviceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var dto = request.Device;
        var tenantId = tenantContext.GetRequiredTenantId();

        var duplicate = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM GpsDevices WHERE UniqueId = @UniqueId AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
            new { dto.UniqueId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (duplicate)
            return ApiResponse<int>.FailResponse("IMEI already registered.");

        var licenseError = await GpsDeviceLicenseGuard.CheckCapacityAsync(connection, tenantId, cancellationToken);
        if (licenseError is not null)
            return ApiResponse<int>.FailResponse(licenseError);

        if (dto.VehicleId.HasValue)
        {
            var vehicleError = await ValidateVehicleForDeviceAsync(connection, dto.VehicleId.Value, tenantId, cancellationToken);
            if (vehicleError is not null)
                return ApiResponse<int>.FailResponse(vehicleError);
        }

        int? traccarDeviceId = null;
        if (traccarOptions.Value.IsConfigured && traccarOptions.Value.Enabled)
        {
            var created = await traccar.CreateDeviceAsync(dto.Name, dto.UniqueId, ct: cancellationToken);
            if (created is null)
                return ApiResponse<int>.FailResponse(
                    "Failed to create device in Traccar. Check server connectivity and credentials.");

            traccarDeviceId = created.Id;
        }

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"INSERT INTO GpsDevices (TenantId, VehicleId, UniqueId, Name, Protocol, Model, SimNumber, Vendor,
              SupportsEngineCutoff, SupportsRelay, RelayOutput, SerialNumber, InstallationDate, InstalledBy, InstallationNotes,
              TraccarDeviceId, IsActive, CreatedAt, CreatedBy, IsDeleted)
              OUTPUT INSERTED.Id
              VALUES (@TenantId, @VehicleId, @UniqueId, @Name, @Protocol, @Model, @SimNumber, @Vendor,
              @SupportsEngineCutoff, @SupportsRelay, @RelayOutput, @SerialNumber, @InstallationDate, @InstalledBy, @InstallationNotes,
              @TraccarDeviceId, 1, GETUTCDATE(), @CreatedBy, 0)",
            new
            {
                TenantId = tenantId,
                dto.VehicleId,
                dto.UniqueId,
                dto.Name,
                dto.Protocol,
                dto.Model,
                dto.SimNumber,
                dto.Vendor,
                dto.SupportsEngineCutoff,
                SupportsRelay = dto.SupportsEngineCutoff,
                RelayOutput = dto.SupportsEngineCutoff ? dto.RelayOutput : null,
                dto.SerialNumber,
                dto.InstallationDate,
                dto.InstalledBy,
                dto.InstallationNotes,
                TraccarDeviceId = traccarDeviceId,
                CreatedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(id, "GPS device created.");
        }

    public async Task<ApiResponse<bool>> UpdateGpsDeviceAsync(UpdateGpsDeviceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var dto = request.Device;
        var tenantId = tenantContext.GetRequiredTenantId();

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? TraccarDeviceId, string UniqueId)>(
            new CommandDefinition(
                $"""
                SELECT d.Id, d.TraccarDeviceId, d.UniqueId
                FROM GpsDevices d
                LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                WHERE d.Id = @Id AND d.IsDeleted = 0
                  {TrackerTenantSql.DeviceScopeFilter}
                """,
                new { request.Id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Device not found.");

        if (dto.VehicleId.HasValue)
        {
            var vehicleError = await ValidateVehicleForDeviceAsync(connection, dto.VehicleId.Value, tenantId, cancellationToken);
            if (vehicleError is not null)
                return ApiResponse<bool>.FailResponse(vehicleError);
        }

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            $@"UPDATE d SET VehicleId = @VehicleId, Name = @Name, Protocol = @Protocol,
              SupportsEngineCutoff = @SupportsEngineCutoff, SupportsRelay = @SupportsRelay, RelayOutput = @RelayOutput,
              SimNumber = @SimNumber, SerialNumber = @SerialNumber,
              InstallationDate = @InstallationDate, InstalledBy = @InstalledBy,
              InstallationNotes = @InstallationNotes, IsActive = @IsActive,
              UpdatedAt = GETUTCDATE(), UpdatedBy = @UpdatedBy
              FROM GpsDevices d
              LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
              WHERE d.Id = @Id AND d.IsDeleted = 0
                {TrackerTenantSql.DeviceScopeFilter}",
            new
            {
                request.Id,
                dto.VehicleId,
                dto.Name,
                dto.Protocol,
                dto.SupportsEngineCutoff,
                SupportsRelay = dto.SupportsEngineCutoff,
                RelayOutput = dto.SupportsEngineCutoff ? dto.RelayOutput : null,
                dto.SimNumber,
                dto.SerialNumber,
                dto.InstallationDate,
                dto.InstalledBy,
                dto.InstallationNotes,
                dto.IsActive,
                UpdatedBy = currentUser.UserId?.ToString(),
                TenantId = tenantId
            },
            cancellationToken: cancellationToken));

        if (rows == 0)
            return ApiResponse<bool>.FailResponse("Device not found.");

        if (traccarOptions.Value.IsConfigured && traccarOptions.Value.Enabled && existing.TraccarDeviceId.HasValue)
        {
            var synced = await traccar.UpdateDeviceAsync(
                existing.TraccarDeviceId.Value,
                dto.Name,
                existing.UniqueId,
                disabled: !dto.IsActive,
                ct: cancellationToken);

            if (!synced)
                return ApiResponse<bool>.FailResponse("Device updated locally but Traccar sync failed.");
        }

        return ApiResponse<bool>.SuccessResponse(true, "GPS device updated.");
        }

    public async Task<ApiResponse<bool>> DeleteGpsDeviceAsync(DeleteGpsDeviceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? TraccarDeviceId)>(
            new CommandDefinition(
                $"""
                SELECT d.Id, d.TraccarDeviceId
                FROM GpsDevices d
                LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                WHERE d.Id = @Id AND d.IsDeleted = 0
                  {TrackerTenantSql.DeviceScopeFilter}
                """,
                new { request.Id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Device not found.");

        var traccarDeviceId = existing.TraccarDeviceId;

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            $"""
            UPDATE d SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
            FROM GpsDevices d
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE d.Id = @Id AND d.IsDeleted = 0
              {TrackerTenantSql.DeviceScopeFilter}
            """,
            new { request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (rows == 0)
            return ApiResponse<bool>.FailResponse("Device not found.");

        if (traccarOptions.Value.IsConfigured && traccarOptions.Value.Enabled && traccarDeviceId.HasValue)
            await traccar.DeleteDeviceAsync(traccarDeviceId.Value, cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, "GPS device deleted.");
        }

    public async Task<ApiResponse<int>> SendDeviceCommandAsync(SendDeviceCommandCommand request, CancellationToken cancellationToken = default)
    {
        var definition = GpsCommandCatalog.Find(request.Command.CommandType);
        if (definition is null)
            return ApiResponse<int>.FailResponse("Unknown command type.");

        if (!currentUser.HasPermission(definition.Permission))
            return ApiResponse<int>.FailResponse("Insufficient permission for this command type.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var device = await connection.QueryFirstOrDefaultAsync<(
            int Id, bool SupportsEngineCutoff, bool SupportsRelay, string Name, int? TraccarDeviceId,
            int? VehicleId, string? RelayPurpose, int? TrackerModelId, string? TrackerModelKey,
            string? Protocol, string? Model, string? Vendor, string? SimNumber)>(
            new CommandDefinition(
                $"""
                SELECT d.Id, d.SupportsEngineCutoff, d.SupportsRelay, d.Name, d.TraccarDeviceId,
                       d.VehicleId, d.RelayPurpose, d.TrackerModelId, d.TrackerModelKey,
                       d.Protocol, d.Model, d.Vendor, d.SimNumber
                FROM GpsDevices d
                LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                WHERE d.Id = @Id AND d.IsDeleted = 0
                  {TrackerTenantSql.DeviceScopeFilter}
                """,
                new { Id = request.Command.GpsDeviceId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (device.Id == 0)
            return ApiResponse<int>.FailResponse("Device not found.");

        if (definition.CapabilityColumn is not null)
        {
            var hasCapability = definition.CapabilityColumn switch
            {
                "SupportsEngineCutoff" => device.SupportsEngineCutoff,
                "SupportsRelay" => device.SupportsRelay,
                _ => true
            };
            if (!hasCapability)
                return ApiResponse<int>.FailResponse($"Device does not support {definition.Label}.");
        }

        // Speed interlock (Command Center). Never cut a moving engine and never trust an old fix:
        // instead of refusing, the command is armed and released by the arming worker once the
        // vehicle reports a fresh position below the company's speed limit.
        var commandSettings = await LoadCommandCenterSettingsAsync(connection, tenantId, cancellationToken);
        var isEngineSafety = definition.RequiresEngineSafetyCheck
            && GpsCommandPolicy.IsEngineSafetyCommand(request.Command.CommandType, device.RelayPurpose);
        CutoffDecision? armDecision = null;
        if (isEngineSafety)
        {
            var decision = await EvaluateCutoffForVehicleAsync(connection, device.VehicleId, commandSettings, cancellationToken);
            if (!decision.Allowed)
            {
                armDecision = decision;
                logger.LogInformation(
                    "Engine cut-off for device {DeviceId} vehicle {VehicleId} will be armed: {Reason}",
                    device.Id, device.VehicleId, decision.Reason);
            }
        }

        // Restore wins: asking to restore the engine cancels any cut-off still waiting.
        if (string.Equals(request.Command.CommandType, "engineResume", StringComparison.OrdinalIgnoreCase))
        {
            var superseded = await CancelOpenEngineStopsAsync(connection, device.Id, tenantId, cancellationToken);
            if (superseded > 0)
                logger.LogInformation(
                    "Restore engine on device {DeviceId} cancelled {Count} waiting cut-off command(s).",
                    device.Id, superseded);
        }

        var duplicatePending = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsDeviceCommands
                WHERE GpsDeviceId = @GpsDeviceId AND CommandType = @CommandType
                  AND Status IN ('pending', 'sent', 'PendingApproval', 'armed') AND IsDeleted = 0
                  AND (TenantId = @TenantId OR TenantId IS NULL)
            ) THEN 1 ELSE 0 END
            """,
            new { request.Command.GpsDeviceId, request.Command.CommandType, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (duplicatePending)
            return ApiResponse<int>.FailResponse($"A {definition.Label} command is already in flight for this device.");

        Dictionary<string, string>? stringParams = null;
        if (request.Command.Attributes is { Count: > 0 })
        {
            stringParams = request.Command.Attributes.ToDictionary(
                kv => kv.Key,
                kv => kv.Value?.ToString() ?? string.Empty,
                StringComparer.OrdinalIgnoreCase);
        }

        GpsTranslateResult? translated = null;
        if (device.TrackerModelId is > 0)
        {
            translated = await commandTranslator.TranslateAsync(new GpsTranslateRequest(
                request.Command.GpsDeviceId,
                device.TrackerModelId,
                request.Command.CommandType,
                stringParams), cancellationToken);

            if (!translated.Success && definition.TraccarType is null)
                return ApiResponse<int>.FailResponse(translated.Error ?? "Command translation failed.");
        }

        // GT06/EV26R/VG03: never dispatch rebootDevice or bare positionSingle (Traccar 400).
        // VG03 position → URL#; EV26R → WHERE# (model-aware).
        var isGt06 = GpsGt06CommandMap.LooksLikeGt06Family(
            device.Protocol, device.Model, device.Vendor, device.TrackerModelKey, device.Name);
        if (isGt06)
        {
            var catalogKey = device.TrackerModelKey
                ?? (GpsGt06CommandMap.LooksLikeVg03(null, device.Model, device.Name)
                    ? GpsGt06CommandMap.CatalogKeyVg03
                    : null);
            var mapped = GpsGt06CommandMap.TryMap(request.Command.CommandType, catalogKey);
            if (mapped is not null)
            {
                var unsafeTraccar = translated?.Success == true
                    && (
                        string.Equals(translated.TraccarType, "rebootDevice", StringComparison.OrdinalIgnoreCase)
                        || (string.Equals(request.Command.CommandType, "positionSingle", StringComparison.OrdinalIgnoreCase)
                            && (string.Equals(translated.TraccarType, "positionSingle", StringComparison.OrdinalIgnoreCase)
                                || (!string.Equals(translated.RenderedPayload, mapped.Payload, StringComparison.OrdinalIgnoreCase)
                                    && string.Equals(request.Command.CommandType, "positionSingle", StringComparison.OrdinalIgnoreCase)))));

                if (translated?.Success != true || unsafeTraccar)
                {
                    var gt06Transport = mapped.TraccarType is not null ? "Traccar" : "Sms";
                    translated = new GpsTranslateResult(
                        true, null, mapped.CommandKey, gt06Transport, mapped.Payload,
                        mapped.TraccarType, translated?.TemplateId, null,
                        RequiresApproval: translated?.RequiresApproval == true,
                        DangerLevel: translated?.DangerLevel ?? "Low");
                }
            }
        }

        var definitionRequiresApproval = translated?.RequiresApproval == true;
        if (!definitionRequiresApproval)
        {
            definitionRequiresApproval = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                """
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM GpsCommandDefinitions
                    WHERE CommandKey = @CommandKey AND RequiresApproval = 1 AND IsActive = 1
                ) THEN 1 ELSE 0 END
                """,
                new { CommandKey = request.Command.CommandType },
                cancellationToken: cancellationToken));
        }

        // CommandApprove is for the approve endpoint only — senders with that permission
        // still queue RequiresApproval commands so a deliberate approve-and-dispatch occurs.
        // Platform.Gps.Approve may bypass (control-center operators).
        // Company rule: critical (vehicle-stopping) commands need a second person when enabled.
        if (isEngineSafety && commandSettings.RequireApprovalForCritical)
            definitionRequiresApproval = true;

        var requiresApproval = definitionRequiresApproval
            && !currentUser.HasPermission(PlatformPermissions.GpsApprove);

        if (requiresApproval && string.IsNullOrWhiteSpace(request.Command.Reason))
            return ApiResponse<int>.FailResponse("Reason is required for this command.");

        var attributesJson = request.Command.Attributes is { Count: > 0 }
            ? JsonSerializer.Serialize(request.Command.Attributes)
            : null;

        var initialStatus = requiresApproval
            ? GpsCommandStatuses.PendingApproval
            : armDecision is not null ? GpsCommandStatuses.Armed : GpsCommandStatuses.Pending;
        var expiryMinutes = initialStatus switch
        {
            GpsCommandStatuses.PendingApproval => commandSettings.ApprovalTimeoutMinutes,
            GpsCommandStatuses.Armed => commandSettings.ArmedMaxMinutes,
            _ => GpsCommandPolicy.ExpiryMinutes(request.Command.CommandType, commandSettings)
        };
        var traccarType = translated?.Success == true ? translated.TraccarType : definition.TraccarType;
        var transport = translated?.Success == true ? translated.Transport : (definition.TraccarType is null ? "Sms" : "Traccar");
        var rendered = translated?.Success == true ? translated.RenderedPayload : null;

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            INSERT INTO GpsDeviceCommands
                (GpsDeviceId, CommandType, CommandKey, Transport, RenderedPayload, Status, ApprovalStatus,
                 Reason, Attributes, MaxRetries, TenantId, RequestedBy, RequestedAt, CreatedAt, IsDeleted,
                 ExpiresAt, ArmedAt, ArmedReason, Note, Source, BatchId)
            OUTPUT INSERTED.Id
            VALUES
                (@GpsDeviceId, @CommandType, @CommandKey, @Transport, @RenderedPayload, @Status, @ApprovalStatus,
                 @Reason, @Attributes, @MaxRetries, @TenantId, @RequestedBy, GETUTCDATE(), GETUTCDATE(), 0,
                 DATEADD(MINUTE, @ExpiryMinutes, GETUTCDATE()),
                 CASE WHEN @Status = N'armed' THEN GETUTCDATE() ELSE NULL END,
                 @ArmedReason, @Note, @Source, @BatchId)
            """,
            new
            {
                request.Command.GpsDeviceId,
                request.Command.CommandType,
                CommandKey = request.Command.CommandType,
                Transport = transport,
                RenderedPayload = rendered,
                Status = initialStatus,
                ApprovalStatus = requiresApproval ? "Pending" : null,
                request.Command.Reason,
                Attributes = attributesJson,
                MaxRetries = gpsSettings.Value.CommandMaxRetries,
                TenantId = tenantContext.TenantId,
                RequestedBy = currentUser.UserId?.ToString(),
                ExpiryMinutes = expiryMinutes,
                ArmedReason = initialStatus == GpsCommandStatuses.Armed ? Trim(armDecision?.Reason, 200) : null,
                Note = string.IsNullOrWhiteSpace(request.Command.Note) ? null : request.Command.Note.Trim(),
                Source = string.IsNullOrWhiteSpace(request.Command.Source) ? "console" : request.Command.Source.Trim(),
                request.Command.BatchId
            },
            cancellationToken: cancellationToken));

        if (requiresApproval)
            return ApiResponse<int>.SuccessResponse(id, "Queued for approval.");

        if (initialStatus == GpsCommandStatuses.Armed)
            return ApiResponse<int>.SuccessResponse(id, $"Armed — {armDecision!.Reason}");

        var dispatchSucceeded = false;

        if (string.Equals(transport, "Sms", StringComparison.OrdinalIgnoreCase)
            || (traccarType is null && translated?.Success != true))
        {
            var smsPhone = stringParams?.GetValueOrDefault("phone");
            var smsResult = await transportRouter.SendAsync(new GpsTransportSendRequest(
                "Sms", null, null, rendered ?? request.Command.CommandType, null,
                string.IsNullOrWhiteSpace(smsPhone) ? device.SimNumber : smsPhone), cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE GpsDeviceCommands SET Status = @Status, ErrorMessage = @Err, UpdatedAt = GETUTCDATE() WHERE Id = @Id",
                new
                {
                    Id = id,
                    Status = smsResult.Success ? GpsCommandStatuses.Sent : GpsCommandStatuses.NotConfigured,
                    Err = smsResult.Success ? null : smsResult.Error
                },
                cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO GpsCommandResponses (CommandId, Source, ResponseText, ReceivedAt, CreatedAt)
                VALUES (@CommandId, 'system', @Text, GETUTCDATE(), GETUTCDATE())
                """,
                new
                {
                    CommandId = id,
                    Text = smsResult.Success
                        ? "Sent by SMS to the tracker's SIM."
                        : smsResult.Error ?? "No SMS gateway configured."
                },
                cancellationToken: cancellationToken));
            dispatchSucceeded = smsResult.Success;
        }
        else if (device.TraccarDeviceId.HasValue && traccarType is not null)
        {
            var attrs = request.Command.Attributes;
            if (string.Equals(traccarType, "custom", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(rendered))
            {
                attrs ??= new Dictionary<string, object>();
                if (!attrs.ContainsKey("data"))
                    attrs["data"] = rendered;
            }

            var sent = await transportRouter.SendAsync(new GpsTransportSendRequest(
                "Traccar",
                device.TraccarDeviceId,
                traccarType,
                rendered ?? traccarType,
                attrs is null ? null : attrs.ToDictionary(kv => kv.Key, kv => kv.Value)),
                cancellationToken);

            if (sent.Success)
            {
                dispatchSucceeded = true;
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE GpsDeviceCommands SET Status = 'sent', UpdatedAt = GETUTCDATE() WHERE Id = @Id",
                    new { Id = id },
                    cancellationToken: cancellationToken));
            }
            else
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE GpsDeviceCommands
                    SET ErrorMessage = @Err, NextRetryAt = DATEADD(SECOND, @RetrySeconds, GETUTCDATE()), UpdatedAt = GETUTCDATE()
                    WHERE Id = @Id
                    """,
                    new
                    {
                        Id = id,
                        Err = sent.Error ?? "Traccar dispatch failed",
                        RetrySeconds = gpsSettings.Value.CommandRetryIntervalSeconds
                    },
                    cancellationToken: cancellationToken));
            }
        }
        else if (device.TraccarDeviceId.HasValue && definition.TraccarType is not null)
        {
            var sent = await traccar.SendCommandAsync(
                device.TraccarDeviceId.Value, definition.TraccarType, request.Command.Attributes, cancellationToken);
            if (sent)
            {
                dispatchSucceeded = true;
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE GpsDeviceCommands SET Status = 'sent', UpdatedAt = GETUTCDATE() WHERE Id = @Id",
                    new { Id = id },
                    cancellationToken: cancellationToken));
            }
            else
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE GpsDeviceCommands
                    SET ErrorMessage = 'Traccar dispatch failed', NextRetryAt = DATEADD(SECOND, @RetrySeconds, GETUTCDATE()), UpdatedAt = GETUTCDATE()
                    WHERE Id = @Id
                    """,
                    new { Id = id, RetrySeconds = gpsSettings.Value.CommandRetryIntervalSeconds },
                    cancellationToken: cancellationToken));
            }
        }

        if (definition.NotifyAllUsers && dispatchSucceeded)
        {
            var verb = request.Command.CommandType == "engineStop" ? "cut off" : "restored";
            await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
                "vehicle_offline",
                $"Engine {verb} — {device.Name}",
                $"Reason: {request.Command.Reason ?? "Not specified"}",
                NotificationType.EngineCommandSent,
                ReferenceId: id,
                TenantId: tenantContext.GetRequiredTenantId(),
                SuggestedPriority: 3,
                RequestedChannels: [NotificationChannels.InApp, NotificationChannels.Browser],
                Broadcast: false), cancellationToken);
        }

        return ApiResponse<int>.SuccessResponse(
            id,
            dispatchSucceeded ? "Sent to device." : "Command queued.");
        }

    public async Task<ApiResponse<List<TrackerDetailDto>>> GetTrackersAsync(GetTrackersQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = platformScope.ResolveTenantId(request.TenantId);
        var rows = await connection.QueryAsync<TrackerDetailDto>(new CommandDefinition(
            TrackerSql.ListQuery + TrackerTenantSql.DeviceScopeFilter + """
             ORDER BY CASE WHEN v.Name IS NULL THEN 1 ELSE 0 END, v.Name, d.Name
             """,
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));
        return ApiResponse<List<TrackerDetailDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<TrackerDetailDto>> GetTrackerByIdAsync(GetTrackerByIdQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var row = await connection.QueryFirstOrDefaultAsync<TrackerDetailDto>(new CommandDefinition(
            TrackerSql.ListQuery + TrackerTenantSql.DeviceScopeFilter + " AND d.Id = @Id",
            new { request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return row is null
            ? ApiResponse<TrackerDetailDto>.FailResponse("Tracker not found.")
            : ApiResponse<TrackerDetailDto>.SuccessResponse(row);
        }

    public async Task<ApiResponse<TrackerDetailDto>> AssignTrackerAnnualPlanAsync(
        AssignTrackerAnnualPlanCommand request,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            TrackerTenantSql.DeviceExistsForTenant,
            new { Id = request.TrackerId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (!exists)
            return ApiResponse<TrackerDetailDto>.FailResponse("Tracker not found.");

        string? planCode = string.IsNullOrWhiteSpace(request.Body.PlanCode)
            ? null
            : request.Body.PlanCode.Trim().ToUpperInvariant();

        DateTime? startUtc = null;
        DateTime? endUtc = null;
        decimal? amount = null;

        if (planCode is not null)
        {
            var plan = TrackerAnnualPlanCatalog.Resolve(planCode);
            planCode = plan.PlanCode;
            amount = plan.AnnualAmountPkr;

            var existing = await connection.QueryFirstOrDefaultAsync<(DateTime? StartUtc, DateTime? EndUtc)>(
                new CommandDefinition(
                    """
                    SELECT d.TrackerSubscriptionStartUtc AS StartUtc, d.TrackerSubscriptionEndUtc AS EndUtc
                    FROM GpsDevices d
                    LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                    WHERE d.Id = @TrackerId AND d.IsDeleted = 0
                      AND (d.TenantId = @TenantId OR (d.TenantId IS NULL AND v.TenantId = @TenantId))
                    """,
                    new { request.TrackerId, TenantId = tenantId },
                    cancellationToken: cancellationToken));

            if (request.Body.RenewFromToday || request.Body.SubscriptionStartUtc.HasValue || !existing.StartUtc.HasValue)
            {
                startUtc = request.Body.SubscriptionStartUtc?.ToUniversalTime() ?? DateTime.UtcNow;
                endUtc = startUtc.Value.AddYears(1);
            }
            else
            {
                startUtc = existing.StartUtc;
                endUtc = existing.EndUtc ?? existing.StartUtc!.Value.AddYears(1);
            }
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE d SET
                TrackerAnnualPlanCode = @PlanCode,
                TrackerAnnualAmountPkr = @Amount,
                TrackerSubscriptionStartUtc = @StartUtc,
                TrackerSubscriptionEndUtc = @EndUtc,
                UpdatedAt = GETUTCDATE()
            FROM GpsDevices d
            LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            WHERE d.Id = @TrackerId AND d.IsDeleted = 0
              AND (d.TenantId = @TenantId OR (d.TenantId IS NULL AND v.TenantId = @TenantId))
            """,
            new
            {
                request.TrackerId,
                TenantId = tenantId,
                PlanCode = planCode,
                Amount = amount,
                StartUtc = startUtc,
                EndUtc = endUtc
            },
            cancellationToken: cancellationToken));

        return await GetTrackerByIdAsync(new GetTrackerByIdQuery(request.TrackerId), cancellationToken);
    }

    public async Task<ApiResponse<List<TrackerAssignmentDto>>> GetTrackerAssignmentsAsync(GetTrackerAssignmentsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var allowed = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            TrackerTenantSql.DeviceExistsForTenant,
            new { Id = request.TrackerId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (!allowed)
            return ApiResponse<List<TrackerAssignmentDto>>.FailResponse("Tracker not found.");

        var rows = await connection.QueryAsync<TrackerAssignmentDto>(new CommandDefinition(
            """
            SELECT a.Id, a.GpsDeviceId, a.VehicleId,
                   v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                   a.DriverId, dr.FullName AS DriverName,
                   a.InstalledDate, a.RemovedDate, a.InstalledBy, a.RemovedBy, a.Reason, a.IsActive
            FROM GpsDeviceAssignments a
            INNER JOIN Vehicles v ON v.Id = a.VehicleId AND v.IsDeleted = 0
            LEFT JOIN Drivers dr ON dr.Id = a.DriverId AND dr.IsDeleted = 0
            WHERE a.GpsDeviceId = @TrackerId AND a.TenantId = @TenantId
            ORDER BY a.InstalledDate DESC
            """,
            new { request.TrackerId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return ApiResponse<List<TrackerAssignmentDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<List<TrackerInstallVehicleDto>>> GetTrackerInstallVehiclesAsync(GetTrackerInstallVehiclesQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (request.TrackerId is > 0)
        {
            var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                TrackerTenantSql.DeviceExistsForTenant,
                new { Id = request.TrackerId.Value, TenantId = tenantId },
                cancellationToken: cancellationToken));

            if (!exists)
                return ApiResponse<List<TrackerInstallVehicleDto>>.FailResponse("Tracker not found.");
        }

        var rows = await connection.QueryAsync<TrackerInstallVehicleDto>(new CommandDefinition(
            """
            SELECT
                v.Id AS VehicleId,
                v.Name,
                v.RegistrationNumber AS PlateNumber,
                v.VehicleCode,
                CASE
                    WHEN v.Status = 5 THEN CAST(0 AS BIT)
                    WHEN v.Status = 4 THEN CAST(0 AS BIT)
                    WHEN activeTracker.GpsDeviceId IS NULL THEN CAST(1 AS BIT)
                    WHEN @TrackerId IS NOT NULL AND activeTracker.GpsDeviceId = @TrackerId THEN CAST(0 AS BIT)
                    ELSE CAST(0 AS BIT)
                END AS IsSelectable,
                activeTracker.TrackerName AS AssignedTrackerName,
                CASE
                    WHEN v.Status = 5 THEN 'Publish this vehicle before installing a tracker'
                    WHEN v.Status = 4 THEN 'Vehicle is retired'
                    WHEN activeTracker.GpsDeviceId IS NULL THEN NULL
                    WHEN @TrackerId IS NOT NULL AND activeTracker.GpsDeviceId = @TrackerId
                        THEN 'Currently installed on this tracker'
                    WHEN activeTracker.TrackerName IS NOT NULL THEN CONCAT('Already assigned to ', activeTracker.TrackerName)
                    ELSE 'Already has an active tracker'
                END AS BlockedReason
            FROM Vehicles v
            OUTER APPLY (
                SELECT TOP 1 d.Id AS GpsDeviceId, d.Name AS TrackerName
                FROM GpsDevices d
                WHERE d.IsDeleted = 0
                  AND (d.TenantId = @TenantId OR d.TenantId IS NULL)
                  AND (
                      EXISTS (
                          SELECT 1 FROM GpsDeviceAssignments aa
                          WHERE aa.GpsDeviceId = d.Id AND aa.VehicleId = v.Id
                            AND aa.IsActive = 1 AND aa.TenantId = @TenantId
                      )
                      OR d.VehicleId = v.Id
                      OR d.Id = v.GpsDeviceId
                  )
                ORDER BY
                    CASE WHEN EXISTS (
                        SELECT 1 FROM GpsDeviceAssignments aa
                        WHERE aa.GpsDeviceId = d.Id AND aa.VehicleId = v.Id
                          AND aa.IsActive = 1 AND aa.TenantId = @TenantId
                    ) THEN 0 ELSE 1 END,
                    d.UpdatedAt DESC
            ) activeTracker
            WHERE v.TenantId = @TenantId
              AND v.IsDeleted = 0
            ORDER BY IsSelectable DESC, v.Name
            """,
            new { TenantId = tenantId, TrackerId = request.TrackerId },
            cancellationToken: cancellationToken));

        return ApiResponse<List<TrackerInstallVehicleDto>>.SuccessResponse(rows.ToList());
        }


    private static async Task<string?> ValidateVehicleForDeviceAsync(
        System.Data.IDbConnection connection,
        int vehicleId,
        int tenantId,
        CancellationToken cancellationToken)
    {
        var status = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Status FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = vehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (status is null)
            return "Vehicle not found.";

        if (status == (int)VehicleStatus.Draft)
            return "Cannot link a GPS device to a draft vehicle. Complete the vehicle first.";

        return null;
    }
}
