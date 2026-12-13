using SheikhTravelSystem.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Traccar;

public sealed class TrackerRegistrationService(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    ITraccarClient traccar,
    IOptions<TraccarOptions> traccarOptions,
    ILogger<TrackerRegistrationService> logger) : ITrackerRegistrationService
{
    public async Task<ApiResponse<TrackerRegisteredDto>> RegisterAsync(RegisterTrackerDto dto, CancellationToken ct = default)
    {
        if (!TrackerCatalog.ValidCategories.Contains(dto.Category))
            return ApiResponse<TrackerRegisteredDto>.FailResponse("Invalid device category.");

        using var connection = dbFactory.CreateConnection();

        var model = await ResolveModelAsync(connection, dto.TrackerModelId, dto.TrackerModelKey, ct);
        if (model is null)
            return ApiResponse<TrackerRegisteredDto>.FailResponse("Invalid tracker model.");

        var effectiveTenantId = dto.TargetTenantId is int targetTid && targetTid > 0 && currentUser.IsPlatformSuperAdmin
            ? targetTid
            : tenantContext.GetRequiredTenantId();

        var duplicate = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM GpsDevices WHERE UniqueId = @UniqueId AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
            new { dto.UniqueId, TenantId = effectiveTenantId }, cancellationToken: ct));
        if (duplicate)
            return ApiResponse<TrackerRegisteredDto>.FailResponse("IMEI already registered.");

        // One tracker, one company: device callbacks resolve the company from the IMEI, so the
        // same IMEI active in two companies could route one company's positions to the other.
        // Company-less rows (Traccar sync imports) do not block.
        if (await GpsDeviceImeiOwnership.IsActiveInOtherCompanyAsync(connection, dto.UniqueId, effectiveTenantId, null, ct))
            return ApiResponse<TrackerRegisteredDto>.FailResponse(GpsDeviceImeiOwnership.OtherCompanyMessage);

        var licenseError = await GpsDeviceLicenseGuard.CheckCapacityAsync(connection, effectiveTenantId, ct);
        if (licenseError is not null)
            return ApiResponse<TrackerRegisteredDto>.FailResponse(licenseError);

        if (dto.VehicleId.HasValue)
        {
            var vehicleError = await ValidateVehicleAsync(connection, dto.VehicleId.Value, effectiveTenantId, ct);
            if (vehicleError is not null)
                return ApiResponse<TrackerRegisteredDto>.FailResponse(vehicleError);
        }

        if (dto.DriverId.HasValue)
        {
            var driverError = await ValidateDriverAsync(connection, dto.DriverId.Value, effectiveTenantId, ct);
            if (driverError is not null)
                return ApiResponse<TrackerRegisteredDto>.FailResponse(driverError);
        }

        var opts = traccarOptions.Value;
        if (!opts.IsConfigured || !opts.Enabled)
            return ApiResponse<TrackerRegisteredDto>.FailResponse(
                "Traccar is not configured. Set Traccar:BaseUrl, credentials, and Enabled=true before registering trackers.");

        var traccarPayload = new TraccarDevicePayload(
            dto.Name,
            dto.UniqueId,
            dto.Category.ToLowerInvariant(),
            dto.Phone,
            model.Name,
            dto.Contact,
            dto.Disabled);

        var traccarResult = await traccar.CreateDeviceAsync(traccarPayload, ct);
        if (!traccarResult.Success || traccarResult.Value is null)
        {
            logger.LogWarning("Traccar registration failed for IMEI {Imei}: {Error}", dto.UniqueId, traccarResult.ErrorMessage);
            return ApiResponse<TrackerRegisteredDto>.FailResponse(
                traccarResult.ErrorMessage ?? "Failed to create device in Traccar.");
        }

        var traccarDeviceId = traccarResult.Value.Id;
        var tenantId = effectiveTenantId;
        var createdBy = currentUser.UserId?.ToString();

        try
        {
            var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                @"INSERT INTO GpsDevices (
                    TenantId, VehicleId, DriverId, UniqueId, Name, Category, Phone, Contact, SosNumber, Disabled,
                    Protocol, Model, Vendor, TrackerModelKey, TrackerModelId,
                    SupportsEngineCutoff, SupportsRelay, RelayOutput, RelayPurpose,
                    SerialNumber, InstallationDate, InstalledBy, InstallationNotes,
                    CountryCode, SIMProvider, SIMPackage, MonthlySIMCost,
                    WarrantyStart, WarrantyEnd, PurchaseDate, PurchasePrice, CurrentStatus,
                    TraccarDeviceId, IsActive, CreatedAt, CreatedBy, IsDeleted)
                  OUTPUT INSERTED.Id
                  VALUES (
                    @TenantId, @VehicleId, @DriverId, @UniqueId, @Name, @Category, @Phone, @Contact, @SosNumber, @Disabled,
                    @Protocol, @Model, @Vendor, @TrackerModelKey, @TrackerModelId,
                    @SupportsEngineCutoff, @SupportsRelay, @RelayOutput, @RelayPurpose,
                    @SerialNumber, @InstallationDate, @InstalledBy, @InstallationNotes,
                    @CountryCode, @SIMProvider, @SIMPackage, @MonthlySIMCost,
                    @WarrantyStart, @WarrantyEnd, @PurchaseDate, @PurchasePrice, @CurrentStatus,
                    @TraccarDeviceId, 1, GETUTCDATE(), @CreatedBy, 0)",
                BuildInsertParams(dto, model, traccarDeviceId, tenantId, createdBy),
                cancellationToken: ct));

            var vehicleInfo = await GetVehicleInfoAsync(connection, dto.VehicleId, ct);
            var statusMessage = dto.VehicleId.HasValue
                ? "Waiting for first GPS signal"
                : "Registered · Not assigned";

            return ApiResponse<TrackerRegisteredDto>.SuccessResponse(
                new TrackerRegisteredDto(
                    id,
                    dto.Name,
                    dto.UniqueId,
                    model.ProtocolLabel,
                    string.IsNullOrWhiteSpace(vehicleInfo.Name) ? null : vehicleInfo.Name,
                    string.IsNullOrWhiteSpace(vehicleInfo.Plate) ? null : vehicleInfo.Plate,
                    traccarDeviceId,
                    statusMessage),
                "Tracker registered successfully.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SheikhGo tracker insert failed after Traccar create {TraccarId}; rolling back", traccarDeviceId);
            await traccar.DeleteDeviceAsync(traccarDeviceId, ct);
            return ApiResponse<TrackerRegisteredDto>.FailResponse("Failed to save tracker. Traccar device was rolled back.");
        }
    }

    public async Task<ApiResponse<bool>> UpdateAsync(int id, UpdateTrackerDto dto, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (!await DeviceBelongsToTenantAsync(connection, id, tenantId, ct))
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var model = await ResolveModelAsync(connection, dto.TrackerModelId, dto.TrackerModelKey, ct);
        if (model is null)
            return ApiResponse<bool>.FailResponse("Invalid tracker model.");

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? TraccarDeviceId, string UniqueId)>(
            new CommandDefinition(
                "SELECT Id, TraccarDeviceId, UniqueId FROM GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                new { Id = id }, cancellationToken: ct));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var uniqueId = string.IsNullOrWhiteSpace(dto.UniqueId)
            ? existing.UniqueId
            : dto.UniqueId.Trim();

        if (!System.Text.RegularExpressions.Regex.IsMatch(uniqueId, @"^\d{15}$"))
            return ApiResponse<bool>.FailResponse("IMEI must be exactly 15 digits.");

        if (!string.Equals(uniqueId, existing.UniqueId, StringComparison.Ordinal))
        {
            var duplicate = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT CASE WHEN EXISTS(SELECT 1 FROM GpsDevices WHERE UniqueId = @UniqueId AND Id <> @Id AND IsDeleted = 0) THEN 1 ELSE 0 END",
                new { UniqueId = uniqueId, Id = id }, cancellationToken: ct));
            if (duplicate)
                return ApiResponse<bool>.FailResponse("IMEI already registered.");
        }

        var opts = traccarOptions.Value;
        TraccarDevice? traccarSnapshot = null;
        var traccarPayload = existing.TraccarDeviceId.HasValue
            ? new TraccarUpdateDevicePayload(
                existing.TraccarDeviceId.Value,
                dto.Name,
                uniqueId,
                dto.Category.ToLowerInvariant(),
                dto.Phone,
                model.Name,
                dto.Contact,
                dto.Disabled)
            : null;

        if (opts.IsConfigured && opts.Enabled && traccarPayload is not null)
        {
            traccarSnapshot = await traccar.GetDeviceByIdAsync(existing.TraccarDeviceId!.Value, ct);
            var updateResult = await traccar.UpdateDeviceAsync(traccarPayload, ct);
            if (!updateResult.Success)
                return ApiResponse<bool>.FailResponse(updateResult.ErrorMessage ?? "Traccar sync failed.");
        }

        try
        {
            var rows = await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE GpsDevices SET
                    TenantId = COALESCE(TenantId, @TenantId),
                    Name = @Name,
                    UniqueId = @UniqueId,
                    Category = @Category, Phone = @Phone, Contact = @Contact, SosNumber = @SosNumber, Disabled = @Disabled,
                    Protocol = @Protocol, Model = @Model, Vendor = @Vendor,
                    TrackerModelKey = @TrackerModelKey, TrackerModelId = @TrackerModelId,
                    SupportsEngineCutoff = @SupportsEngineCutoff, SupportsRelay = @SupportsRelay,
                    RelayOutput = @RelayOutput, RelayPurpose = @RelayPurpose,
                    SerialNumber = @SerialNumber,
                    CountryCode = @CountryCode, SIMProvider = @SIMProvider, SIMPackage = @SIMPackage,
                    MonthlySIMCost = @MonthlySIMCost, WarrantyStart = @WarrantyStart, WarrantyEnd = @WarrantyEnd,
                    PurchaseDate = @PurchaseDate, PurchasePrice = @PurchasePrice,
                    IsActive = @IsActive, UpdatedAt = GETUTCDATE(), UpdatedBy = @UpdatedBy
                  WHERE Id = @Id AND IsDeleted = 0",
                new
                {
                    Id = id,
                    TenantId = tenantId,
                    dto.Name,
                    UniqueId = uniqueId,
                    Category = dto.Category.ToLowerInvariant(),
                    dto.Phone,
                    dto.Contact,
                    SosNumber = string.IsNullOrWhiteSpace(dto.SosNumber) ? null : dto.SosNumber.Trim(),
                    dto.Disabled,
                    Protocol = model.Protocol,
                    Model = FormatModelLabel(model),
                    Vendor = model.BrandName,
                    TrackerModelKey = model.CatalogKey,
                    TrackerModelId = model.Id,
                    dto.SupportsEngineCutoff,
                    SupportsRelay = dto.SupportsEngineCutoff,
                    RelayOutput = dto.SupportsEngineCutoff ? dto.RelayOutput : null,
                    RelayPurpose = dto.SupportsEngineCutoff ? (dto.RelayPurpose ?? "EngineImmobilizer") : null,
                    dto.SerialNumber,
                    dto.CountryCode,
                    dto.SIMProvider,
                    dto.SIMPackage,
                    dto.MonthlySIMCost,
                    WarrantyStart = ToSqlDate(dto.WarrantyStart),
                    WarrantyEnd = ToSqlDate(dto.WarrantyEnd),
                    PurchaseDate = ToSqlDate(dto.PurchaseDate),
                    dto.PurchasePrice,
                    dto.IsActive,
                    UpdatedBy = currentUser.UserId?.ToString()
                },
                cancellationToken: ct));

            if (rows == 0)
            {
                await RevertTraccarAsync(traccarSnapshot, ct);
                return ApiResponse<bool>.FailResponse("Tracker not found.");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Tracker DB update failed for {TrackerId}; reverting Traccar", id);
            await RevertTraccarAsync(traccarSnapshot, ct);
            return ApiResponse<bool>.FailResponse("Failed to update tracker. Traccar changes were rolled back.");
        }

        return ApiResponse<bool>.SuccessResponse(true, "Tracker updated.");
    }

    public async Task<ApiResponse<bool>> DeleteAsync(int id, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (!await DeviceBelongsToTenantAsync(connection, id, tenantId, ct))
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? TraccarDeviceId, string UniqueId)>(
            new CommandDefinition(
                "SELECT Id, TraccarDeviceId, UniqueId FROM GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                new { Id = id }, cancellationToken: ct));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var opts = traccarOptions.Value;
        if (opts.IsConfigured && opts.Enabled)
        {
            // Rows imported without a Traccar id still exist in Traccar under the IMEI; delete that device
            // too, otherwise the next Traccar sync re-imports the "deleted" tracker.
            var traccarDeviceId = existing.TraccarDeviceId
                ?? (await traccar.GetDeviceByUniqueIdAsync(existing.UniqueId, ct))?.Id;
            if (traccarDeviceId.HasValue && !await traccar.DeleteDeviceAsync(traccarDeviceId.Value, ct))
            {
                logger.LogWarning("Traccar delete failed for device {TraccarDeviceId} (tracker {TrackerId}).",
                    traccarDeviceId.Value, id);
                return ApiResponse<bool>.FailResponse(
                    "Could not remove the device from the Traccar server (server unreachable or rejected the request). Tracker was not deleted - try again.");
            }
        }

        // Detach from any vehicle first so no vehicle keeps pointing at a deleted tracker.
        var now = DateTime.UtcNow;
        await CloseActiveAssignmentAsync(connection, id, tenantId, null, "Tracker deleted", ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE Vehicles SET GpsDeviceId = NULL, UpdatedAt = @Now WHERE GpsDeviceId = @DeviceId AND TenantId = @TenantId",
            new { DeviceId = id, TenantId = tenantId, Now = now },
            cancellationToken: ct));

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE GpsDevices SET IsDeleted = 1, VehicleId = NULL, DriverId = NULL, TraccarDeviceId = NULL, UpdatedAt = @Now " +
            "WHERE Id = @Id AND IsDeleted = 0",
            new { Id = id, Now = now }, cancellationToken: ct));

        return rows == 0
            ? ApiResponse<bool>.FailResponse("Tracker not found.")
            : ApiResponse<bool>.SuccessResponse(true, "Tracker removed.");
    }

    public async Task<ApiResponse<bool>> InstallAsync(int id, InstallTrackerDto dto, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (!await DeviceBelongsToTenantAsync(connection, id, tenantId, ct))
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? VehicleId, bool SupportsEngineCutoff, string? CurrentStatus, string Name)>(
            new CommandDefinition(
                "SELECT Id, VehicleId, SupportsEngineCutoff, CurrentStatus, Name FROM GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                new { Id = id }, cancellationToken: ct));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var hasActive = await HasActiveAssignmentAsync(connection, id, tenantId, ct);
        if (hasActive || existing.VehicleId.HasValue)
        {
            var vehicleInfo = await GetVehicleInfoAsync(connection, existing.VehicleId, ct);
            var label = string.IsNullOrWhiteSpace(vehicleInfo.Name) ? "another vehicle" : $"{vehicleInfo.Name} ({vehicleInfo.Plate})";
            return ApiResponse<bool>.FailResponse(
                $"This tracker is already installed on {label}. Remove or transfer the current installation before assigning it to another vehicle.");
        }

        var status = existing.CurrentStatus ?? "Available";
        if (!TrackerCatalog.InstallableStatuses.Contains(status))
            return ApiResponse<bool>.FailResponse($"Tracker cannot be installed while status is {status}.");

        return await AssignToVehicleAsync(connection, id, dto, tenantId, existing.SupportsEngineCutoff, reason: null, ct);
    }

    public async Task<ApiResponse<bool>> TransferAsync(int id, TransferTrackerDto dto, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (!await DeviceBelongsToTenantAsync(connection, id, tenantId, ct))
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? VehicleId, bool SupportsEngineCutoff, string? CurrentStatus)>(
            new CommandDefinition(
                "SELECT Id, VehicleId, SupportsEngineCutoff, CurrentStatus FROM GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                new { Id = id }, cancellationToken: ct));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        if (!await HasActiveAssignmentAsync(connection, id, tenantId, ct) && !existing.VehicleId.HasValue)
            return ApiResponse<bool>.FailResponse("Tracker is not currently installed. Use Install instead of Transfer.");

        if (existing.VehicleId == dto.VehicleId)
            return ApiResponse<bool>.FailResponse("Tracker is already installed on the selected vehicle.");

        await CloseActiveAssignmentAsync(connection, id, tenantId, dto.InstalledBy, dto.Reason, ct);

        var installDto = new InstallTrackerDto(
            dto.VehicleId, dto.DriverId, dto.InstallationDate, dto.InstalledBy, dto.InstallationNotes, dto.RelayOutput);

        return await AssignToVehicleAsync(connection, id, installDto, tenantId, existing.SupportsEngineCutoff, dto.Reason, ct);
    }

    public async Task<ApiResponse<bool>> UninstallAsync(int id, UninstallTrackerDto? dto = null, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        if (!await DeviceBelongsToTenantAsync(connection, id, tenantId, ct))
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        var existing = await connection.QueryFirstOrDefaultAsync<(int Id, int? VehicleId)>(
            new CommandDefinition(
                "SELECT Id, VehicleId FROM GpsDevices WHERE Id = @Id AND IsDeleted = 0",
                new { Id = id }, cancellationToken: ct));

        if (existing.Id == 0)
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        if (!existing.VehicleId.HasValue && !await HasActiveAssignmentAsync(connection, id, tenantId, ct))
            return ApiResponse<bool>.FailResponse("Tracker is not installed on a vehicle.");

        var now = DateTime.UtcNow;
        await CloseActiveAssignmentAsync(connection, id, tenantId, dto?.RemovedBy, dto?.Reason, ct);

        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE Vehicles SET GpsDeviceId = NULL, UpdatedAt = @Now WHERE GpsDeviceId = @DeviceId AND TenantId = @TenantId",
            new { DeviceId = id, TenantId = tenantId, Now = now },
            cancellationToken: ct));

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDevices SET
                VehicleId = NULL,
                DriverId = NULL,
                InstallationDate = NULL,
                InstalledBy = NULL,
                InstallationNotes = NULL,
                CurrentStatus = 'Available',
                UpdatedAt = @Now
            WHERE Id = @Id AND IsDeleted = 0
            """,
            new { Id = id, Now = now },
            cancellationToken: ct));

        return rows == 0
            ? ApiResponse<bool>.FailResponse("Tracker not found.")
            : ApiResponse<bool>.SuccessResponse(true, "Tracker returned to inventory.");
    }

    private async Task<ApiResponse<bool>> AssignToVehicleAsync(
        System.Data.IDbConnection connection,
        int id,
        InstallTrackerDto dto,
        int tenantId,
        bool supportsEngineCutoff,
        string? reason,
        CancellationToken ct)
    {
        var vehicleError = await ValidateVehicleAsync(connection, dto.VehicleId, tenantId, ct);
        if (vehicleError is not null)
            return ApiResponse<bool>.FailResponse(vehicleError);

        if (dto.DriverId.HasValue)
        {
            var driverError = await ValidateDriverAsync(connection, dto.DriverId.Value, tenantId, ct);
            if (driverError is not null)
                return ApiResponse<bool>.FailResponse(driverError);
        }

        var targetHasTracker = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsDeviceAssignments
                WHERE VehicleId = @VehicleId AND IsActive = 1 AND GpsDeviceId <> @DeviceId AND TenantId = @TenantId
            ) THEN 1 ELSE 0 END
            """,
            new { dto.VehicleId, DeviceId = id, TenantId = tenantId },
            cancellationToken: ct));

        if (targetHasTracker)
            return ApiResponse<bool>.FailResponse("Selected vehicle already has an active tracker. Remove it first.");

        var installationDate = dto.InstallationDate ?? DateTime.UtcNow;
        var relayOutput = supportsEngineCutoff ? dto.RelayOutput : null;

        if (supportsEngineCutoff && string.IsNullOrWhiteSpace(relayOutput))
            return ApiResponse<bool>.FailResponse("Relay output is required when engine immobilizer is enabled.");

        var now = DateTime.UtcNow;

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDevices SET VehicleId = NULL, UpdatedAt = @Now
            WHERE VehicleId = @VehicleId AND Id <> @DeviceId AND IsDeleted = 0
              AND (TenantId = @TenantId OR TenantId IS NULL)
            """,
            new { dto.VehicleId, DeviceId = id, TenantId = tenantId, Now = now },
            cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE Vehicles SET GpsDeviceId = NULL, UpdatedAt = @Now WHERE GpsDeviceId = @DeviceId AND TenantId = @TenantId",
            new { DeviceId = id, TenantId = tenantId, Now = now },
            cancellationToken: ct));

        await CloseActiveAssignmentAsync(connection, id, tenantId, dto.InstalledBy, reason, ct);

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDevices SET
                VehicleId = @VehicleId,
                DriverId = @DriverId,
                InstallationDate = @InstallationDate,
                InstalledBy = @InstalledBy,
                InstallationNotes = @InstallationNotes,
                RelayOutput = @RelayOutput,
                CurrentStatus = 'Installed',
                TenantId = COALESCE(TenantId, @TenantId),
                UpdatedAt = @Now
            WHERE Id = @Id AND IsDeleted = 0
            """,
            new
            {
                Id = id,
                dto.VehicleId,
                dto.DriverId,
                InstallationDate = installationDate,
                dto.InstalledBy,
                dto.InstallationNotes,
                RelayOutput = relayOutput,
                TenantId = tenantId,
                Now = now
            },
            cancellationToken: ct));

        if (rows == 0)
            return ApiResponse<bool>.FailResponse("Tracker not found.");

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO GpsDeviceAssignments (
                TenantId, GpsDeviceId, VehicleId, DriverId, InstalledDate, InstalledBy,
                InstallationNotes, RelayOutput, Reason, IsActive, CreatedAt)
            VALUES (
                @TenantId, @DeviceId, @VehicleId, @DriverId, @InstallationDate, @InstalledBy,
                @InstallationNotes, @RelayOutput, @Reason, 1, @Now)
            """,
            new
            {
                TenantId = tenantId,
                DeviceId = id,
                dto.VehicleId,
                dto.DriverId,
                InstallationDate = installationDate,
                dto.InstalledBy,
                dto.InstallationNotes,
                RelayOutput = relayOutput,
                Reason = reason,
                Now = now
            },
            cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE Vehicles SET GpsDeviceId = @DeviceId, UpdatedAt = @Now WHERE Id = @VehicleId AND TenantId = @TenantId",
            new { DeviceId = id, dto.VehicleId, TenantId = tenantId, Now = now },
            cancellationToken: ct));

        return ApiResponse<bool>.SuccessResponse(true, "Tracker installed on vehicle.");
    }

    private static async Task<bool> HasActiveAssignmentAsync(
        System.Data.IDbConnection connection, int deviceId, int tenantId, CancellationToken ct)
    {
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM GpsDeviceAssignments
                WHERE GpsDeviceId = @DeviceId AND TenantId = @TenantId AND IsActive = 1
            ) THEN 1 ELSE 0 END
            """,
            new { DeviceId = deviceId, TenantId = tenantId },
            cancellationToken: ct));
    }

    private static async Task CloseActiveAssignmentAsync(
        System.Data.IDbConnection connection,
        int deviceId,
        int tenantId,
        string? removedBy,
        string? reason,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE GpsDeviceAssignments SET
                IsActive = 0,
                RemovedDate = GETUTCDATE(),
                RemovedBy = @RemovedBy,
                Reason = COALESCE(@Reason, Reason),
                UpdatedAt = GETUTCDATE()
            WHERE GpsDeviceId = @DeviceId AND TenantId = @TenantId AND IsActive = 1
            """,
            new { DeviceId = deviceId, TenantId = tenantId, RemovedBy = removedBy, Reason = reason },
            cancellationToken: ct));
    }

    private static object BuildInsertParams(
        RegisterTrackerDto dto, TrackerModelRecord model, int traccarDeviceId, int? tenantId, string? createdBy)
    {
        var installing = dto.VehicleId.HasValue;
        return new
    {
        TenantId = tenantId,
        VehicleId = installing ? dto.VehicleId : null,
        DriverId = installing ? dto.DriverId : null,
        dto.UniqueId,
        dto.Name,
        Category = dto.Category.ToLowerInvariant(),
        dto.Phone,
        dto.Contact,
        SosNumber = string.IsNullOrWhiteSpace(dto.SosNumber) ? null : dto.SosNumber.Trim(),
        dto.Disabled,
        Protocol = model.Protocol,
        Model = FormatModelLabel(model),
        Vendor = model.BrandName,
        TrackerModelKey = model.CatalogKey,
        TrackerModelId = model.Id,
        dto.SupportsEngineCutoff,
        SupportsRelay = dto.SupportsEngineCutoff,
        RelayOutput = dto.SupportsEngineCutoff ? dto.RelayOutput : null,
        RelayPurpose = dto.SupportsEngineCutoff ? (dto.RelayPurpose ?? "EngineImmobilizer") : null,
        dto.SerialNumber,
        InstallationDate = installing ? dto.InstallationDate : null,
        InstalledBy = installing ? dto.InstalledBy : null,
        InstallationNotes = installing ? dto.InstallationNotes : null,
        dto.CountryCode,
        dto.SIMProvider,
        dto.SIMPackage,
        dto.MonthlySIMCost,
        WarrantyStart = ToSqlDate(dto.WarrantyStart),
        WarrantyEnd = ToSqlDate(dto.WarrantyEnd),
        PurchaseDate = ToSqlDate(dto.PurchaseDate),
        dto.PurchasePrice,
        CurrentStatus = dto.CurrentStatus ?? (installing ? "Installed" : "Available"),
        TraccarDeviceId = traccarDeviceId,
        CreatedBy = createdBy
    };
    }

    private static async Task<TrackerModelRecord?> ResolveModelAsync(
        System.Data.IDbConnection connection, int modelId, string? catalogKey, CancellationToken ct)
    {
        if (modelId > 0)
        {
            return await connection.QueryFirstOrDefaultAsync<TrackerModelRecord>(new CommandDefinition(
                TrackerCatalogSql.ModelById,
                new { Id = modelId },
                cancellationToken: ct));
        }

        if (!string.IsNullOrWhiteSpace(catalogKey))
        {
            return await connection.QueryFirstOrDefaultAsync<TrackerModelRecord>(new CommandDefinition(
                TrackerCatalogSql.ModelByCatalogKey,
                new { CatalogKey = catalogKey },
                cancellationToken: ct));
        }

        return null;
    }

    private static string FormatModelLabel(TrackerModelRecord model)
        => $"{model.BrandName} {model.Name}";

    private static DateTime? ToSqlDate(DateOnly? value)
        => value?.ToDateTime(TimeOnly.MinValue);

    private static async Task<bool> DeviceBelongsToTenantAsync(
        System.Data.IDbConnection connection, int id, int tenantId, CancellationToken ct)
    {
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            TrackerTenantSql.DeviceExistsForTenant,
            new { Id = id, TenantId = tenantId },
            cancellationToken: ct));
    }

    private async Task RevertTraccarAsync(TraccarDevice? snapshot, CancellationToken ct)
    {
        if (snapshot is null) return;

        await traccar.UpdateDeviceAsync(new TraccarUpdateDevicePayload(
            snapshot.Id,
            snapshot.Name,
            snapshot.UniqueId,
            snapshot.Category,
            snapshot.Phone,
            snapshot.Model,
            snapshot.Contact,
            snapshot.Disabled), ct);
    }

    private static async Task<string?> ValidateVehicleAsync(
        System.Data.IDbConnection connection, int vehicleId, int tenantId, CancellationToken ct)
    {
        var status = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Status FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = vehicleId, TenantId = tenantId }, cancellationToken: ct));

        if (status is null)
            return "Vehicle not found.";

        if (status == (int)VehicleStatus.Draft)
            return "Cannot link a tracker to a draft vehicle. Complete the vehicle first.";

        return null;
    }

    private static async Task<string?> ValidateDriverAsync(
        System.Data.IDbConnection connection, int driverId, int tenantId, CancellationToken ct)
    {
        var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM Drivers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
            new { Id = driverId, TenantId = tenantId }, cancellationToken: ct));

        return exists ? null : "Driver not found.";
    }

    private static async Task<(string? Name, string? Plate)> GetVehicleInfoAsync(
        System.Data.IDbConnection connection, int? vehicleId, CancellationToken ct)
    {
        if (!vehicleId.HasValue) return (null, null);

        return await connection.QueryFirstOrDefaultAsync<(string Name, string Plate)>(new CommandDefinition(
            @"SELECT Name, RegistrationNumber AS Plate FROM Vehicles
              WHERE Id = @Id AND IsDeleted = 0 AND Status <> 5",
            new { Id = vehicleId.Value }, cancellationToken: ct));
    }
}
