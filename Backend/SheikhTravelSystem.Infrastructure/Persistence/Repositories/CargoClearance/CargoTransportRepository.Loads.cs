using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

public sealed partial class CargoTransportRepository
{
    /// <summary>Enough for a smooth line on a map; a two-day trip has thousands of fixes.</summary>
    private const int MaxTrackPoints = 1000;

    /// <summary>Not in use: neither shown nor loaded.</summary>
    private static readonly int[] HiddenStatuses = [(int)VehicleStatus.Retired, (int)VehicleStatus.Draft];

    public async Task<IReadOnlyList<CargoVehicleDto>> GetVehiclesAsync(int tenantId, DataScopeResult? scope, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var parameters = Parameters(tenantId, new { Hidden = HiddenStatuses, Maintenance = (int)VehicleStatus.Maintenance });
        return (await conn.QueryAsync<CargoVehicleDto, CargoPositionDto, CargoVehicleDto>(new CommandDefinition($"""
            SELECT v.Id AS VehicleId, v.RegistrationNumber AS Plate, v.Name, v.VehicleType, v.PayloadKg, {DriverColumns},
                   trip.LastTo, trip.LastAt, busy.Id AS BusyLoadId, CAST(CASE WHEN v.Status = @Maintenance THEN 1 ELSE 0 END AS BIT) AS InMaintenance,
                   pos.Latitude, pos.Longitude, pos.SpeedKmh, pos.Heading, pos.Ignition, pos.Address, pos.FixAt
            FROM Vehicles v
            {DriverSql}
            {PositionSql}
            LEFT JOIN Cargo.Loads busy ON busy.VehicleId = v.Id AND busy.TenantId = v.TenantId AND busy.Status = N'Open'
            OUTER APPLY (
                SELECT TOP 1 CASE WHEN lp.IsDelivery = 1 THEN c.DestinationCity ELSE lp.ToPlace END AS LastTo, lp.UnloadedAt AS LastAt
                FROM Cargo.LoadPackages lp
                INNER JOIN Cargo.Consignments c ON c.Id = lp.ConsignmentId AND c.TenantId = lp.TenantId
                WHERE lp.TenantId = @TenantId AND lp.LoadId = (
                    SELECT MAX(l.Id) FROM Cargo.Loads l WHERE l.VehicleId = v.Id AND l.TenantId = @TenantId AND l.Status = N'Closed')
                ORDER BY lp.UnloadedAt DESC, lp.Id DESC
            ) trip
            WHERE v.TenantId = @TenantId AND v.IsDeleted = 0 AND v.Status NOT IN @Hidden AND {ScopeSql(parameters, scope)}
            ORDER BY CASE WHEN busy.Id IS NULL THEN 0 ELSE 1 END, v.RegistrationNumber;
            """, parameters, cancellationToken: ct),
            (vehicle, position) => vehicle with { Position = position }, splitOn: "Latitude")).ToList();
    }

    public async Task<SavedLoad> CreateLoadAsync(
        int tenantId, int? userId, DataScopeResult? scope, CreateLoadRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        // The vehicle row is the queue: two people loading the same vehicle come through here one after the other.
        var parameters = Parameters(tenantId, new { request.VehicleId });
        var vehicle = await conn.QuerySingleOrDefaultAsync<LoadingVehicle>(new CommandDefinition($"""
            SELECT v.Id, v.RegistrationNumber AS Plate, v.VehicleType, v.PayloadKg, v.Status
            FROM Vehicles v WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0 AND {ScopeSql(parameters, scope)};
            """, parameters, tx, cancellationToken: ct)) ?? throw new NotFoundException("Vehicle", request.VehicleId);

        var saved = await conn.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Id FROM Cargo.Loads WHERE TenantId = @TenantId AND ClientRequestId = @ClientRequestId;",
            new { TenantId = tenantId, request.ClientRequestId }, tx, cancellationToken: ct));
        if (saved is int existing) return new SavedLoad(existing, IsNew: false);

        if (vehicle.Status is VehicleStatus.Maintenance)
            throw new ConflictException($"{vehicle.Plate} is in maintenance. Choose another vehicle.");
        if (vehicle.Status is VehicleStatus.Retired or VehicleStatus.Draft)
            throw new ConflictException($"{vehicle.Plate} is not in use. Choose another vehicle.");
        if (await CarriesGoodsAsync(conn, tx, tenantId, vehicle.Id, ct))
            throw new ConflictException($"{vehicle.Plate} is already carrying goods. Choose another vehicle.", "vehicle_busy");

        var payload = vehicle.PayloadKg ?? request.PayloadKg
            ?? throw new ConflictException($"Enter how many kg {vehicle.Plate} can carry.", "payload_required");

        var bilties = await LockBiltiesAsync(conn, tx, tenantId, request.BiltyIds, ct);
        var missing = request.BiltyIds.Except(bilties.Select(b => b.Id)).ToList();
        if (missing.Count > 0) throw new NotFoundException("Bilty", missing[0]);
        if (bilties.FirstOrDefault(b => b.Status != nameof(BiltyStatus.Waiting)) is { } notWaiting)
            throw new ConflictException(notWaiting.Status switch
            {
                nameof(BiltyStatus.OnTheWay) => $"{notWaiting.BiltyNo} is already on a vehicle.",
                nameof(BiltyStatus.Delivered) => $"{notWaiting.BiltyNo} is already delivered.",
                _ => $"{notWaiting.BiltyNo} is cancelled."
            }, "bilty_not_waiting");

        var weight = bilties.Sum(b => b.WeightKg);
        if (weight > payload)
            throw new ConflictException(
                $"Too heavy: these goods weigh {weight:#,##0.##} kg and {vehicle.Plate} can carry {payload:#,##0.##} kg.", "overweight");

        if (vehicle.PayloadKg is null)
            await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE Vehicles SET PayloadKg = @Payload, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND TenantId = @TenantId;",
                new { Payload = payload, vehicle.Id, TenantId = tenantId }, tx, cancellationToken: ct));

        var now = DateTime.UtcNow;
        var driver = request.Driver is { } chosen
            ? new LoadingDriver { DriverName = chosen.Name, DriverPhone = chosen.Phone }
            : await conn.QuerySingleAsync<LoadingDriver>(new CommandDefinition($"""
                SELECT CASE WHEN own.VehicleId IS NULL THEN dr.Id END AS DriverId, {DriverColumns} FROM Vehicles v {DriverSql}
                WHERE v.Id = @VehicleId AND v.TenantId = @TenantId;
                """, parameters, tx, cancellationToken: ct));
        // An old fix may be from another city; then the first new one tells where loading happened.
        var position = await PositionAsync(conn, tx, tenantId, vehicle.Id, ct);
        if (position is not null && now - position.FixAt > CargoArrival.MaxFixAge) position = null;

        var loadId = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO Cargo.Loads (TenantId, ClientRequestId, VehicleId, VehiclePlate, VehicleType, DriverId, DriverName, DriverPhone,
                                     FromPlace, FromLatitude, FromLongitude, LoadedAt, LoadedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @ClientRequestId, @VehicleId, @Plate, @VehicleType, @DriverId, @DriverName, @DriverPhone,
                    @FromPlace, @FromLatitude, @FromLongitude, @Now, @UserId);
            """, new
        {
            TenantId = tenantId, request.ClientRequestId, VehicleId = vehicle.Id, vehicle.Plate, vehicle.VehicleType,
            driver.DriverId, driver.DriverName,
            // A driver of the fleet keeps the phone on their own record; only a written-down one needs it here.
            DriverPhone = driver.DriverId is null ? driver.DriverPhone : null, FromPlace = bilties[0].CurrentPlace,
            FromLatitude = position?.Latitude, FromLongitude = position?.Longitude, Now = now, UserId = userId
        }, tx, cancellationToken: ct));

        await conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO Cargo.LoadPackages (TenantId, LoadId, ConsignmentId, PackageId, FromPlace, LoadedAt)
            SELECT c.TenantId, @LoadId, c.Id, p.Id, c.CurrentPlace, @Now
            FROM Cargo.Consignments c
            INNER JOIN Cargo.ConsignmentPackages p ON p.ConsignmentId = c.Id AND p.TenantId = c.TenantId
            WHERE c.TenantId = @TenantId AND c.Id IN @Ids;

            INSERT INTO Cargo.ConsignmentEvents (TenantId, ConsignmentId, LoadId, EventType, Place, PackageCount, OccurredAt, CreatedBy)
            SELECT c.TenantId, c.Id, @LoadId, N'Loaded', c.CurrentPlace, c.PackageCount, @Now, @UserId
            FROM Cargo.Consignments c
            WHERE c.TenantId = @TenantId AND c.Id IN @Ids;

            UPDATE Cargo.Consignments SET Status = N'OnTheWay', UpdatedAt = @Now, UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id IN @Ids;
            """, new { TenantId = tenantId, LoadId = loadId, Now = now, UserId = userId, Ids = request.BiltyIds }, tx, cancellationToken: ct));

        tx.Commit();
        return new SavedLoad(loadId, IsNew: true);
    }

    public async Task<bool> UnloadAsync(
        int tenantId, int? userId, DataScopeResult? scope, int loadId, UnloadRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var load = await LockLoadAsync(conn, tx, tenantId, loadId, scope, ct);
        if (load is null) return false;
        if (load.Status != "Open") throw new ConflictException($"All goods are already off {load.VehiclePlate}.");

        await LockBiltiesAsync(conn, tx, tenantId, request.BiltyIds, ct);
        var onBoard = await OnBoardAsync(conn, tx, tenantId, loadId, ct);
        if (request.BiltyIds.Except(onBoard).Any())
            throw new ConflictException($"Some of these goods are no longer on {load.VehiclePlate}. Open the page again.", "not_on_board");

        var (latitude, longitude) = (request.Latitude, request.Longitude);
        if (request.AtVehicle)
        {
            var position = await PositionAsync(conn, tx, tenantId, load.VehicleId, ct);
            (latitude, longitude) = (position?.Latitude, position?.Longitude);
        }

        var now = DateTime.UtcNow;
        await TakeOffAsync(conn, tx, tenantId, loadId, request.BiltyIds, request.Place, isDelivery: false, now, ct);
        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Consignments
            SET Status = N'Waiting', CurrentPlace = @Place, CurrentLatitude = @Latitude, CurrentLongitude = @Longitude,
                UpdatedAt = @Now, UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id IN @Ids;

            INSERT INTO Cargo.ConsignmentEvents (TenantId, ConsignmentId, LoadId, EventType, Place, PackageCount, OccurredAt, CreatedBy)
            SELECT TenantId, Id, @LoadId, N'Unloaded', @Place, PackageCount, @Now, @UserId
            FROM Cargo.Consignments WHERE TenantId = @TenantId AND Id IN @Ids;
            """, new
        {
            TenantId = tenantId, LoadId = loadId, Ids = request.BiltyIds, request.Place, Latitude = latitude, Longitude = longitude,
            Now = now, UserId = userId
        }, tx, cancellationToken: ct));

        tx.Commit();
        return true;
    }

    public async Task<bool> DeliverAsync(
        int tenantId, int? userId, DataScopeResult? scope, int biltyId, DeliverRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        // Which load it is on is read first without a lock, so that locks are taken in one order: load, then bilty.
        var loadId = await conn.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT TOP 1 LoadId FROM Cargo.LoadPackages
            WHERE TenantId = @TenantId AND ConsignmentId = @BiltyId AND UnloadedAt IS NULL;
            """, new { TenantId = tenantId, BiltyId = biltyId }, tx, cancellationToken: ct));
        if (loadId is int id && await LockLoadAsync(conn, tx, tenantId, id, scope, ct) is null)
            throw new ConflictException("The vehicle carrying these goods belongs to another branch.");

        var bilty = (await LockBiltiesAsync(conn, tx, tenantId, [biltyId], ct)).SingleOrDefault();
        if (bilty is null) return false;
        if (bilty.Status == nameof(BiltyStatus.Delivered)) throw new ConflictException($"{bilty.BiltyNo} is already delivered.");
        if (bilty.Status == nameof(BiltyStatus.Cancelled)) throw new ConflictException($"{bilty.BiltyNo} is cancelled.");
        if (bilty.Status == nameof(BiltyStatus.Waiting) && !await HasTravelledAsync(conn, tx, tenantId, biltyId, ct))
            throw new ConflictException($"{bilty.BiltyNo} has not been on a vehicle yet.");

        var onLoad = loadId is int current && (await OnBoardAsync(conn, tx, tenantId, current, ct)).Contains(biltyId);
        if ((bilty.Status == nameof(BiltyStatus.OnTheWay)) != onLoad)
            throw new ConflictException($"{bilty.BiltyNo} has just been changed by someone else. Open the page again.");

        var now = DateTime.UtcNow;
        var destination = Place(bilty.DestinationAddress, bilty.DestinationCity);
        var place = onLoad ? destination[..Math.Min(300, destination.Length)] : bilty.CurrentPlace;
        if (onLoad) await TakeOffAsync(conn, tx, tenantId, loadId!.Value, [biltyId], place, isDelivery: true, now, ct);

        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Consignments
            SET Status = N'Delivered', DeliveredAt = @Now, ReceivedBy = @ReceivedBy, ReceivedByPhone = @Phone, DeliveryNote = @Note,
                CurrentPlace = @Place,
                CurrentLatitude = CASE WHEN @OnLoad = 1 THEN DestinationLatitude ELSE CurrentLatitude END,
                CurrentLongitude = CASE WHEN @OnLoad = 1 THEN DestinationLongitude ELSE CurrentLongitude END,
                UpdatedAt = @Now, UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @BiltyId;
            """, new
        {
            TenantId = tenantId, BiltyId = biltyId, Now = now, request.ReceivedBy, request.Phone, request.Note, Place = place, OnLoad = onLoad, UserId = userId
        }, tx, cancellationToken: ct));
        await InsertEventAsync(conn, tx, tenantId, userId, biltyId, onLoad ? loadId : null, BiltyEventType.Delivered, place, bilty.PackageCount, request.Note, now, ct);

        tx.Commit();
        return true;
    }

    public async Task<IReadOnlyList<CargoLoadDto>> GetOpenLoadsAsync(
        int tenantId, DataScopeResult? scope, IReadOnlyCollection<int>? loadIds, CancellationToken ct = default)
        => loadIds is { Count: 0 }
            ? []
            : await LoadsAsync(tenantId, scope, loadIds is null ? "l.Status = N'Open'" : "l.Status = N'Open' AND l.Id IN @LoadIds", loadIds, onlyOnBoard: true, ct);

    public async Task<CargoLoadDto?> GetLoadAsync(int tenantId, int loadId, DataScopeResult? scope, CancellationToken ct = default)
    {
        var load = (await LoadsAsync(tenantId, scope, "l.Id IN @LoadIds", [loadId], onlyOnBoard: false, ct)).SingleOrDefault();
        if (load is null) return null;
        using var conn = dbFactory.CreateConnection();
        return load with { Company = await CompanyAsync(conn, tenantId, ct) };
    }

    private async Task<IReadOnlyList<CargoLoadDto>> LoadsAsync(
        int tenantId, DataScopeResult? scope, string filter, IReadOnlyCollection<int>? loadIds, bool onlyOnBoard, CancellationToken ct)
    {
        using var conn = dbFactory.CreateConnection();
        var parameters = Parameters(tenantId, new { LoadIds = loadIds?.ToArray() ?? [] });
        var loads = (await conn.QueryAsync<LoadRow, CargoPositionDto, CargoLoadDto>(new CommandDefinition($"""
            SELECT l.Id, l.VehicleId, l.VehiclePlate, l.VehicleType, l.DriverName,
                   CASE WHEN l.DriverId IS NULL THEN l.DriverPhone ELSE dr.Phone END AS DriverPhone, l.Status, l.FromPlace,
                   l.LoadedAt, l.LeftAt, l.ClosedAt, l.RouteCheckedAt, l.RouteKm, l.RouteMinutes, l.RouteStraightKm,
                   pos.Latitude, pos.Longitude, pos.SpeedKmh, pos.Heading, pos.Ignition, pos.Address, pos.FixAt, moved.StoppedSince
            FROM Cargo.Loads l
            LEFT JOIN Vehicles v ON v.Id = l.VehicleId AND v.TenantId = l.TenantId
            LEFT JOIN Drivers dr ON dr.Id = l.DriverId AND dr.TenantId = l.TenantId
            {PositionSql}
            {StoppedSinceSql}
            WHERE l.TenantId = @TenantId AND {filter} AND {ScopeSql(parameters, scope)}
            ORDER BY l.LoadedAt DESC, l.Id DESC;
            """, parameters, cancellationToken: ct),
            (row, position) => row.ToDto(position), splitOn: "Latitude")).ToList();
        if (loads.Count == 0) return loads;

        var bilties = (await conn.QueryAsync<LoadBiltyRow>(new CommandDefinition($"""
            SELECT lp.LoadId, c.Id, c.BiltyNo, c.Packing, COUNT(1) AS PackageCount, c.WeightKg, c.DestinationCity, c.DestinationAddress,
                   c.DestinationLatitude, c.DestinationLongitude, c.ReceiverName, c.ReceiverPhone, c.Freight, c.CurrencyCode, c.PaymentTerm,
                   CAST(MAX(CASE WHEN lp.UnloadedAt IS NULL THEN 1 ELSE 0 END) AS BIT) AS OnBoard
            FROM Cargo.LoadPackages lp
            INNER JOIN Cargo.Consignments c ON c.Id = lp.ConsignmentId AND c.TenantId = lp.TenantId
            WHERE lp.TenantId = @TenantId AND lp.LoadId IN @LoadIds {(onlyOnBoard ? "AND lp.UnloadedAt IS NULL" : "")}
            GROUP BY lp.LoadId, c.Id, c.BiltyNo, c.Packing, c.WeightKg, c.DestinationCity, c.DestinationAddress, c.DestinationLatitude,
                     c.DestinationLongitude, c.ReceiverName, c.ReceiverPhone, c.Freight, c.CurrencyCode, c.PaymentTerm
            ORDER BY c.Id;
            """, new { TenantId = tenantId, LoadIds = loads.Select(l => l.LoadId).ToArray() }, cancellationToken: ct))).ToLookup(b => b.LoadId);

        return loads.Select(l => l with { Bilties = bilties[l.LoadId].Select(b => b.ToDto()).ToList() }).ToList();
    }

    // ── The way travelled ───────────────────────────────────────────────────

    public async Task<CargoTrackDto?> GetLoadTrackAsync(int tenantId, int loadId, DataScopeResult? scope, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var parameters = Parameters(tenantId, new { Id = loadId });
        var stretches = (await conn.QueryAsync<Stretch>(new CommandDefinition($"""
            SELECT l.VehicleId, l.LoadedAt AS FromAt, l.ClosedAt AS ToAt, CASE WHEN l.Status = N'Open' THEN l.RoutePolyline END AS Ahead
            FROM Cargo.Loads l
            LEFT JOIN Vehicles v ON v.Id = l.VehicleId AND v.TenantId = l.TenantId
            WHERE l.TenantId = @TenantId AND l.Id = @Id AND {ScopeSql(parameters, scope)};
            """, parameters, cancellationToken: ct))).ToList();
        return stretches.Count == 0 ? null : await TrackAsync(conn, tenantId, stretches, ct);
    }

    public async Task<CargoTrackDto?> GetBiltyTrackAsync(int tenantId, int biltyId, DataScopeResult? scope, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var parameters = Parameters(tenantId, new { Id = biltyId });
        if (await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Cargo.Consignments WHERE TenantId = @TenantId AND Id = @Id;", parameters, cancellationToken: ct)) == 0)
            return null;

        var stretches = (await conn.QueryAsync<Stretch>(new CommandDefinition($"""
            SELECT l.VehicleId, lp.LoadedAt AS FromAt, lp.UnloadedAt AS ToAt, CASE WHEN lp.UnloadedAt IS NULL THEN l.RoutePolyline END AS Ahead
            FROM (SELECT DISTINCT LoadId, LoadedAt, UnloadedAt FROM Cargo.LoadPackages WHERE TenantId = @TenantId AND ConsignmentId = @Id) lp
            INNER JOIN Cargo.Loads l ON l.Id = lp.LoadId AND l.TenantId = @TenantId
            LEFT JOIN Vehicles v ON v.Id = l.VehicleId AND v.TenantId = l.TenantId
            WHERE {ScopeSql(parameters, scope)}
            ORDER BY lp.LoadedAt;
            """, parameters, cancellationToken: ct))).ToList();
        return await TrackAsync(conn, tenantId, stretches, ct);
    }

    private static async Task<CargoTrackDto> TrackAsync(IDbConnection conn, int tenantId, IReadOnlyList<Stretch> stretches, CancellationToken ct)
    {
        var points = new List<CargoTrackPointDto>();
        foreach (var s in stretches)
        {
            points.AddRange((await conn.QueryAsync<TrackRow>(new CommandDefinition("""
                WITH fixes AS (
                    SELECT Latitude, Longitude, RecordedAt,
                           ROW_NUMBER() OVER (ORDER BY RecordedAt) AS RowNo, COUNT(1) OVER () AS Total
                    FROM GpsPositions
                    WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND RecordedAt >= @FromAt AND RecordedAt <= @ToAt
                      AND ISNULL(GpsQualityCode, N'') <> @RefusedJump
                )
                SELECT Latitude, Longitude, RecordedAt FROM fixes
                WHERE RowNo % (Total / @Max + 1) = 0 OR RowNo IN (1, Total)
                ORDER BY RecordedAt;
                """, new
            {
                TenantId = tenantId, s.VehicleId, s.FromAt, ToAt = s.ToAt ?? DateTime.UtcNow, Max = MaxTrackPoints,
                RefusedJump = GpsPositionQualityEvaluator.QualityImpossibleTeleport
            }, cancellationToken: ct))).Select(r => new CargoTrackPointDto(r.Latitude, r.Longitude, GpsUtcDateTime.AsUtc(r.RecordedAt))));
        }

        return new CargoTrackDto(points, stretches.Select(s => s.Ahead).LastOrDefault(a => a is not null));
    }

    // ── Route cache ─────────────────────────────────────────────────────────

    public async Task<bool> TryClaimRouteAsync(int tenantId, int loadId, DateTime utcNow, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        return await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Loads SET RouteCheckedAt = @Now
            WHERE TenantId = @TenantId AND Id = @LoadId AND Status = N'Open' AND (RouteCheckedAt IS NULL OR RouteCheckedAt <= @OldEnough);
            """, new { TenantId = tenantId, LoadId = loadId, Now = utcNow, OldEnough = utcNow - CargoArrival.RouteLifetime }, cancellationToken: ct)) == 1;
    }

    public async Task SaveRouteAsync(int tenantId, int loadId, CargoRoute route, string? polyline, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Loads
            SET RouteKm = @Km, RouteMinutes = @Minutes, RouteStraightKm = @StraightKm, RoutePolyline = @Polyline
            WHERE TenantId = @TenantId AND Id = @LoadId;
            """, new { TenantId = tenantId, LoadId = loadId, route.Km, route.Minutes, route.StraightKm, Polyline = polyline }, cancellationToken: ct));
    }

    // ── Left and reached ────────────────────────────────────────────────────

    public async Task<int> RecordMovementsAsync(CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        // PLATFORM-SCOPE: background job over every company's open loads; each write below carries the row's own TenantId.
        var loads = (await conn.QueryAsync<MovingLoad>(new CommandDefinition("""
            SELECT l.Id, l.TenantId, l.FromLatitude, l.FromLongitude, l.LeftAt, l.FromPlace,
                   vcl.Latitude, vcl.Longitude, fix.RecordedAt AS FixAt
            FROM Cargo.Loads l
            INNER JOIN Vehicles v ON v.Id = l.VehicleId AND v.TenantId = l.TenantId
            INNER JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            CROSS APPLY (
                SELECT TOP 1 gp.RecordedAt
                FROM GpsPositions gp
                WHERE gp.VehicleId = v.Id AND gp.TenantId = l.TenantId AND gp.RecordedAt <= vcl.LastUpdate
                  AND ISNULL(gp.GpsQualityCode, N'') <> @RefusedJump
                ORDER BY gp.RecordedAt DESC
            ) fix
            WHERE l.Status = N'Open' AND fix.RecordedAt >= l.LoadedAt;
            """, new { RefusedJump = GpsPositionQualityEvaluator.QualityImpossibleTeleport }, cancellationToken: ct))).ToList();

        var written = 0;
        foreach (var load in loads)
        {
            if (load.FromLatitude is null || load.FromLongitude is null)
            {
                await conn.ExecuteAsync(new CommandDefinition("""
                    UPDATE Cargo.Loads SET FromLatitude = @Latitude, FromLongitude = @Longitude
                    WHERE Id = @Id AND TenantId = @TenantId AND FromLatitude IS NULL;
                    """, new { load.Latitude, load.Longitude, load.Id, load.TenantId }, cancellationToken: ct));
                continue;
            }

            if (load.LeftAt is null)
            {
                if (GeoDistance.HaversineKm(load.FromLatitude, load.FromLongitude, load.Latitude, load.Longitude) <= CargoArrival.LeftAfterKm) continue;
                written += await conn.ExecuteAsync(new CommandDefinition("""
                    SET XACT_ABORT ON;
                    BEGIN TRANSACTION;
                    UPDATE Cargo.Loads SET LeftAt = @FixAt WHERE Id = @Id AND TenantId = @TenantId AND LeftAt IS NULL AND Status = N'Open';
                    IF @@ROWCOUNT = 1
                        INSERT INTO Cargo.ConsignmentEvents (TenantId, ConsignmentId, LoadId, EventType, Place, PackageCount, OccurredAt)
                        SELECT lp.TenantId, lp.ConsignmentId, lp.LoadId, N'Left', MAX(lp.FromPlace), COUNT(1), @FixAt
                        FROM Cargo.LoadPackages lp
                        WHERE lp.TenantId = @TenantId AND lp.LoadId = @Id AND lp.UnloadedAt IS NULL
                        GROUP BY lp.TenantId, lp.ConsignmentId, lp.LoadId;
                    COMMIT;
                    """, new { load.FixAt, load.Id, load.TenantId }, cancellationToken: ct));
            }

            var waiting = await conn.QueryAsync<Stop>(new CommandDefinition("""
                SELECT lp.ConsignmentId, COUNT(1) AS PackageCount, c.DestinationAddress, c.DestinationCity, c.DestinationLatitude, c.DestinationLongitude
                FROM Cargo.LoadPackages lp
                INNER JOIN Cargo.Consignments c ON c.Id = lp.ConsignmentId AND c.TenantId = lp.TenantId
                WHERE lp.TenantId = @TenantId AND lp.LoadId = @Id AND lp.UnloadedAt IS NULL AND c.DestinationLatitude IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM Cargo.ConsignmentEvents e
                                  WHERE e.TenantId = lp.TenantId AND e.LoadId = lp.LoadId AND e.ConsignmentId = lp.ConsignmentId AND e.EventType = N'Reached')
                GROUP BY lp.ConsignmentId, c.DestinationAddress, c.DestinationCity, c.DestinationLatitude, c.DestinationLongitude;
                """, new { load.Id, load.TenantId }, cancellationToken: ct));
            foreach (var stop in waiting)
            {
                if (GeoDistance.HaversineKm(stop.DestinationLatitude, stop.DestinationLongitude, load.Latitude, load.Longitude) is not <= CargoArrival.ReachedWithinKm) continue;
                // The unique index allows one "Reached" per bilty and load; the check keeps two servers from colliding on it.
                written += await conn.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO Cargo.ConsignmentEvents (TenantId, ConsignmentId, LoadId, EventType, Place, PackageCount, OccurredAt)
                    SELECT @TenantId, @ConsignmentId, @Id, N'Reached', @Place, @PackageCount, @FixAt
                    WHERE NOT EXISTS (SELECT 1 FROM Cargo.ConsignmentEvents WITH (UPDLOCK, HOLDLOCK)
                                      WHERE TenantId = @TenantId AND LoadId = @Id AND ConsignmentId = @ConsignmentId AND EventType = N'Reached');
                    """, new
                {
                    load.TenantId, load.Id, stop.ConsignmentId, stop.PackageCount, load.FixAt,
                    Place = Place(stop.DestinationAddress, stop.DestinationCity)
                }, cancellationToken: ct));
            }
        }

        return written;
    }

    // ── Shared steps ────────────────────────────────────────────────────────

    /// <summary>True while the vehicle has goods on it. Also asked before a vehicle is deleted or moved to another company.</summary>
    internal static async Task<bool> CarriesGoodsAsync(IDbConnection conn, IDbTransaction? tx, int tenantId, int vehicleId, CancellationToken ct)
        => await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Cargo.Loads WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND Status = N'Open';",
            new { TenantId = tenantId, VehicleId = vehicleId }, tx, cancellationToken: ct)) > 0;

    private static async Task<LoadLock?> LockLoadAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int loadId, DataScopeResult? scope, CancellationToken ct)
    {
        var parameters = Parameters(tenantId, new { LoadId = loadId });
        return await conn.QuerySingleOrDefaultAsync<LoadLock>(new CommandDefinition($"""
            SELECT l.Id, l.VehicleId, l.VehiclePlate, l.Status
            FROM Cargo.Loads l WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
            LEFT JOIN Vehicles v ON v.Id = l.VehicleId AND v.TenantId = l.TenantId
            WHERE l.TenantId = @TenantId AND l.Id = @LoadId AND {ScopeSql(parameters, scope)};
            """, parameters, tx, cancellationToken: ct));
    }

    private static async Task<IReadOnlyList<int>> OnBoardAsync(IDbConnection conn, IDbTransaction tx, int tenantId, int loadId, CancellationToken ct)
        => (await conn.QueryAsync<int>(new CommandDefinition("""
            SELECT DISTINCT ConsignmentId FROM Cargo.LoadPackages WHERE TenantId = @TenantId AND LoadId = @LoadId AND UnloadedAt IS NULL;
            """, new { TenantId = tenantId, LoadId = loadId }, tx, cancellationToken: ct))).ToList();

    /// <summary>Takes the packages off and closes the load when nothing is left on the vehicle.</summary>
    private static Task TakeOffAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int loadId, IReadOnlyList<int> biltyIds, string place, bool isDelivery, DateTime now, CancellationToken ct)
        => conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.LoadPackages SET UnloadedAt = @Now, ToPlace = @Place, IsDelivery = @IsDelivery
            WHERE TenantId = @TenantId AND LoadId = @LoadId AND ConsignmentId IN @Ids AND UnloadedAt IS NULL;

            UPDATE Cargo.Loads SET Status = N'Closed', ClosedAt = @Now
            WHERE TenantId = @TenantId AND Id = @LoadId AND Status = N'Open'
              AND NOT EXISTS (SELECT 1 FROM Cargo.LoadPackages lp WHERE lp.TenantId = @TenantId AND lp.LoadId = @LoadId AND lp.UnloadedAt IS NULL);
            """, new { TenantId = tenantId, LoadId = loadId, Ids = biltyIds, Place = place, IsDelivery = isDelivery, Now = now }, tx, cancellationToken: ct));

    private static async Task<CargoPositionDto?> PositionAsync(IDbConnection conn, IDbTransaction tx, int tenantId, int vehicleId, CancellationToken ct)
        => await conn.QuerySingleOrDefaultAsync<CargoPositionDto>(new CommandDefinition($"""
            SELECT pos.* FROM Vehicles v {PositionSql}
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND pos.Latitude IS NOT NULL;
            """, Parameters(tenantId, new { VehicleId = vehicleId }), tx, cancellationToken: ct));

    private sealed class LoadingVehicle
    {
        public int Id { get; init; }
        public string Plate { get; init; } = "";
        public string? VehicleType { get; init; }
        public decimal? PayloadKg { get; init; }
        public VehicleStatus Status { get; init; }
    }

    private sealed class LoadingDriver
    {
        public int? DriverId { get; init; }
        public string? DriverName { get; init; }
        public string? DriverPhone { get; init; }
    }

    private sealed class LoadLock
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string VehiclePlate { get; init; } = "";
        public string Status { get; init; } = "";
    }

    private sealed class Stretch
    {
        public int VehicleId { get; init; }
        public DateTime FromAt { get; init; }
        public DateTime? ToAt { get; init; }
        public string? Ahead { get; init; }
    }

    private sealed class TrackRow
    {
        public double Latitude { get; init; }
        public double Longitude { get; init; }
        public DateTime RecordedAt { get; init; }
    }

    private sealed class MovingLoad
    {
        public int Id { get; init; }
        public int TenantId { get; init; }
        public double? FromLatitude { get; init; }
        public double? FromLongitude { get; init; }
        public DateTime? LeftAt { get; init; }
        public string FromPlace { get; init; } = "";
        public double Latitude { get; init; }
        public double Longitude { get; init; }
        public DateTime FixAt { get; init; }
    }

    private sealed class Stop
    {
        public int ConsignmentId { get; init; }
        public int PackageCount { get; init; }
        public string? DestinationAddress { get; init; }
        public string DestinationCity { get; init; } = "";
        public double? DestinationLatitude { get; init; }
        public double? DestinationLongitude { get; init; }
    }

    private sealed class LoadRow
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string VehiclePlate { get; init; } = "";
        public string? VehicleType { get; init; }
        public string? DriverName { get; init; }
        public string? DriverPhone { get; init; }
        public string Status { get; init; } = "";
        public string FromPlace { get; init; } = "";
        public DateTime LoadedAt { get; init; }
        public DateTime? LeftAt { get; init; }
        public DateTime? ClosedAt { get; init; }
        public DateTime? RouteCheckedAt { get; init; }
        public decimal? RouteKm { get; init; }
        public int? RouteMinutes { get; init; }
        public decimal? RouteStraightKm { get; init; }

        public CargoLoadDto ToDto(CargoPositionDto? position) => new()
        {
            LoadId = Id, VehicleId = VehicleId, VehiclePlate = VehiclePlate, VehicleType = VehicleType, DriverName = DriverName,
            DriverPhone = DriverPhone, IsOpen = Status == "Open", FromPlace = FromPlace, LoadedAt = LoadedAt, LeftAt = LeftAt, ClosedAt = ClosedAt,
            // A closed load is over: where the vehicle is now says nothing about these goods.
            Position = Status == "Open" ? position : null,
            Route = RouteCheckedAt is DateTime at && RouteKm is decimal km && RouteMinutes is int minutes && RouteStraightKm is decimal straight
                ? new CargoRoute(GpsUtcDateTime.AsUtc(at), (double)km, minutes, (double)straight)
                : null
        };
    }

    private sealed class LoadBiltyRow
    {
        public int LoadId { get; init; }
        public int Id { get; init; }
        public string BiltyNo { get; init; } = "";
        public string Packing { get; init; } = "";
        public int PackageCount { get; init; }
        public decimal WeightKg { get; init; }
        public string DestinationCity { get; init; } = "";
        public string? DestinationAddress { get; init; }
        public double? DestinationLatitude { get; init; }
        public double? DestinationLongitude { get; init; }
        public string ReceiverName { get; init; } = "";
        public string? ReceiverPhone { get; init; }
        public decimal Freight { get; init; }
        public string CurrencyCode { get; init; } = "";
        public FreightTerm PaymentTerm { get; init; }
        public bool OnBoard { get; init; }

        public LoadBiltyDto ToDto() => new()
        {
            Id = Id, BiltyNo = BiltyNo, Packing = Packing, PackageCount = PackageCount, WeightKg = WeightKg,
            DestinationCity = DestinationCity, DestinationAddress = DestinationAddress, DestinationLatitude = DestinationLatitude,
            DestinationLongitude = DestinationLongitude, ReceiverName = ReceiverName, ReceiverPhone = ReceiverPhone, Freight = Freight,
            CurrencyCode = CurrencyCode, PaymentTerm = PaymentTerm, OnBoard = OnBoard
        };
    }
}
