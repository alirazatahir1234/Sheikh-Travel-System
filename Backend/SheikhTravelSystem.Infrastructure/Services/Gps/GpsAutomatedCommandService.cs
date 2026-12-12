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
    public async Task<ApiResponse<int>> QueueAsync(
        int tenantId,
        int gpsDeviceId,
        string commandType,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var (previousTenant, previousSlug) = (tenantContext.TenantId, tenantContext.TenantSlug);
        try
        {
            return await QueueCoreAsync(tenantId, gpsDeviceId, commandType, reason, cancellationToken);
        }
        finally
        {
            tenantContext.RestoreTenant(previousTenant, previousSlug);
        }
    }

    private async Task<ApiResponse<int>> QueueCoreAsync(
        int tenantId,
        int gpsDeviceId,
        string commandType,
        string reason,
        CancellationToken cancellationToken)
    {
        tenantContext.SetTenant(tenantId);
        var definition = GpsCommandCatalog.Find(commandType);
        if (definition is null)
            return ApiResponse<int>.FailResponse("Unknown command type.");

        using var connection = dbFactory.CreateConnection();
        var device = await connection.QueryFirstOrDefaultAsync<(int Id, int? TraccarDeviceId, int? TrackerModelId, int? VehicleId, string? RelayPurpose)>(
            new CommandDefinition(
                """
                SELECT Id, TraccarDeviceId, TrackerModelId, VehicleId, RelayPurpose
                FROM GpsDevices
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """,
                new { Id = gpsDeviceId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (device.Id == 0)
            return ApiResponse<int>.FailResponse("Device not found.");

        GpsTranslateResult? translated = null;
        if (device.TrackerModelId is > 0)
        {
            translated = await commandTranslator.TranslateAsync(new GpsTranslateRequest(
                gpsDeviceId, device.TrackerModelId, commandType, null), cancellationToken);
        }

        var traccarType = translated?.Success == true ? translated.TraccarType : definition.TraccarType;
        var transport = translated?.Success == true ? translated.Transport : (definition.TraccarType is null ? "Sms" : "Traccar");
        var rendered = translated?.Success == true ? translated.RenderedPayload : null;

        // Automations obey the same speed interlock as people: a vehicle-stopping command is armed
        // (not sent) until a fresh position shows the vehicle below the company's speed limit.
        var settings = await LoadSettingsAsync(connection, tenantId, cancellationToken);
        CutoffDecision? armDecision = null;
        if (GpsCommandPolicy.IsEngineSafetyCommand(commandType, device.RelayPurpose))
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

        var status = armDecision is null ? GpsCommandStatuses.Pending : GpsCommandStatuses.Armed;
        var expiryMinutes = armDecision is null
            ? GpsCommandPolicy.ExpiryMinutes(commandType, settings)
            : settings.ArmedMaxMinutes;

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            INSERT INTO GpsDeviceCommands
                (GpsDeviceId, CommandType, CommandKey, Transport, RenderedPayload, Status,
                 Reason, MaxRetries, TenantId, RequestedBy, RequestedAt, CreatedAt, IsDeleted,
                 ExpiresAt, ArmedAt, ArmedReason, Source)
            OUTPUT INSERTED.Id
            VALUES
                (@GpsDeviceId, @CommandType, @CommandKey, @Transport, @RenderedPayload, @Status,
                 @Reason, @MaxRetries, @TenantId, N'system:fatigue', GETUTCDATE(), GETUTCDATE(), 0,
                 DATEADD(MINUTE, @ExpiryMinutes, GETUTCDATE()),
                 CASE WHEN @Status = N'armed' THEN GETUTCDATE() ELSE NULL END,
                 @ArmedReason, N'automation')
            """,
            new
            {
                GpsDeviceId = gpsDeviceId,
                CommandType = commandType,
                CommandKey = commandType,
                Transport = transport,
                RenderedPayload = rendered,
                Reason = reason,
                MaxRetries = gpsSettings.Value.CommandMaxRetries,
                TenantId = tenantId,
                Status = status,
                ExpiryMinutes = expiryMinutes,
                ArmedReason = armDecision?.Reason
            },
            cancellationToken: cancellationToken));

        if (armDecision is not null)
            return ApiResponse<int>.SuccessResponse(id, $"Automated command armed — {armDecision.Reason}");

        if (device.TraccarDeviceId.HasValue && traccarType is not null)
        {
            var sent = await transportRouter.SendAsync(new GpsTransportSendRequest(
                "Traccar",
                device.TraccarDeviceId,
                traccarType,
                rendered ?? traccarType,
                null), cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE GpsDeviceCommands
                SET Status = @Status, ErrorMessage = @Err, UpdatedAt = GETUTCDATE()
                WHERE Id = @Id AND TenantId = @TenantId
                """,
                new
                {
                    Id = id,
                    TenantId = tenantId,
                    Status = sent.Success ? "sent" : "pending",
                    Err = sent.Error
                },
                cancellationToken: cancellationToken));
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
        // Called from position ingest (geofence engine block), which runs every company's devices in one scope:
        // the borrowed tenant must not stay set for the next company's positions.
        var (previousTenant, previousSlug) = (tenantContext.TenantId, tenantContext.TenantSlug);
        try
        {
            return await QueueForApprovalCoreAsync(tenantId, vehicleId, commandType, reason, requestedBy, cancellationToken);
        }
        finally
        {
            tenantContext.RestoreTenant(previousTenant, previousSlug);
        }
    }

    private async Task<ApiResponse<int>> QueueForApprovalCoreAsync(
        int tenantId,
        int vehicleId,
        string commandType,
        string reason,
        string requestedBy,
        CancellationToken cancellationToken)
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
}
