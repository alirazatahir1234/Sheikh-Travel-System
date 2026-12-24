using Dapper;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Infrastructure.Persistence;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Drivers;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Vehicles;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Application.Features.Vehicles.Queries;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class VehicleRepository(IDbConnectionFactory dbFactory) : IVehicleRepository
{
    public async Task<(IReadOnlyList<VehicleListItemDto> Items, int TotalCount)> GetPagedAsync(
        int tenantId, int page, int pageSize, bool includeDrafts, DataScopeResult? scope,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var offset = (page - 1) * pageSize;

        var clauses = new List<string> { "v.IsDeleted = 0", "v.TenantId = @TenantId" };
        if (!includeDrafts)
            clauses.Add("v.Status <> 5");

        var parameters = new DynamicParameters(new
        {
            Offset = offset,
            PageSize = pageSize,
            TenantId = tenantId
        });

        if (scope is not null)
            DataScopeSqlBuilder.ApplyVehicleScope(parameters, scope, "v", clauses);

        var whereClause = string.Join(" AND ", clauses);

        var vehicles = (await connection.QueryAsync<VehicleListItemDto>(
            new CommandDefinition(
                $@"SELECT {VehicleSql.ListSelect}
                  {VehicleSql.ListFrom}
                  WHERE {whereClause}
                  ORDER BY v.CreatedAt DESC
                  OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY",
                parameters,
                cancellationToken: cancellationToken))).ToList();

        for (var i = 0; i < vehicles.Count; i++)
        {
            var v = vehicles[i];
            vehicles[i] = v with
            {
                CreatedAt = GpsUtcDateTime.AsUtc(v.CreatedAt),
                GpsLastSeenAt = GpsUtcDateTime.AsUtc(v.GpsLastSeenAt),
                LocationLastUpdate = GpsUtcDateTime.AsUtc(v.LocationLastUpdate),
            };
        }

        var totalCount = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                $@"SELECT COUNT(*) FROM Vehicles v WHERE {whereClause}",
                parameters,
                cancellationToken: cancellationToken));

        return (vehicles, totalCount);
    }

    public async Task<(IReadOnlyList<AdminCrossTenantVehicleDto> Items, int TotalCount)> GetCrossTenantPagedAsync(
        int? companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var offset = Math.Max(0, (page - 1) * pageSize);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var clauses = new List<string> { "v.IsDeleted = 0", "v.Status <> 5" };
        var parameters = new DynamicParameters(new
        {
            Offset = offset,
            PageSize = pageSize,
        });

        if (companyId is int cid and > 0)
        {
            clauses.Add("v.TenantId = @CompanyId");
            parameters.Add("CompanyId", cid);
        }

        var whereClause = string.Join(" AND ", clauses);

        var items = (await connection.QueryAsync<AdminCrossTenantVehicleDto>(
            new CommandDefinition(
                $"""
                SELECT
                    v.Id,
                    v.TenantId AS CompanyId,
                    COALESCE(t.Name, N'Tenant ' + CAST(v.TenantId AS nvarchar(20))) AS CompanyName,
                    v.Name,
                    v.RegistrationNumber,
                    v.Make,
                    v.Model,
                    v.VehicleType,
                    v.Status,
                    d.FullName AS DriverName,
                    activeAssign.DriverId AS DriverId,
                    CASE
                        WHEN (gd.LastSeenAt IS NOT NULL AND gd.LastSeenAt > DATEADD(minute, -30, GETUTCDATE()))
                          OR (vcl.LastUpdate IS NOT NULL AND vcl.LastUpdate > DATEADD(minute, -30, GETUTCDATE()))
                        THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT)
                    END AS GpsOnline,
                    CASE WHEN v.GpsDeviceId IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS HasGpsDevice,
                    gd.LastSeenAt AS GpsLastSeenAt,
                    vcl.Latitude AS LocationLatitude,
                    vcl.Longitude AS LocationLongitude,
                    v.CreatedAt,
                    vcl.LastUpdate AS LocationLastUpdate,
                    ISNULL(vcl.Speed, 0) AS LocationSpeed,
                    COALESCE(vcl.Ignition, gd.LastIgnition) AS EngineIgnition,
                    vcl.Heading,
                    vcl.BatteryLevel,
                    vcl.GsmSignal,
                    vcl.Address,
                    vcl.AlarmType,
                    ISNULL(vcl.IsGpsValid, CAST(1 AS BIT)) AS IsGpsValid,
                    vcl.GpsQualityCode
                FROM Vehicles v
                LEFT JOIN Tenants t ON t.Id = v.TenantId
                OUTER APPLY (
                    SELECT TOP 1 ah.DriverId
                    FROM AssignmentHistory ah
                    WHERE ah.VehicleId = v.Id AND ah.IsDeleted = 0 AND ah.Status = N'Active'
                    ORDER BY ah.StartAt DESC
                ) activeAssign
                LEFT JOIN Drivers d ON d.Id = activeAssign.DriverId AND d.IsDeleted = 0
                LEFT JOIN GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
                LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                WHERE {whereClause}
                ORDER BY t.Name, v.Name
                OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
                """,
                parameters,
                cancellationToken: cancellationToken))).ToList();

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            items[i] = item with
            {
                GpsLastSeenAt = GpsUtcDateTime.AsUtc(item.GpsLastSeenAt),
                LocationLastUpdate = GpsUtcDateTime.AsUtc(item.LocationLastUpdate),
                CreatedAt = GpsUtcDateTime.AsUtc(item.CreatedAt),
            };
        }

        var totalCount = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                $@"SELECT COUNT(*) FROM Vehicles v WHERE {whereClause}",
                parameters,
                cancellationToken: cancellationToken));

        return (items, totalCount);
    }

    public async Task<VehicleDto?> GetByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // Map into mutable VehicleDetailRow first — VehicleDto positional record fails Dapper
        // materialization when DetailColumns order/nullability diverge from the ctor signature.
        var row = await connection.QuerySingleOrDefaultAsync<VehicleDetailRow>(
            new CommandDefinition(
                $@"SELECT {VehicleSql.DetailColumns}
                  {VehicleSql.DetailFrom}
                  WHERE v.Id = @Id AND v.TenantId = @TenantId AND v.IsDeleted = 0",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));
        return row is null ? null : VehicleDetailMapper.ToDto(row);
    }

    public async Task<int?> GetTenantIdAsync(int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<int?>(
            new CommandDefinition(
                "SELECT TenantId FROM Vehicles WHERE Id = @Id AND IsDeleted = 0",
                new { Id = id },
                cancellationToken: cancellationToken));
    }

    public async Task EnsureExistsAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var exists = await ExistsOn(connection, id, tenantId, cancellationToken);
        if (!exists)
            throw new NotFoundException("Vehicle", id);
    }

    public async Task<bool> RegistrationExistsAsync(
        int tenantId, string registrationNumber, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(registrationNumber))
            return false;

        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM Vehicles
                WHERE RegistrationNumber = @Reg AND IsDeleted = 0 AND TenantId = @TenantId
            ) THEN 1 ELSE 0 END
            """,
            new { Reg = registrationNumber.Trim(), TenantId = tenantId },
            cancellationToken: cancellationToken));
    }

    public async Task<int> CreateAsync(
        int tenantId, CreateVehicleDto dto, bool saveAsDraft, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var registration = string.IsNullOrWhiteSpace(dto.RegistrationNumber)
            ? $"DRAFT-{tenantId}-{DateTime.UtcNow.Ticks}"
            : dto.RegistrationNumber.Trim();

        if (!saveAsDraft || !registration.StartsWith("DRAFT-", StringComparison.Ordinal))
        {
            if (await RegistrationExistsAsync(tenantId, registration, cancellationToken))
                throw new ConflictException($"Vehicle with registration '{registration}' already exists.");
        }

        // Licensed units cap vehicles; the lock is held until this method returns.
        await using var capacity = await SubscriptionLimitGuard.AcquireAsync(
            connection, tenantId, SheikhTravelSystem.Application.Features.Subscriptions.Rules.EntitlementResolver.LimitVehicles, cancellationToken);

        var status = saveAsDraft ? VehicleStatus.Draft : VehicleStatus.Available;
        var name = string.IsNullOrWhiteSpace(dto.Name) ? "Draft Vehicle" : dto.Name.Trim();
        var seating = dto.SeatingCapacity > 0 ? dto.SeatingCapacity : 1;
        var fuelAverage = dto.FuelAverage > 0 ? dto.FuelAverage : 1m;

        try
        {
            return await connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    @"INSERT INTO Vehicles (TenantId, Name, RegistrationNumber, VehicleCode, VIN, Make, Model, Year,
                      Color, VehicleType, SeatingCapacity, FuelAverage, FuelType, EngineNo, ChassisNo,
                      CurrentMileage, InsuranceExpiryDate, PurchaseDate, PurchasePrice, PurchaseCurrencyCode, BranchId, DepartmentId,
                      Status, CreatedAt, IsDeleted)
                      VALUES (@TenantId, @Name, @RegistrationNumber, @VehicleCode, @VIN, @Make, @Model, @Year,
                      @Color, @VehicleType, @SeatingCapacity, @FuelAverage, @FuelType, @EngineNo, @ChassisNo,
                      @CurrentMileage, @InsuranceExpiryDate, @PurchaseDate, @PurchasePrice, @PurchaseCurrencyCode, @BranchId, @DepartmentId,
                      @Status, @CreatedAt, 0);
                      SELECT SCOPE_IDENTITY();",
                    new
                    {
                        TenantId = tenantId,
                        Name = name,
                        RegistrationNumber = registration,
                        dto.VehicleCode, dto.VIN, dto.Make, dto.Model, dto.Year,
                        dto.Color, dto.VehicleType,
                        SeatingCapacity = seating,
                        FuelAverage = fuelAverage,
                        FuelType = (int)dto.FuelType, dto.EngineNo, dto.ChassisNo,
                        dto.CurrentMileage, dto.InsuranceExpiryDate, dto.PurchaseDate, dto.PurchasePrice,
                        PurchaseCurrencyCode = NormalizeCurrencyCode(dto.PurchaseCurrencyCode),
                        dto.BranchId, dto.DepartmentId,
                        Status = (int)status,
                        CreatedAt = DateTime.UtcNow
                    },
                    cancellationToken: cancellationToken));
        }
        catch (SqlException ex) when (IsRegistrationUniqueViolation(ex.Number, ex.Message))
        {
            throw new ConflictException($"Vehicle with registration '{registration}' already exists.");
        }
    }

    public async Task PersistVehicleAsync(
        int id,
        int currentTenantId,
        int targetTenantId,
        UpdateVehicleDto dto,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var exists = await ExistsOn(connection, id, currentTenantId, cancellationToken);
        if (!exists)
            throw new NotFoundException("Vehicle", id);

        var registration = string.IsNullOrWhiteSpace(dto.RegistrationNumber)
            ? null
            : dto.RegistrationNumber.Trim();

        if (!string.IsNullOrWhiteSpace(registration))
        {
            var regConflict = await connection.ExecuteScalarAsync<bool>(
                new CommandDefinition(
                    @"SELECT CASE WHEN EXISTS(
                        SELECT 1 FROM Vehicles
                        WHERE RegistrationNumber = @Reg AND Id != @Id AND TenantId = @TenantId AND IsDeleted = 0
                      ) THEN 1 ELSE 0 END",
                    new { Reg = registration, Id = id, TenantId = targetTenantId },
                    cancellationToken: cancellationToken));

            if (regConflict)
                throw new ConflictException($"Registration '{registration}' is already in use.");
        }

        if (!string.IsNullOrWhiteSpace(dto.EngineNo))
        {
            var engineDup = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                @"SELECT CASE WHEN EXISTS(
                    SELECT 1 FROM Vehicles
                    WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id != @Id
                      AND EngineNo IS NOT NULL AND LOWER(LTRIM(RTRIM(EngineNo))) = LOWER(LTRIM(RTRIM(@EngineNo)))
                  ) THEN 1 ELSE 0 END",
                new { Id = id, TenantId = targetTenantId, EngineNo = dto.EngineNo },
                cancellationToken: cancellationToken));
            if (engineDup)
                throw new ConflictException("Vehicle already registered with this engine number.");
        }

        if (!string.IsNullOrWhiteSpace(dto.ChassisNo))
        {
            var chassisDup = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                @"SELECT CASE WHEN EXISTS(
                    SELECT 1 FROM Vehicles
                    WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id != @Id
                      AND ChassisNo IS NOT NULL AND LOWER(LTRIM(RTRIM(ChassisNo))) = LOWER(LTRIM(RTRIM(@ChassisNo)))
                  ) THEN 1 ELSE 0 END",
                new { Id = id, TenantId = targetTenantId, ChassisNo = dto.ChassisNo },
                cancellationToken: cancellationToken));
            if (chassisDup)
                throw new ConflictException("Vehicle already registered with this chassis number.");
        }

        var companyChanged = currentTenantId != targetTenantId;

        // The vehicle and everything that follows it change company together or not at all.
        DriverAssignmentOps.OpenConnection(connection);
        using var transaction = connection.BeginTransaction();
        int rows;
        try
        {
            rows = await connection.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE Vehicles SET Name = @Name,
                      RegistrationNumber = COALESCE(@RegistrationNumber, RegistrationNumber),
                      VehicleCode = @VehicleCode, VIN = @VIN, Make = @Make, Model = @Model, Year = @Year,
                      Color = @Color, VehicleType = @VehicleType,
                      SeatingCapacity = @SeatingCapacity, FuelAverage = @FuelAverage, FuelType = @FuelType,
                      EngineNo = @EngineNo, ChassisNo = @ChassisNo,
                      CurrentMileage = @CurrentMileage, InsuranceExpiryDate = @InsuranceExpiryDate,
                      PurchaseDate = @PurchaseDate, PurchasePrice = @PurchasePrice,
                      PurchaseCurrencyCode = @PurchaseCurrencyCode,
                      BranchId = @BranchId, DepartmentId = @DepartmentId, Status = @Status,
                      TenantId = @TargetTenantId,
                      UpdatedAt = @UpdatedAt
                      WHERE Id = @Id AND TenantId = @CurrentTenantId AND IsDeleted = 0",
                    new
                    {
                        dto.Name,
                        RegistrationNumber = registration,
                        dto.VehicleCode, dto.VIN, dto.Make, dto.Model, dto.Year,
                        dto.Color, dto.VehicleType, dto.SeatingCapacity, dto.FuelAverage,
                        FuelType = (int)dto.FuelType, dto.EngineNo, dto.ChassisNo,
                        dto.CurrentMileage, dto.InsuranceExpiryDate, dto.PurchaseDate, dto.PurchasePrice,
                        PurchaseCurrencyCode = string.IsNullOrWhiteSpace(dto.PurchaseCurrencyCode)
                            ? null
                            : dto.PurchaseCurrencyCode.Trim().ToUpperInvariant(),
                        dto.BranchId, dto.DepartmentId, Status = (int)dto.Status,
                        UpdatedAt = DateTime.UtcNow, Id = id,
                        CurrentTenantId = currentTenantId,
                        TargetTenantId = targetTenantId
                    },
                    transaction: transaction,
                    cancellationToken: cancellationToken));
        }
        catch (SqlException ex) when (IsRegistrationUniqueViolation(ex.Number, ex.Message))
        {
            throw new ConflictException($"Registration '{dto.RegistrationNumber}' is already in use.");
        }

        if (rows == 0)
            throw new NotFoundException("Vehicle", id);

        if (!companyChanged)
        {
            transaction.Commit();
            return;
        }

        // End cross-company driver assignments — drivers stay with the previous tenant.
        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE AssignmentHistory
              SET Status = N'Completed', EndAt = @Now, ModifiedAt = @Now, ModifiedBy = N'System'
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId
                AND IsDeleted = 0 AND Status IN (N'Active', N'Scheduled')",
            new { Id = id, CurrentTenantId = currentTenantId, Now = DateTime.UtcNow },
            transaction: transaction,
            cancellationToken: cancellationToken));

        // Keep vehicle-scoped rows readable under the new company.
        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE VehicleDocuments SET TenantId = @TargetTenantId, UpdatedAt = @Now
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId",
            new { Id = id, CurrentTenantId = currentTenantId, TargetTenantId = targetTenantId, Now = DateTime.UtcNow },
            transaction: transaction,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE FuelLogs SET TenantId = @TargetTenantId, UpdatedAt = @Now
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId",
            new { Id = id, CurrentTenantId = currentTenantId, TargetTenantId = targetTenantId, Now = DateTime.UtcNow },
            transaction: transaction,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE Maintenance SET TenantId = @TargetTenantId, UpdatedAt = @Now
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId",
            new { Id = id, CurrentTenantId = currentTenantId, TargetTenantId = targetTenantId, Now = DateTime.UtcNow },
            transaction: transaction,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE GpsDevices SET TenantId = @TargetTenantId, UpdatedAt = @Now
              WHERE VehicleId = @Id AND (TenantId = @CurrentTenantId OR TenantId IS NULL) AND IsDeleted = 0",
            new { Id = id, CurrentTenantId = currentTenantId, TargetTenantId = targetTenantId, Now = DateTime.UtcNow },
            transaction: transaction,
            cancellationToken: cancellationToken));

        // The fuel sensor and its history follow the vehicle too. A sensor left behind keeps the vehicle's only active
        // slot (IX_FuelSensors_Vehicle_Active), so the new company could not register its own.
        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE FuelSensors SET TenantId = @TargetTenantId, UpdatedAt = @Now
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId;
              UPDATE FuelReadings SET TenantId = @TargetTenantId
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId;
              UPDATE FuelRefillEvents SET TenantId = @TargetTenantId
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId;
              UPDATE FuelTheftAlerts SET TenantId = @TargetTenantId
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId;
              UPDATE FuelConsumptionRecords SET TenantId = @TargetTenantId
              WHERE VehicleId = @Id AND TenantId = @CurrentTenantId;",
            new { Id = id, CurrentTenantId = currentTenantId, TargetTenantId = targetTenantId, Now = DateTime.UtcNow },
            transaction: transaction,
            cancellationToken: cancellationToken));

        transaction.Commit();
    }

    public async Task<IReadOnlyList<string>> SoftDeleteAsync(
        int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var exists = await ExistsOn(connection, id, tenantId, cancellationToken);
        if (!exists)
            throw new NotFoundException("Vehicle", id);

        var fileUrls = (await connection.QueryAsync<string>(
            new CommandDefinition(
                @"SELECT FileUrl FROM VehicleDocuments
                  WHERE VehicleId = @Id AND TenantId = @TenantId
                    AND IsDeleted = 0 AND FileUrl IS NOT NULL AND FileUrl <> ''",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken))).ToList();

        DriverAssignmentOps.OpenConnection(connection);
        using var transaction = connection.BeginTransaction();

        await DriverAssignmentOps.CloseOpenAssignmentsForVehicleAsync(
            connection, tenantId, id, "Vehicle deleted", transaction, cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE VehicleDocuments SET IsDeleted = 1, UpdatedAt = @UpdatedAt WHERE VehicleId = @Id AND TenantId = @TenantId",
                new { UpdatedAt = DateTime.UtcNow, Id = id, TenantId = tenantId },
                transaction: transaction,
                cancellationToken: cancellationToken));

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Vehicles SET IsDeleted = 1, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId",
                new { UpdatedAt = DateTime.UtcNow, Id = id, TenantId = tenantId },
                transaction: transaction,
                cancellationToken: cancellationToken));

        transaction.Commit();
        return fileUrls;
    }

    public async Task<VehicleStatus> ToggleStatusAsync(
        int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var currentStatus = await connection.QuerySingleOrDefaultAsync<int?>(
            new CommandDefinition(
                "SELECT Status FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (currentStatus == null)
            throw new NotFoundException("Vehicle", id);

        var newStatus = (VehicleStatus)currentStatus == VehicleStatus.Available
            ? VehicleStatus.Retired
            : VehicleStatus.Available;

        DriverAssignmentOps.OpenConnection(connection);
        using var transaction = connection.BeginTransaction();

        if (newStatus == VehicleStatus.Retired)
            await DriverAssignmentOps.CloseOpenAssignmentsForVehicleAsync(
                connection, tenantId, id, "Vehicle retired", transaction, cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Vehicles SET Status = @Status, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId",
                new { Id = id, Status = (int)newStatus, UpdatedAt = DateTime.UtcNow, TenantId = tenantId },
                transaction: transaction,
                cancellationToken: cancellationToken));

        transaction.Commit();
        return newStatus;
    }

    public async Task ChangeStatusAsync(
        int id, int tenantId, VehicleStatus status, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var exists = await ExistsOn(connection, id, tenantId, cancellationToken);
        if (!exists)
            throw new NotFoundException("Vehicle", id);

        DriverAssignmentOps.OpenConnection(connection);
        using var transaction = connection.BeginTransaction();

        if (status == VehicleStatus.Retired)
            await DriverAssignmentOps.CloseOpenAssignmentsForVehicleAsync(
                connection, tenantId, id, "Vehicle retired", transaction, cancellationToken);

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Vehicles SET Status = @Status, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId",
                new { Status = (int)status, UpdatedAt = DateTime.UtcNow, Id = id, TenantId = tenantId },
                transaction: transaction,
                cancellationToken: cancellationToken));

        transaction.Commit();
    }

    public async Task<int> AssignDriverAsync(
        int vehicleId, int tenantId, AssignVehicleDriverRequest body, string createdBy,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var vehicleExists = await ExistsOn(connection, vehicleId, tenantId, cancellationToken);
        if (!vehicleExists)
            throw new NotFoundException("Vehicle", vehicleId);

        var driverExists = await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                "SELECT CASE WHEN EXISTS(SELECT 1 FROM Drivers WHERE Id = @DriverId AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
                new { body.DriverId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (!driverExists)
            throw new NotFoundException("Driver", body.DriverId);

        var driverRow = await connection.QuerySingleAsync<(bool IsActive, int Status, string VerificationStatus, DateTime LicenseExpiry)>(
            new CommandDefinition(
                "SELECT IsActive, Status, VerificationStatus, LicenseExpiryDate FROM Drivers WHERE Id = @DriverId AND TenantId = @TenantId AND IsDeleted = 0",
                new { body.DriverId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        DriverAssignmentGuard.EnsureAssignableForVehicleTrip(
            driverRow.IsActive,
            (DriverStatus)driverRow.Status,
            driverRow.VerificationStatus,
            driverRow.LicenseExpiry);

        await DriverAssignmentOps.EnsureDriverNotOnActiveTripAsync(
            connection, tenantId, body.DriverId, cancellationToken);

        await DriverAssignmentOps.CompleteActiveAssignmentsAsync(
            connection, tenantId, body.DriverId, vehicleId, transaction: null, cancellationToken);

        if (body.BookingId is int bookingId)
        {
            var bookingStatus = await connection.ExecuteScalarAsync<int?>(
                new CommandDefinition(
                    "SELECT Status FROM Bookings WHERE Id = @BookingId AND TenantId = @TenantId AND IsDeleted = 0",
                    new { BookingId = bookingId, TenantId = tenantId },
                    cancellationToken: cancellationToken));

            if (bookingStatus is null)
                throw new NotFoundException("Booking", bookingId);

            if (bookingStatus != (int)BookingStatus.Pending && bookingStatus != (int)BookingStatus.Confirmed)
                throw new ConflictException("Can only assign driver to pending or confirmed bookings.");

            await connection.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE Bookings SET DriverId = @DriverId, VehicleId = @VehicleId, UpdatedAt = @UpdatedAt
                      WHERE Id = @BookingId AND TenantId = @TenantId",
                    new { body.DriverId, VehicleId = vehicleId, BookingId = bookingId, UpdatedAt = DateTime.UtcNow, TenantId = tenantId },
                    cancellationToken: cancellationToken));
        }

        var assignmentType = string.IsNullOrWhiteSpace(body.AssignmentType) ? "Trip" : body.AssignmentType.Trim();

        var assignmentId = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                @"INSERT INTO AssignmentHistory (TenantId, VehicleId, DriverId, BookingId, AssignmentType,
                  Status, StartAt, CreatedAt, CreatedBy, IsDeleted)
                  VALUES (@TenantId, @VehicleId, @DriverId, @BookingId, @AssignmentType,
                  'Active', @StartAt, @CreatedAt, @CreatedBy, 0);
                  SELECT SCOPE_IDENTITY();",
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    body.DriverId,
                    body.BookingId,
                    AssignmentType = assignmentType,
                    StartAt = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = createdBy
                },
                cancellationToken: cancellationToken));

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Vehicles SET Status = @Status, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId AND Status = @Available",
                new
                {
                    Status = (int)VehicleStatus.OnTrip,
                    UpdatedAt = DateTime.UtcNow,
                    Id = vehicleId,
                    TenantId = tenantId,
                    Available = (int)VehicleStatus.Available
                },
                cancellationToken: cancellationToken));

        return assignmentId;
    }

    public async Task AssignGpsAsync(
        int vehicleId, int tenantId, int gpsDeviceId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var vehicleExists = await ExistsOn(connection, vehicleId, tenantId, cancellationToken);
        if (!vehicleExists)
            throw new NotFoundException("Vehicle", vehicleId);

        var deviceExists = await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                """
                SELECT CASE WHEN EXISTS(
                    SELECT 1 FROM GpsDevices
                    WHERE Id = @DeviceId AND IsDeleted = 0
                      AND (TenantId = @TenantId OR TenantId IS NULL)
                ) THEN 1 ELSE 0 END
                """,
                new { DeviceId = gpsDeviceId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (!deviceExists)
            throw new NotFoundException("GpsDevice", gpsDeviceId);

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE GpsDevices SET VehicleId = NULL, UpdatedAt = @UpdatedAt WHERE VehicleId = @VehicleId AND Id <> @DeviceId AND (TenantId = @TenantId OR TenantId IS NULL)",
                new { VehicleId = vehicleId, DeviceId = gpsDeviceId, UpdatedAt = DateTime.UtcNow, TenantId = tenantId },
                cancellationToken: cancellationToken));

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Vehicles SET GpsDeviceId = @DeviceId, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId",
                new { DeviceId = gpsDeviceId, UpdatedAt = DateTime.UtcNow, Id = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE GpsDevices SET VehicleId = @VehicleId, TenantId = @TenantId, UpdatedAt = @UpdatedAt WHERE Id = @DeviceId",
                new { VehicleId = vehicleId, DeviceId = gpsDeviceId, UpdatedAt = DateTime.UtcNow, TenantId = tenantId },
                cancellationToken: cancellationToken));
    }

    public async Task PublishAsync(int id, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var row = await connection.QuerySingleOrDefaultAsync<(string Name, string RegistrationNumber, int SeatingCapacity, decimal FuelAverage, int Status, string? EngineNo, string? ChassisNo)>(
            new CommandDefinition(
                @"SELECT Name, RegistrationNumber, SeatingCapacity, FuelAverage, Status, EngineNo, ChassisNo
                  FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (row.Name is null)
            throw new NotFoundException("Vehicle", id);

        if (string.IsNullOrWhiteSpace(row.Name))
            throw new ConflictException("Vehicle name is required before publishing.");
        if (string.IsNullOrWhiteSpace(row.RegistrationNumber) || row.RegistrationNumber.StartsWith("DRAFT-", StringComparison.Ordinal))
            throw new ConflictException("A valid license plate is required before publishing.");
        if (row.SeatingCapacity <= 0)
            throw new ConflictException("Seating capacity is required before publishing.");
        if (row.FuelAverage <= 0)
            throw new ConflictException("Fuel economy is required before publishing.");

        var hasRegistrationDoc = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM VehicleDocuments
                WHERE VehicleId = @Id AND TenantId = @TenantId AND IsDeleted = 0
                  AND DocumentType = N'Registration'
                  AND NULLIF(LTRIM(RTRIM(FileUrl)), '') IS NOT NULL
              ) THEN 1 ELSE 0 END",
            new { Id = id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (!hasRegistrationDoc)
            throw new ConflictException("A registration card is required before publishing.");

        var hasVehicleImage = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                SELECT 1 FROM VehicleDocuments
                WHERE VehicleId = @Id AND TenantId = @TenantId AND IsDeleted = 0
                  AND DocumentType = N'VehicleImage'
                  AND NULLIF(LTRIM(RTRIM(FileUrl)), '') IS NOT NULL
              ) THEN 1 ELSE 0 END",
            new { Id = id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (!hasVehicleImage)
            throw new ConflictException("At least one vehicle image is required before publishing.");

        if (!string.IsNullOrWhiteSpace(row.EngineNo))
        {
            var engineDup = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                @"SELECT CASE WHEN EXISTS(
                    SELECT 1 FROM Vehicles
                    WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id <> @Id
                      AND EngineNo IS NOT NULL AND LOWER(LTRIM(RTRIM(EngineNo))) = LOWER(LTRIM(RTRIM(@EngineNo)))
                  ) THEN 1 ELSE 0 END",
                new { Id = id, TenantId = tenantId, EngineNo = row.EngineNo },
                cancellationToken: cancellationToken));
            if (engineDup)
                throw new ConflictException("Vehicle already registered with this engine number.");
        }

        if (!string.IsNullOrWhiteSpace(row.ChassisNo))
        {
            var chassisDup = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                @"SELECT CASE WHEN EXISTS(
                    SELECT 1 FROM Vehicles
                    WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id <> @Id
                      AND ChassisNo IS NOT NULL AND LOWER(LTRIM(RTRIM(ChassisNo))) = LOWER(LTRIM(RTRIM(@ChassisNo)))
                  ) THEN 1 ELSE 0 END",
                new { Id = id, TenantId = tenantId, ChassisNo = row.ChassisNo },
                cancellationToken: cancellationToken));
            if (chassisDup)
                throw new ConflictException("Vehicle already registered with this chassis number.");
        }

        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE Vehicles SET Status = @Status, UpdatedAt = @UpdatedAt WHERE Id = @Id AND TenantId = @TenantId",
                new { Status = (int)VehicleStatus.Available, UpdatedAt = DateTime.UtcNow, Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));
    }

    public async Task<(IReadOnlyList<VehicleMaintenanceDto> Items, int TotalCount)> GetMaintenancePagedAsync(
        int vehicleId, int tenantId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await EnsureExistsOn(connection, vehicleId, tenantId, cancellationToken);

        var offset = (page - 1) * pageSize;

        var records = await connection.QueryAsync<VehicleMaintenanceDto>(
            new CommandDefinition(
                @"SELECT Id, VehicleId, Description, Cost, MaintenanceDate, NextDueDate,
                  Status, ServiceProvider, CreatedAt
                  FROM Maintenance
                  WHERE IsDeleted = 0 AND VehicleId = @VehicleId
                  ORDER BY MaintenanceDate DESC
                  OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY",
                new { VehicleId = vehicleId, Offset = offset, PageSize = pageSize },
                cancellationToken: cancellationToken));

        var totalCount = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                "SELECT COUNT(*) FROM Maintenance WHERE IsDeleted = 0 AND VehicleId = @VehicleId",
                new { VehicleId = vehicleId },
                cancellationToken: cancellationToken));

        return (records.ToList(), totalCount);
    }

    public async Task<VehicleSummaryDto> GetSummaryAsync(
        int tenantId,
        DataScopeResult? scope,
        CancellationToken cancellationToken = default)
    {
        const int insuranceWindowDays = 30;
        const int gpsOnlineWindowMinutes = 30;

        using var connection = dbFactory.CreateConnection();

        // Active fleet = not Draft (5), not Retired (4) — same rule as the register KPIs.
        var clauses = new List<string> { "v.IsDeleted = 0", "v.TenantId = @TenantId", "v.Status NOT IN (4, 5)" };
        var parameters = new DynamicParameters(new
        {
            TenantId = tenantId,
            InsuranceWindowDays = insuranceWindowDays,
            GpsWindowMinutes = gpsOnlineWindowMinutes
        });

        if (scope is not null)
            DataScopeSqlBuilder.ApplyVehicleScope(parameters, scope, "v", clauses);

        var whereClause = string.Join(" AND ", clauses);

        var row = await connection.QuerySingleAsync<VehicleSummaryDto>(
            new CommandDefinition(
                $@"SELECT
                    COUNT(*) AS TotalFleet,
                    ISNULL(SUM(CASE WHEN x.Status = 2 THEN 1 ELSE 0 END), 0) AS OnTrip,
                    ISNULL(SUM(CASE WHEN x.Status = 1 THEN 1 ELSE 0 END), 0) AS Available,
                    ISNULL(SUM(CASE WHEN x.Status = 3 OR x.ServiceDue = 1 THEN 1 ELSE 0 END), 0) AS MaintenanceDue,
                    ISNULL(SUM(CASE WHEN x.HasTracker = 1 AND x.Online = 1 THEN 1 ELSE 0 END), 0) AS GpsOnline,
                    ISNULL(SUM(CASE WHEN x.HasTracker = 1 AND x.Online = 0 THEN 1 ELSE 0 END), 0) AS GpsOffline,
                    ISNULL(SUM(CASE WHEN x.HasTracker = 0 THEN 1 ELSE 0 END), 0) AS NoTracker,
                    ISNULL(SUM(CASE WHEN x.InsuranceExpiryDate < CAST(GETUTCDATE() AS DATE) THEN 1 ELSE 0 END), 0) AS InsuranceExpired,
                    ISNULL(SUM(CASE WHEN x.InsuranceExpiryDate >= CAST(GETUTCDATE() AS DATE)
                              AND x.InsuranceExpiryDate <= DATEADD(day, @InsuranceWindowDays, CAST(GETUTCDATE() AS DATE))
                         THEN 1 ELSE 0 END), 0) AS InsuranceExpiringSoon
                  FROM (
                    SELECT v.Status, v.InsuranceExpiryDate,
                        CASE WHEN gd.Id IS NOT NULL THEN 1 ELSE 0 END AS HasTracker,
                        CASE
                            WHEN (gd.LastSeenAt IS NOT NULL AND gd.LastSeenAt > DATEADD(minute, -@GpsWindowMinutes, GETUTCDATE()))
                              OR (vcl.LastUpdate IS NOT NULL AND vcl.LastUpdate > DATEADD(minute, -@GpsWindowMinutes, GETUTCDATE()))
                            THEN 1 ELSE 0
                        END AS Online,
                        CASE WHEN EXISTS (
                            SELECT 1 FROM Maintenance m
                            WHERE m.VehicleId = v.Id AND m.IsDeleted = 0 AND m.TenantId = @TenantId
                              AND ((m.NextDueDate IS NOT NULL AND m.NextDueDate < GETUTCDATE())
                                   OR m.Status IN (1, 2)
                                   OR (m.NextDueMileage IS NOT NULL AND v.CurrentMileage >= m.NextDueMileage))
                        ) THEN 1 ELSE 0 END AS ServiceDue
                    FROM Vehicles v
                    LEFT JOIN GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
                    LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                    WHERE {whereClause}
                  ) x",
                parameters,
                cancellationToken: cancellationToken));

        return row with
        {
            InsuranceWindowDays = insuranceWindowDays,
            GpsOnlineWindowMinutes = gpsOnlineWindowMinutes,
            GeneratedAtUtc = DateTime.UtcNow
        };
    }

    public async Task<VehicleFuelSummaryDto> GetFuelSummaryAsync(
        int vehicleId, int tenantId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await EnsureExistsOn(connection, vehicleId, tenantId, cancellationToken);

        var offset = (page - 1) * pageSize;

        var logs = await connection.QueryAsync<VehicleFuelDto>(
            new CommandDefinition(
                @"SELECT Id, VehicleId, DriverId, Liters, PricePerLiter, TotalCost,
                  OdometerReading, FuelType, FuelDate, Station, CreatedAt
                  FROM FuelLogs
                  WHERE IsDeleted = 0 AND VehicleId = @VehicleId AND TenantId = @TenantId
                  ORDER BY FuelDate DESC
                  OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY",
                new { VehicleId = vehicleId, TenantId = tenantId, Offset = offset, PageSize = pageSize },
                cancellationToken: cancellationToken));

        var totals = await connection.QuerySingleAsync<(decimal TotalLiters, decimal TotalCost, int TotalCount)>(
            new CommandDefinition(
                @"SELECT ISNULL(SUM(Liters), 0) AS TotalLiters,
                         ISNULL(SUM(TotalCost), 0) AS TotalCost,
                         COUNT(*) AS TotalCount
                  FROM FuelLogs
                  WHERE IsDeleted = 0 AND VehicleId = @VehicleId AND TenantId = @TenantId",
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        return new VehicleFuelSummaryDto(logs.ToList(), totals.TotalLiters, totals.TotalCost, totals.TotalCount);
    }

    public async Task<VehicleGpsSnapshot?> GetGpsSnapshotAsync(
        int vehicleId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var row = await connection.QuerySingleOrDefaultAsync<VehicleGpsSnapshot>(
            new CommandDefinition(
                @"SELECT v.GpsDeviceId,
                         gd.Name AS DeviceName, gd.UniqueId, gd.IsActive, gd.LastSeenAt, gd.LastIgnition,
                         vcl.Latitude, vcl.Longitude, vcl.Speed, vcl.LastUpdate AS PositionUpdatedAt,
                         gd.SimNumber, COALESCE(tm.Name, gd.Model, gd.Name) AS ModelName, tb.Name AS BrandName,
                         gd.InstallationDate,
                         vcl.TotalDistanceKm, vcl.BatteryLevel, vcl.GsmSignal, vcl.Address,
                         CASE
                             WHEN (gd.LastSeenAt IS NOT NULL AND gd.LastSeenAt > DATEADD(minute, -30, GETUTCDATE()))
                               OR (vcl.LastUpdate IS NOT NULL AND vcl.LastUpdate > DATEADD(minute, -30, GETUTCDATE()))
                             THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT)
                         END AS GpsOnline,
                         CAST(vcl.Heading AS DECIMAL(18, 4)) AS Heading,
                         CAST(vcl.FuelLevel AS DECIMAL(18, 4)) AS FuelLevel,
                         gd.TraccarDeviceId
                  FROM Vehicles v
                  LEFT JOIN GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
                  LEFT JOIN TrackerModels tm ON tm.Id = gd.TrackerModelId
                  LEFT JOIN TrackerBrands tb ON tb.Id = tm.TrackerBrandId
                  LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                  WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0",
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        return row;
    }

    public async Task<IReadOnlyList<VehicleDocumentDto>> GetDocumentsAsync(
        int vehicleId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return (await connection.QueryAsync<VehicleDocumentDto>(new CommandDefinition(
            @"SELECT Id, VehicleId, DocumentType, FileUrl, ExpiryDate, Notes
              FROM (
                SELECT Id, VehicleId, DocumentType, FileUrl, ExpiryDate, Notes, CreatedAt,
                  ROW_NUMBER() OVER (
                    PARTITION BY DocumentType
                    ORDER BY
                      CASE WHEN NULLIF(LTRIM(RTRIM(FileUrl)), '') IS NOT NULL THEN 0 ELSE 1 END,
                      CreatedAt DESC
                  ) AS rn
                FROM VehicleDocuments vd
                -- Scope by the owning vehicle's company (same rule as the profile image join),
                -- so documents with a stale/NULL TenantId still show in the edit wizard.
                WHERE vd.VehicleId = @VehicleId AND vd.IsDeleted = 0
                  AND EXISTS (SELECT 1 FROM Vehicles v
                              WHERE v.Id = vd.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0)
              ) ranked
              WHERE DocumentType = N'VehicleImage' OR rn = 1
              ORDER BY CreatedAt DESC",
            new { VehicleId = vehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken))).ToList();
    }

    public async Task<(int Id, bool Updated)> UpsertDocumentAsync(
        int vehicleId, int tenantId, string documentType, string? fileUrl, DateTime? expiryDate, string? notes,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var existingId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            @"SELECT TOP 1 Id
              FROM VehicleDocuments
              WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                AND DocumentType = @DocumentType AND IsDeleted = 0
              ORDER BY
                CASE WHEN NULLIF(LTRIM(RTRIM(FileUrl)), '') IS NOT NULL THEN 0 ELSE 1 END,
                CreatedAt DESC",
            new
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                DocumentType = documentType
            },
            cancellationToken: cancellationToken));

        if (existingId.HasValue)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE VehicleDocuments
                  SET FileUrl = COALESCE(@FileUrl, FileUrl),
                      ExpiryDate = COALESCE(@ExpiryDate, ExpiryDate),
                      Notes = COALESCE(@Notes, Notes),
                      UpdatedAt = GETUTCDATE()
                  WHERE Id = @Id AND TenantId = @TenantId",
                new
                {
                    Id = existingId.Value,
                    TenantId = tenantId,
                    FileUrl = fileUrl,
                    ExpiryDate = expiryDate,
                    Notes = notes
                },
                cancellationToken: cancellationToken));

            return (existingId.Value, true);
        }

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"INSERT INTO VehicleDocuments (TenantId, VehicleId, DocumentType, FileUrl, ExpiryDate, Notes, CreatedAt, IsDeleted)
              VALUES (@TenantId, @VehicleId, @DocumentType, @FileUrl, @ExpiryDate, @Notes, GETUTCDATE(), 0);
              SELECT CAST(SCOPE_IDENTITY() AS INT);",
            new
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                DocumentType = documentType,
                FileUrl = fileUrl,
                ExpiryDate = expiryDate,
                Notes = notes
            },
            cancellationToken: cancellationToken));

        return (id, false);
    }

    public async Task SetPrimaryImageAsync(
        int vehicleId, int documentId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var doc = await connection.QuerySingleOrDefaultAsync<VehicleImageDocumentRow>(
            new CommandDefinition(
                @"SELECT Id, DocumentType, Notes
                  FROM VehicleDocuments
                  WHERE Id = @DocumentId AND VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0",
                new { DocumentId = documentId, VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (doc is null)
            throw new NotFoundException("Vehicle document", documentId);

        if (!string.Equals(doc.DocumentType, "VehicleImage", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Only vehicle images can be set as the display photo.");

        var existing = await connection.QueryAsync<VehicleImageDocumentRow>(
            new CommandDefinition(
                @"SELECT Id, DocumentType, Notes
                  FROM VehicleDocuments
                  WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                    AND DocumentType = N'VehicleImage' AND IsDeleted = 0",
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        foreach (var row in existing)
        {
            var cleared = VehicleImageNotes.ClearPrimary(row.Notes);
            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE VehicleDocuments
                  SET Notes = @Notes, UpdatedAt = GETUTCDATE()
                  WHERE Id = @Id AND TenantId = @TenantId",
                new { Notes = string.IsNullOrWhiteSpace(cleared) ? null : cleared, row.Id, TenantId = tenantId },
                cancellationToken: cancellationToken));
        }

        var primaryNotes = VehicleImageNotes.SetPrimary(doc.Notes);
        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE VehicleDocuments
              SET Notes = @Notes, UpdatedAt = GETUTCDATE()
              WHERE Id = @DocumentId AND TenantId = @TenantId",
            new { Notes = primaryNotes, DocumentId = documentId, TenantId = tenantId },
            cancellationToken: cancellationToken));
    }

    public async Task<int> PersistUploadedDocumentAsync(
        int vehicleId, int tenantId, string documentType, string storageKey, DateTime? expiryDate, string? notes,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var exists = await ExistsOn(connection, vehicleId, tenantId, cancellationToken);
        if (!exists)
            throw new NotFoundException("Vehicle", vehicleId);

        string? finalNotes = notes;
        var isVehicleImage = VehicleDocumentTypes.IsVehicleImage(documentType);
        if (isVehicleImage)
        {
            var angle = VehicleImageNotes.NormalizeAngle(notes);
            var anglePattern = angle + "|%";
            var hasPrimary = await connection.ExecuteScalarAsync<bool>(
                new CommandDefinition(
                    @"SELECT CASE WHEN EXISTS(
                        SELECT 1 FROM VehicleDocuments
                        WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                          AND DocumentType = N'VehicleImage' AND IsDeleted = 0
                          AND (
                            Notes LIKE N'%|primary%'
                            OR LOWER(LTRIM(RTRIM(Notes))) = N'primary'
                          )
                    ) THEN 1 ELSE 0 END",
                    new { VehicleId = vehicleId, TenantId = tenantId },
                    cancellationToken: cancellationToken));

            var replacingPrimary = await connection.ExecuteScalarAsync<bool>(
                new CommandDefinition(
                    @"SELECT CASE WHEN EXISTS(
                        SELECT 1 FROM VehicleDocuments
                        WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                          AND DocumentType = N'VehicleImage' AND IsDeleted = 0
                          AND (Notes = @Angle OR Notes LIKE @AnglePattern)
                          AND (
                            Notes LIKE N'%|primary%'
                            OR LOWER(LTRIM(RTRIM(Notes))) = N'primary'
                          )
                    ) THEN 1 ELSE 0 END",
                    new { VehicleId = vehicleId, TenantId = tenantId, Angle = angle, AnglePattern = anglePattern },
                    cancellationToken: cancellationToken));

            finalNotes = VehicleImageNotes.WithAngle(angle, isPrimary: !hasPrimary || replacingPrimary);

            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE VehicleDocuments
                  SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
                  WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                    AND DocumentType = N'VehicleImage' AND IsDeleted = 0
                    AND (Notes = @Angle OR Notes LIKE @AnglePattern)",
                new
                {
                    VehicleId = vehicleId,
                    TenantId = tenantId,
                    Angle = angle,
                    AnglePattern = anglePattern
                },
                cancellationToken: cancellationToken));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE VehicleDocuments
                  SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
                  WHERE VehicleId = @VehicleId AND TenantId = @TenantId
                    AND DocumentType = @DocumentType AND IsDeleted = 0",
                new
                {
                    VehicleId = vehicleId,
                    TenantId = tenantId,
                    DocumentType = documentType
                },
                cancellationToken: cancellationToken));
        }

        return await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                @"INSERT INTO VehicleDocuments
                    (TenantId, VehicleId, DocumentType, FileUrl, ExpiryDate, Notes, CreatedAt, IsDeleted)
                  VALUES
                    (@TenantId, @VehicleId, @DocumentType, @FileUrl, @ExpiryDate, @Notes, GETUTCDATE(), 0);
                  SELECT CAST(SCOPE_IDENTITY() AS INT);",
                new
                {
                    TenantId = tenantId,
                    VehicleId = vehicleId,
                    DocumentType = documentType,
                    FileUrl = storageKey,
                    ExpiryDate = expiryDate,
                    Notes = finalNotes
                },
                cancellationToken: cancellationToken));
    }

    private static string? NormalizeCurrencyCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    /// <summary>
    /// A duplicate-key error (2627 / 2601) raised by a plate index. Two saves of the same plate can both pass
    /// the EXISTS check and race to the table; the loser must get the same 409 as the check gives, not a 500.
    /// The per-company index is UX_Vehicles_Tenant_Registration (FleetSchemaMigration); a database built from
    /// the original schema script may still carry the older UQ_Vehicles_Registration as well.
    /// </summary>
    internal static bool IsRegistrationUniqueViolation(int number, string message)
        => number is 2627 or 2601
           && (message.Contains("UX_Vehicles_Tenant_Registration", StringComparison.OrdinalIgnoreCase)
               || message.Contains("UQ_Vehicles_Registration", StringComparison.OrdinalIgnoreCase));

    private static Task<bool> ExistsOn(System.Data.IDbConnection connection, int id, int tenantId, CancellationToken cancellationToken)
        => connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                "SELECT CASE WHEN EXISTS(SELECT 1 FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
                new { Id = id, TenantId = tenantId },
                cancellationToken: cancellationToken));

    private static async Task EnsureExistsOn(System.Data.IDbConnection connection, int id, int tenantId, CancellationToken cancellationToken)
    {
        if (!await ExistsOn(connection, id, tenantId, cancellationToken))
            throw new NotFoundException("Vehicle", id);
    }

    private sealed class VehicleImageDocumentRow
    {
        public int Id { get; set; }
        public string DocumentType { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }
}
