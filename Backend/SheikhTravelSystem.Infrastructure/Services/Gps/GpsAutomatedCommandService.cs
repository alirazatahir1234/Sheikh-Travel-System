using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

public sealed class GpsAutomatedCommandService(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    IGpsCommandTranslator commandTranslator,
    IGpsTransportRouter transportRouter,
    IOptions<GpsSettings> gpsSettings) : IGpsAutomatedCommandService
{
    /// <summary>Fatigue escalation: unchanged behaviour, recorded as "system:fatigue".</summary>
    public Task<ApiResponse<int>> QueueAsync(
        int tenantId,
        int gpsDeviceId,
        string commandType,
        string reason,
        CancellationToken cancellationToken = default)
        => QueueAsync(new GpsAutomatedCommandRequest(
            tenantId, gpsDeviceId, commandType, reason, "automation", "system:fatigue",
            CriticalNeedsApproval: false), cancellationToken);

    public async Task<ApiResponse<int>> QueueAsync(GpsAutomatedCommandRequest request, CancellationToken cancellationToken = default)
    {
        var tenantId = request.TenantId;
        tenantContext.SetTenant(tenantId);
        var definition = GpsCommandCatalog.Find(request.CommandType);
        if (definition is null)
            return ApiResponse<int>.FailResponse("Unknown command type.");

        using var connection = dbFactory.CreateConnection();
        var device = await connection.QueryFirstOrDefaultAsync<DeviceRow>(
            new CommandDefinition(
                """
                SELECT Id, TraccarDeviceId, TrackerModelId, VehicleId, RelayPurpose,
                       SupportsEngineCutoff, SupportsRelay, SimNumber
                FROM GpsDevices
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """,
                new { Id = request.GpsDeviceId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (device is null || device.Id == 0)
            return ApiResponse<int>.FailResponse("Device not found.");

        // Only what this tracker can do.
        var capable = definition.CapabilityColumn switch
        {
            "SupportsEngineCutoff" => device.SupportsEngineCutoff,
            "SupportsRelay" => device.SupportsRelay,
            _ => true
        };
        if (!capable)
            return ApiResponse<int>.FailResponse($"Not supported by this tracker ({definition.Label}).");

        // One command of a kind in flight per tracker, as for a person's send.
        var inFlight = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM GpsDeviceCommands
                WHERE GpsDeviceId = @GpsDeviceId AND CommandType = @CommandType AND TenantId = @TenantId
                  AND Status IN (N'pending', N'sent', N'PendingApproval', N'armed') AND IsDeleted = 0
            ) THEN 1 ELSE 0 END
            """,
            new { request.GpsDeviceId, request.CommandType, TenantId = tenantId },
            cancellationToken: cancellationToken));
        if (inFlight)
            return ApiResponse<int>.FailResponse($"A {definition.Label} command is already in flight for this tracker.");

        GpsTranslateResult? translated = null;
        if (device.TrackerModelId is > 0)
        {
            translated = await commandTranslator.TranslateAsync(new GpsTranslateRequest(
                request.GpsDeviceId, device.TrackerModelId, request.CommandType,
                request.Attributes is null ? null : new Dictionary<string, string>(request.Attributes)), cancellationToken);
        }

        var traccarType = translated?.Success == true ? translated.TraccarType : definition.TraccarType;
        var transport = translated?.Success == true ? translated.Transport : (definition.TraccarType is null ? "Sms" : "Traccar");
        var rendered = translated?.Success == true ? translated.RenderedPayload : null;

        var settings = await LoadSettingsAsync(connection, tenantId, cancellationToken);

        // A command that can stop a vehicle never goes out on a machine's word alone.
        var requiresApproval = request.RequireApproval
            || (request.CriticalNeedsApproval && GpsCommandPolicy.RiskOf(request.CommandType) == CommandRisk.Critical);

        // Automations obey the same speed interlock as people: a vehicle-stopping command is armed
        // (not sent) until a fresh position shows the vehicle below the company's speed limit.
        CutoffDecision? armDecision = null;
        if (!requiresApproval && GpsCommandPolicy.IsEngineSafetyCommand(request.CommandType, device.RelayPurpose))
        {
            var position = await connection.QueryFirstOrDefaultAsync<(decimal? Speed, DateTime? LastUpdate)>(
                new CommandDefinition(
                    "SELECT CAST(Speed AS DECIMAL(9,2)) AS Speed, LastUpdate FROM VehicleCurrentLocation WHERE VehicleId = @VehicleId",
                    new { VehicleId = device.VehicleId ?? 0 },
                    cancellationToken: cancellationToken));
            var decision = GpsCommandPolicy.EvaluateCutoff(
                GpsUtcDateTime.AsUtc(position.LastUpdate), position.Speed, DateTime.UtcNow, settings);
            if (!decision.Allowed) armDecision = decision;
        }

        var status = requiresApproval ? GpsCommandStatuses.PendingApproval
            : armDecision is null ? GpsCommandStatuses.Pending
            : GpsCommandStatuses.Armed;
        var expiryMinutes = status switch
        {
            GpsCommandStatuses.PendingApproval => settings.ApprovalTimeoutMinutes,
            GpsCommandStatuses.Armed => settings.ArmedMaxMinutes,
            _ => GpsCommandPolicy.ExpiryMinutes(request.CommandType, settings)
        };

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
                request.GpsDeviceId,
                request.CommandType,
                CommandKey = request.CommandType,
                Transport = transport,
                RenderedPayload = rendered,
                Reason = Trim(request.Reason, 200),
                Attributes = request.Attributes is { Count: > 0 } ? JsonSerializer.Serialize(request.Attributes) : null,
                MaxRetries = gpsSettings.Value.CommandMaxRetries,
                TenantId = tenantId,
                RequestedBy = Trim(request.RequestedBy, 100),
                Status = status,
                ApprovalStatus = requiresApproval ? "Pending" : null,
                ExpiryMinutes = expiryMinutes,
                ArmedReason = Trim(armDecision?.Reason, 200),
                Note = Trim(request.Note, 500),
                Source = Trim(request.Source, 30),
                request.BatchId
            },
            cancellationToken: cancellationToken));

        if (requiresApproval)
            return ApiResponse<int>.SuccessResponse(id, "Waiting for approval.");
        if (armDecision is not null)
            return ApiResponse<int>.SuccessResponse(id, $"Armed — {armDecision.Reason}");

        if (string.Equals(transport, "Sms", StringComparison.OrdinalIgnoreCase))
        {
            var sms = await transportRouter.SendAsync(new GpsTransportSendRequest(
                "Sms", null, null, rendered ?? request.CommandType, null, device.SimNumber), cancellationToken);
            await SetStatusAsync(connection, id, tenantId,
                sms.Success ? GpsCommandStatuses.Sent : GpsCommandStatuses.NotConfigured, sms.Error, cancellationToken);
            return ApiResponse<int>.SuccessResponse(id, sms.Success ? "Sent by SMS." : sms.Error ?? "SMS not sent.");
        }

        if (device.TraccarDeviceId.HasValue && traccarType is not null)
        {
            IDictionary<string, object>? attributes = request.Attributes?.ToDictionary(kv => kv.Key, kv => (object)kv.Value);
            var sent = await transportRouter.SendAsync(new GpsTransportSendRequest(
                "Traccar",
                device.TraccarDeviceId,
                traccarType,
                rendered ?? traccarType,
                attributes), cancellationToken);

            // Not sent now: it stays pending, and the retry worker tries again until it expires.
            await SetStatusAsync(connection, id, tenantId,
                sent.Success ? GpsCommandStatuses.Sent : GpsCommandStatuses.Pending, sent.Error, cancellationToken);
        }

        return ApiResponse<int>.SuccessResponse(id, "Automated command queued.");
    }

    public async Task<ApiResponse<int>> QueueForApprovalAsync(
        int tenantId,
        int vehicleId,
        string commandType,
        string reason,
        string requestedBy,
        CancellationToken cancellationToken = default)
    {
        tenantContext.SetTenant(tenantId);
        var definition = GpsCommandCatalog.Find(commandType);
        if (definition is null)
            return ApiResponse<int>.FailResponse("Unknown command type.");

        var capabilityFilter = definition.CapabilityColumn switch
        {
            "SupportsEngineCutoff" => "AND SupportsEngineCutoff = 1",
            "SupportsRelay" => "AND SupportsRelay = 1",
            _ => string.Empty
        };

        using var connection = dbFactory.CreateConnection();
        var device = await connection.QueryFirstOrDefaultAsync<(int Id, int? TrackerModelId)>(
            new CommandDefinition(
                $"""
                SELECT TOP 1 Id, TrackerModelId
                FROM GpsDevices
                WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0 {capabilityFilter}
                ORDER BY Id
                """,
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (device.Id == 0)
            return ApiResponse<int>.FailResponse($"The vehicle has no device that supports {definition.Label}.");

        var alreadyWaiting = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(1) FROM GpsDeviceCommands
            WHERE GpsDeviceId = @DeviceId AND TenantId = @TenantId AND CommandType = @CommandType
              AND IsDeleted = 0 AND Status IN (N'PendingApproval', N'pending', N'armed')
            """,
            new { DeviceId = device.Id, TenantId = tenantId, CommandType = commandType },
            cancellationToken: cancellationToken));

        if (alreadyWaiting > 0)
            return ApiResponse<int>.FailResponse("A matching command is already waiting for this vehicle.");

        GpsTranslateResult? translated = null;
        if (device.TrackerModelId is > 0)
        {
            translated = await commandTranslator.TranslateAsync(new GpsTranslateRequest(
                device.Id, device.TrackerModelId, commandType, null), cancellationToken);
        }

        var transport = translated?.Success == true ? translated.Transport : (definition.TraccarType is null ? "Sms" : "Traccar");
        var rendered = translated?.Success == true ? translated.RenderedPayload : null;

        // A Command Center approval request like any other: it expires when no one approves it within the
        // company's approval timeout, and its source reads "automation". Approving it runs the speed interlock
        // (GpsDeviceRepository.FinalizeApprovalAndDispatchAsync), which arms the command until the vehicle is slow.
        var settings = await LoadSettingsAsync(connection, tenantId, cancellationToken);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            INSERT INTO GpsDeviceCommands
                (GpsDeviceId, CommandType, CommandKey, Transport, RenderedPayload, Status, ApprovalStatus,
                 Reason, MaxRetries, TenantId, RequestedBy, RequestedAt, CreatedAt, IsDeleted,
                 ExpiresAt, Source)
            OUTPUT INSERTED.Id
            VALUES
                (@GpsDeviceId, @CommandType, @CommandKey, @Transport, @RenderedPayload, N'PendingApproval', N'Pending',
                 @Reason, @MaxRetries, @TenantId, @RequestedBy, GETUTCDATE(), GETUTCDATE(), 0,
                 DATEADD(MINUTE, @ApprovalTimeoutMinutes, GETUTCDATE()), N'automation')
            """,
            new
            {
                GpsDeviceId = device.Id,
                CommandType = commandType,
                CommandKey = commandType,
                Transport = transport,
                RenderedPayload = rendered,
                Reason = reason,
                MaxRetries = gpsSettings.Value.CommandMaxRetries,
                TenantId = tenantId,
                RequestedBy = requestedBy,
                settings.ApprovalTimeoutMinutes
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(id, "Queued for approval.");
    }

    private static Task SetStatusAsync(
        System.Data.IDbConnection connection, int id, int tenantId, string status, string? error, CancellationToken cancellationToken)
        => connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDeviceCommands
            SET Status = @Status, ErrorMessage = @Err, UpdatedAt = GETUTCDATE()
            WHERE Id = @Id AND TenantId = @TenantId
            """,
            new { Id = id, TenantId = tenantId, Status = status, Err = Trim(error, 500) },
            cancellationToken: cancellationToken));

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static async Task<CommandCenterSettings> LoadSettingsAsync(
        System.Data.IDbConnection connection, int tenantId, CancellationToken cancellationToken)
    {
        var row = await connection.QueryFirstOrDefaultAsync<(decimal Speed, int PosAge, bool Approval, int CritExpiry, int ArmedMax, int ApprovalTimeout)>(
            new CommandDefinition(
                """
                SELECT EngineCutoffMaxSpeedKmh, MaxPositionAgeMinutes, RequireApprovalForCritical,
                       CriticalExpiryMinutes, ArmedMaxMinutes, ApprovalTimeoutMinutes
                FROM GpsCommandCenterSettings WHERE TenantId = @TenantId
                """,
                new { TenantId = tenantId },
                cancellationToken: cancellationToken));

        return row == default
            ? CommandCenterSettings.Default
            : new CommandCenterSettings(row.Speed, row.PosAge, row.Approval, row.CritExpiry, row.ArmedMax, row.ApprovalTimeout).Normalized();
    }

    private sealed class DeviceRow
    {
        public int Id { get; init; }
        public int? TraccarDeviceId { get; init; }
        public int? TrackerModelId { get; init; }
        public int? VehicleId { get; init; }
        public string? RelayPurpose { get; init; }
        public bool SupportsEngineCutoff { get; init; }
        public bool SupportsRelay { get; init; }
        public string? SimNumber { get; init; }
    }
}
