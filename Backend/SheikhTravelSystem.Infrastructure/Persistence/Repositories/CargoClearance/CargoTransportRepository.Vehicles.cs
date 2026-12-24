using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

/// <summary>The vehicles a company without GPS &amp; Fleet writes down itself. The callers check that it has no Fleet.</summary>
public sealed partial class CargoTransportRepository
{
    public async Task<int> CreateVehicleAsync(
        int tenantId, int? userId, DataScopeResult? scope, SaveCargoVehicleRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var parameters = Parameters(tenantId, new { request.Plate });
        var same = await conn.QuerySingleOrDefaultAsync<LoadingVehicle>(new CommandDefinition($"""
            SELECT v.Id, v.RegistrationNumber AS Plate, v.VehicleType, v.PayloadKg, v.Status
            FROM Vehicles v WITH (UPDLOCK, HOLDLOCK)
            WHERE v.TenantId = @TenantId AND v.RegistrationNumber = @Plate AND v.IsDeleted = 0 AND {ScopeSql(parameters, scope)};
            """, parameters, tx, cancellationToken: ct));
        if (same is not null && same.Status != VehicleStatus.Retired)
            throw new ConflictException($"{request.Plate} is already in your list.", "vehicle_exists");

        int id;
        if (same is not null)
        {
            id = same.Id;
            await WriteVehicleAsync(conn, tx, tenantId, id, request, VehicleStatus.Available, ct);
        }
        else
        {
            // What the form does not ask gets the same defaults as an unfinished vehicle in the fleet.
            id = await OrTakenAsync(conn, tx, tenantId, request.Plate, () => conn.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO Vehicles (TenantId, Name, RegistrationNumber, VehicleType, PayloadKg, SeatingCapacity, FuelAverage, FuelType,
                                      CurrentMileage, Status, CreatedAt, IsDeleted)
                OUTPUT INSERTED.Id
                VALUES (@TenantId, @Plate, @Plate, @VehicleType, @PayloadKg, 1, 1, @Diesel, 0, @Available, SYSUTCDATETIME(), 0);
                """, new
            {
                TenantId = tenantId, request.Plate, request.VehicleType, request.PayloadKg,
                Diesel = (int)FuelType.Diesel, Available = (int)VehicleStatus.Available
            }, tx, cancellationToken: ct)));
        }

        await WriteDriverAsync(conn, tx, tenantId, userId, id, request.Driver, ct);
        tx.Commit();
        return id;
    }

    public async Task<bool> UpdateVehicleAsync(
        int tenantId, int? userId, DataScopeResult? scope, int vehicleId, SaveCargoVehicleRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var vehicle = await LockListedVehicleAsync(conn, tx, tenantId, vehicleId, scope, ct);
        if (vehicle is null) return false;
        await WriteVehicleAsync(conn, tx, tenantId, vehicleId, request, vehicle.Status, ct);
        await WriteDriverAsync(conn, tx, tenantId, userId, vehicleId, request.Driver, ct);
        tx.Commit();
        return true;
    }

    public async Task<bool> StopVehicleAsync(int tenantId, DataScopeResult? scope, int vehicleId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var vehicle = await LockListedVehicleAsync(conn, tx, tenantId, vehicleId, scope, ct);
        if (vehicle is null) return false;
        if (await CarriesGoodsAsync(conn, tx, tenantId, vehicleId, ct))
            throw new ConflictException($"{vehicle.Plate} is carrying goods. Take them off first.", "vehicle_busy");

        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE Vehicles SET Status = @Retired, UpdatedAt = SYSUTCDATETIME() WHERE Id = @VehicleId AND TenantId = @TenantId;",
            new { TenantId = tenantId, VehicleId = vehicleId, Retired = (int)VehicleStatus.Retired }, tx, cancellationToken: ct));
        tx.Commit();
        return true;
    }

    /// <summary>The vehicle, locked, when it is one of those <see cref="GetVehiclesAsync"/> shows.</summary>
    private static async Task<LoadingVehicle?> LockListedVehicleAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int vehicleId, DataScopeResult? scope, CancellationToken ct)
    {
        var parameters = Parameters(tenantId, new { VehicleId = vehicleId, Hidden = HiddenStatuses });
        return await conn.QuerySingleOrDefaultAsync<LoadingVehicle>(new CommandDefinition($"""
            SELECT v.Id, v.RegistrationNumber AS Plate, v.VehicleType, v.PayloadKg, v.Status
            FROM Vehicles v WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0 AND v.Status NOT IN @Hidden AND {ScopeSql(parameters, scope)};
            """, parameters, tx, cancellationToken: ct));
    }

    /// <summary>A name given to the vehicle in the fleet stays; one that only repeats the number follows the number.</summary>
    private static Task WriteVehicleAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int vehicleId, SaveCargoVehicleRequest request, VehicleStatus status, CancellationToken ct)
        => OrTakenAsync(conn, tx, tenantId, request.Plate, () => conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Vehicles
            SET Name = CASE WHEN Name = RegistrationNumber THEN @Plate ELSE Name END, RegistrationNumber = @Plate,
                VehicleType = @VehicleType, PayloadKg = @PayloadKg, Status = @Status, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @VehicleId AND TenantId = @TenantId;
            """, new
        {
            TenantId = tenantId, VehicleId = vehicleId, request.Plate, request.VehicleType, request.PayloadKg, Status = (int)status
        }, tx, cancellationToken: ct)));

    /// <summary>Written also when it is empty: "no usual driver" is an answer.</summary>
    private static Task WriteDriverAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int? userId, int vehicleId, CargoDriver? driver, CancellationToken ct)
        => conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.VehicleDrivers WITH (UPDLOCK, HOLDLOCK)
            SET Name = @Name, Phone = @Phone, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId;
            IF @@ROWCOUNT = 0
                INSERT INTO Cargo.VehicleDrivers (TenantId, VehicleId, Name, Phone, UpdatedBy) VALUES (@TenantId, @VehicleId, @Name, @Phone, @UserId);
            """, new { TenantId = tenantId, VehicleId = vehicleId, driver?.Name, driver?.Phone, UserId = userId }, tx, cancellationToken: ct));

    /// <summary>
    /// A database made from the original script still allows a number once over all companies, so the clash may be with
    /// a vehicle this company cannot see. It is then not told whose it is.
    /// </summary>
    private static async Task<T> OrTakenAsync<T>(IDbConnection conn, IDbTransaction tx, int tenantId, string plate, Func<Task<T>> save)
    {
        try { return await save(); }
        catch (SqlException ex) when (VehicleRepository.IsRegistrationUniqueViolation(ex.Number, ex.Message))
        {
            var own = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM Vehicles WHERE TenantId = @TenantId AND RegistrationNumber = @plate AND IsDeleted = 0;", new { TenantId = tenantId, plate }, tx);
            throw own > 0
                ? new ConflictException($"{plate} is already in your company's list.", "vehicle_exists")
                : new ConflictException($"{plate} cannot be added. Check the number, or ask SheikhGo support.", "vehicle_number_unavailable");
        }
    }
}
