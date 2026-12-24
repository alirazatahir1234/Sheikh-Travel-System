using System.Data;
using System.Security.Cryptography;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

/// <summary>
/// Bilties, loads and where every package has been. A package has no position of its own: while it is on a vehicle
/// it is where the vehicle is, otherwise it waits at <c>Consignments.CurrentPlace</c>.
/// Locks are always taken in the order vehicle, load, bilty.
/// </summary>
public sealed partial class CargoTransportRepository(IDbConnectionFactory dbFactory) : ICargoTransportRepository
{
    /// <summary>
    /// The vehicle's last coordinates with the time they were really recorded (keep-alives move LastUpdate without
    /// moving the vehicle). Needs alias <c>v</c>, <c>@TenantId</c> and <c>@RefusedJump</c>.
    /// </summary>
    private const string PositionSql = """
        OUTER APPLY (
            SELECT vcl.Latitude, vcl.Longitude, CAST(ISNULL(vcl.Speed, 0) AS FLOAT) AS SpeedKmh,
                   CAST(vcl.Heading AS FLOAT) AS Heading, vcl.Ignition, vcl.Address, fix.RecordedAt AS FixAt
            FROM VehicleCurrentLocation vcl
            CROSS APPLY (
                SELECT TOP 1 gp.RecordedAt
                FROM GpsPositions gp
                WHERE gp.VehicleId = v.Id AND gp.TenantId = @TenantId AND gp.RecordedAt <= vcl.LastUpdate
                  AND ISNULL(gp.GpsQualityCode, N'') <> @RefusedJump
                ORDER BY gp.RecordedAt DESC
            ) fix
            WHERE vcl.VehicleId = v.Id
        ) pos
        """;

    /// <summary>Since when a standing vehicle stands: its last moving fix of the past day. Follows <see cref="PositionSql"/>.</summary>
    private const string StoppedSinceSql = """
        OUTER APPLY (
            SELECT TOP 1 gp.RecordedAt AS StoppedSince
            FROM GpsPositions gp
            WHERE pos.SpeedKmh < 5 AND gp.VehicleId = v.Id AND gp.TenantId = @TenantId AND gp.Speed >= 5
              AND gp.RecordedAt BETWEEN DATEADD(DAY, -1, pos.FixAt) AND pos.FixAt
            ORDER BY gp.RecordedAt DESC
        ) moved
        """;

    /// <summary>
    /// The driver the ERP shows on the vehicle: the active assignment, else the next one, else the tracker's. A driver
    /// written on the cargo pages counts until one is assigned after it. Read it with <see cref="DriverColumns"/>.
    /// </summary>
    private const string DriverSql = """
        OUTER APPLY (
            SELECT TOP 1 a.DriverId, a.CreatedAt
            FROM AssignmentHistory a
            WHERE a.VehicleId = v.Id AND a.TenantId = @TenantId AND a.IsDeleted = 0
              AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
            ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC
        ) assigned
        OUTER APPLY (SELECT TOP 1 x.DriverId FROM VehicleCurrentLocation x WHERE x.VehicleId = v.Id) tracker
        LEFT JOIN Drivers dr ON dr.Id = COALESCE(assigned.DriverId, tracker.DriverId) AND dr.TenantId = @TenantId AND dr.IsDeleted = 0
        LEFT JOIN Cargo.VehicleDrivers own ON own.VehicleId = v.Id AND own.TenantId = @TenantId
            AND (dr.Id IS NULL OR assigned.CreatedAt IS NULL OR own.UpdatedAt > assigned.CreatedAt)
        """;

    private const string DriverColumns = """
        CASE WHEN own.VehicleId IS NULL THEN dr.FullName ELSE own.Name END AS DriverName,
        CASE WHEN own.VehicleId IS NULL THEN dr.Phone ELSE own.Phone END AS DriverPhone
        """;

    /// <summary>One window for the list and its counters, so they always agree.</summary>
    private const string WindowSql =
        "(c.CreatedAt >= @Since OR c.DeliveredAt >= @Since OR c.Status IN (N'Waiting', N'OnTheWay'))";

    private static DynamicParameters Parameters(int tenantId, object? more = null)
    {
        var p = new DynamicParameters(more);
        p.Add("TenantId", tenantId);
        p.Add("RefusedJump", GpsPositionQualityEvaluator.QualityImpossibleTeleport);
        return p;
    }

    private static string ScopeSql(DynamicParameters parameters, DataScopeResult? scope)
    {
        if (scope is null) return "1 = 1";
        var clauses = new List<string>();
        DataScopeSqlBuilder.ApplyVehicleScope(parameters, scope, "v", clauses);
        return clauses.Count == 0 ? "1 = 1" : string.Join(" AND ", clauses);
    }

    // ── Customers and places ────────────────────────────────────────────────

    public async Task<IReadOnlyList<CargoPartyDto>> SearchPartiesAsync(int tenantId, string? search, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        // Without a search: the customers used most recently, which is who is asked for most.
        return (await conn.QueryAsync<CargoPartyDto>(new CommandDefinition("""
            SELECT TOP 20 p.Id, p.Name, p.Phone, p.City, p.Address, p.Ntn, p.Latitude, p.Longitude
            FROM Cargo.Parties p
            OUTER APPLY (
                SELECT MAX(c.Id) AS LastBilty FROM Cargo.Consignments c
                WHERE c.TenantId = p.TenantId AND (c.SenderPartyId = p.Id OR c.ReceiverPartyId = p.Id)
            ) used
            WHERE p.TenantId = @TenantId AND p.IsDeleted = 0
              AND (@Like IS NULL OR p.Name LIKE @Like OR p.Phone LIKE @Like OR p.City LIKE @Like)
            ORDER BY ISNULL(used.LastBilty, 0) DESC, p.Id DESC;
            """, new { TenantId = tenantId, Like = CargoSql.ToLikePattern(search) }, cancellationToken: ct))).ToList();
    }

    public async Task<CargoPartyDto> CreatePartyAsync(int tenantId, int? userId, CargoPartyDto party, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var id = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO Cargo.Parties (TenantId, Name, Phone, City, Address, Ntn, Latitude, Longitude, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @Name, @Phone, @City, @Address, @Ntn, @Latitude, @Longitude, @UserId);
            """, new
        {
            TenantId = tenantId, UserId = userId, party.Name, party.Phone, party.City, party.Address, party.Ntn, party.Latitude, party.Longitude
        }, cancellationToken: ct));
        return party with { Id = id };
    }

    public async Task<IReadOnlyList<CargoPlaceDto>> GetRecentPlacesAsync(int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        return (await conn.QueryAsync<CargoPlaceDto>(new CommandDefinition("""
            SELECT TOP 5 lp.ToPlace AS Place, MAX(c.CurrentLatitude) AS Latitude, MAX(c.CurrentLongitude) AS Longitude
            FROM Cargo.LoadPackages lp
            LEFT JOIN Cargo.Consignments c ON c.Id = lp.ConsignmentId AND c.TenantId = lp.TenantId AND c.CurrentPlace = lp.ToPlace
            WHERE lp.TenantId = @TenantId AND lp.ToPlace IS NOT NULL AND lp.IsDelivery = 0
            GROUP BY lp.ToPlace
            ORDER BY MAX(lp.UnloadedAt) DESC;
            """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();
    }

    // ── Bilties ─────────────────────────────────────────────────────────────

    public async Task<PagedResult<BiltyListItemDto>> GetBiltiesAsync(int tenantId, BiltyFilter filter, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var like = CargoSql.ToLikePattern(filter.Search);
        var args = new
        {
            TenantId = tenantId,
            Status = filter.Status?.ToString(),
            Like = like,
            Since = DateTime.UtcNow.AddDays(-filter.Days),
            Skip = (filter.Page - 1) * filter.PageSize,
            Take = filter.PageSize
        };
        var where = $"""
            c.TenantId = @TenantId
              AND (@Status IS NULL OR c.Status = @Status)
              AND {(like is null ? WindowSql : """
              (c.BiltyNo LIKE @Like OR c.SenderName LIKE @Like OR c.ReceiverName LIKE @Like OR c.OriginCity LIKE @Like
                   OR c.DestinationCity LIKE @Like OR ride.VehiclePlate LIKE @Like)
              """)}
            """;
        const string from = """
            FROM Cargo.Consignments c
            OUTER APPLY (
                SELECT TOP 1 l.Id AS LoadId, l.VehiclePlate, l.LeftAt, lp.UnloadedAt
                FROM Cargo.LoadPackages lp
                INNER JOIN Cargo.Loads l ON l.Id = lp.LoadId AND l.TenantId = lp.TenantId
                WHERE lp.TenantId = c.TenantId AND lp.ConsignmentId = c.Id
                ORDER BY lp.Id DESC
            ) ride
            """;

        var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition($"SELECT COUNT(1) {from} WHERE {where}", args, cancellationToken: ct));
        var items = (await conn.QueryAsync<BiltyListItemDto>(new CommandDefinition($"""
            SELECT c.Id, c.BiltyNo, c.Status, c.CreatedAt, c.OriginCity, c.DestinationCity, c.CurrentPlace, c.SenderName, c.ReceiverName,
                   c.Goods, c.Packing, c.PackageCount, c.WeightKg, c.Freight, c.CurrencyCode, c.PaymentTerm, c.DeliveredAt,
                   CASE WHEN ride.UnloadedAt IS NULL THEN ride.LoadId END AS LoadId,
                   CASE WHEN c.Status IN (N'OnTheWay', N'Delivered') THEN ride.VehiclePlate END AS VehiclePlate,
                   CAST(CASE WHEN ride.UnloadedAt IS NULL AND ride.LeftAt IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS HasLeft
            {from}
            WHERE {where}
            ORDER BY c.Id DESC
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
            """, args, cancellationToken: ct))).ToList();

        return new PagedResult<BiltyListItemDto> { Items = items, TotalCount = total, Page = filter.Page, PageSize = filter.PageSize };
    }

    public async Task<BiltySummaryDto> GetSummaryAsync(int tenantId, int days, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        return await conn.QuerySingleAsync<BiltySummaryDto>(new CommandDefinition($"""
            SELECT @Days AS Days, COUNT(1) AS [All],
                   COUNT(CASE WHEN c.Status = N'Waiting' THEN 1 END) AS Waiting,
                   COUNT(CASE WHEN c.Status = N'OnTheWay' THEN 1 END) AS OnTheWay,
                   COUNT(CASE WHEN c.Status = N'Delivered' THEN 1 END) AS Delivered,
                   COUNT(CASE WHEN c.Status = N'Cancelled' THEN 1 END) AS Cancelled
            FROM Cargo.Consignments c
            WHERE c.TenantId = @TenantId AND {WindowSql};
            """, new { TenantId = tenantId, Days = days, Since = DateTime.UtcNow.AddDays(-days) }, cancellationToken: ct));
    }

    public async Task<BiltyDetailDto?> GetBiltyAsync(int tenantId, int id, DataScopeResult? scope, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var args = new { TenantId = tenantId, Id = id };
        var bilty = await conn.QuerySingleOrDefaultAsync<BiltyDetailDto>(new CommandDefinition("""
            SELECT c.Id, c.BiltyNo, c.PublicCode, c.Status, c.CreatedAt,
                   c.SenderPartyId, c.SenderName, c.SenderPhone, c.SenderNtn, c.OriginCity, c.OriginAddress, c.OriginLatitude, c.OriginLongitude,
                   c.ReceiverPartyId, c.ReceiverName, c.ReceiverPhone, c.ReceiverNtn, c.DestinationCity, c.DestinationAddress,
                   c.DestinationLatitude, c.DestinationLongitude,
                   c.CurrentPlace, c.Goods, c.Packing, c.PackageCount, c.WeightKg, c.GoodsValue, c.Reason, c.Freight, c.CurrencyCode, c.PaymentTerm,
                   c.DeliveredAt, c.ReceivedBy, c.ReceivedByPhone, c.DeliveryNote, c.CancelledAt, c.CancelReason,
                   CAST(CASE WHEN c.Status = N'Waiting' AND NOT EXISTS (
                       SELECT 1 FROM Cargo.LoadPackages lp WHERE lp.TenantId = c.TenantId AND lp.ConsignmentId = c.Id) THEN 1 ELSE 0 END AS BIT) AS CanEdit
            FROM Cargo.Consignments c
            WHERE c.TenantId = @TenantId AND c.Id = @Id;
            """, args, cancellationToken: ct));
        if (bilty is null) return null;

        var events = (await conn.QueryAsync<BiltyEventDto>(new CommandDefinition("""
            SELECT e.Id, e.EventType, e.Place, l.VehiclePlate, e.PackageCount, e.Note, e.OccurredAt
            FROM Cargo.ConsignmentEvents e
            LEFT JOIN Cargo.Loads l ON l.Id = e.LoadId AND l.TenantId = e.TenantId
            WHERE e.TenantId = @TenantId AND e.ConsignmentId = @Id
            ORDER BY e.OccurredAt, e.Id;
            """, args, cancellationToken: ct))).ToList();

        var movements = (await conn.QueryAsync<BiltyMovementDto>(new CommandDefinition("""
            SELECT lp.LoadId, l.VehiclePlate, l.DriverName, lp.FromPlace, lp.ToPlace, lp.LoadedAt, lp.UnloadedAt, lp.IsDelivery,
                   COUNT(1) AS Packages
            FROM Cargo.LoadPackages lp
            INNER JOIN Cargo.Loads l ON l.Id = lp.LoadId AND l.TenantId = lp.TenantId
            WHERE lp.TenantId = @TenantId AND lp.ConsignmentId = @Id
            GROUP BY lp.LoadId, l.VehiclePlate, l.DriverName, lp.FromPlace, lp.ToPlace, lp.LoadedAt, lp.UnloadedAt, lp.IsDelivery
            ORDER BY lp.LoadedAt, lp.LoadId;
            """, args, cancellationToken: ct))).ToList();

        var vehicle = await conn.QuerySingleOrDefaultAsync<BiltyVehicleDto>(new CommandDefinition("""
            SELECT TOP 1 l.Id AS LoadId, l.VehicleId, l.VehiclePlate, l.VehicleType, l.DriverName,
                   CAST(CASE WHEN l.LeftAt IS NULL THEN 0 ELSE 1 END AS BIT) AS HasLeft
            FROM Cargo.LoadPackages lp
            INNER JOIN Cargo.Loads l ON l.Id = lp.LoadId AND l.TenantId = lp.TenantId
            WHERE lp.TenantId = @TenantId AND lp.ConsignmentId = @Id AND lp.UnloadedAt IS NULL;
            """, args, cancellationToken: ct));

        return bilty with { Events = events, Movements = movements, Vehicle = vehicle, Company = await CompanyAsync(conn, tenantId, ct) };
    }

    public async Task<int?> FindByCodeAsync(int tenantId, string publicCode, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        return await conn.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Id FROM Cargo.Consignments WHERE TenantId = @TenantId AND PublicCode = @Code;",
            new { TenantId = tenantId, Code = publicCode }, cancellationToken: ct));
    }

    private static async Task<CargoCompanyDto> CompanyAsync(IDbConnection conn, int tenantId, CancellationToken ct)
        => await conn.QuerySingleOrDefaultAsync<CargoCompanyDto>(new CommandDefinition("""
            SELECT t.Name, NULLIF(LTRIM(RTRIM(b.BillingAddress)), N'') AS Address, NULLIF(LTRIM(RTRIM(b.CompanyTRN)), N'') AS TaxNumber,
                   (SELECT TOP 1 NULLIF(LTRIM(RTRIM(ps.Value)), N'') FROM PlatformSettings ps
                    WHERE ps.TenantId = t.Id AND ps.Category = @PhoneCategory AND ps.[Key] = @PhoneKey) AS Phone
            FROM Tenants t
            LEFT JOIN TenantBilling b ON b.TenantId = t.Id
            WHERE t.Id = @TenantId;
            """, new
        {
            TenantId = tenantId, PhoneCategory = TenantCompanyRecord.PhoneSettingCategory, PhoneKey = TenantCompanyRecord.PhoneSettingKey
        }, cancellationToken: ct)) ?? new CargoCompanyDto();

    public async Task<SavedBilty> CreateBiltyAsync(
        int tenantId, int? userId, Guid clientRequestId, SaveBiltyRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        // The number lock is taken first: a double click waits here and then finds the bilty the first click made.
        var number = await CargoNumberAllocator.NextBiltyNoAsync(conn, tx, tenantId, ct);
        var existing = await conn.QuerySingleOrDefaultAsync<BiltyRow>(new CommandDefinition(
            "SELECT Id, BiltyNo, Status, PackageCount, WeightKg FROM Cargo.Consignments WHERE TenantId = @TenantId AND ClientRequestId = @ClientRequestId;",
            new { TenantId = tenantId, ClientRequestId = clientRequestId }, tx, cancellationToken: ct));
        if (existing is not null) return new SavedBilty(existing.Id, existing.BiltyNo, IsNew: false);

        var (sender, receiver) = await PartiesAsync(conn, tx, tenantId, request, ct);
        var args = BiltyArgs(tenantId, userId, request, sender, receiver);
        args.Add("BiltyNo", number);
        args.Add("ClientRequestId", clientRequestId);
        // 128 random bits: the QR code must not let anyone guess the next bilty.
        args.Add("PublicCode", Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant());

        var id = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO Cargo.Consignments (
                TenantId, BiltyNo, PublicCode, ClientRequestId,
                SenderPartyId, SenderName, SenderPhone, SenderNtn, OriginCity, OriginAddress, OriginLatitude, OriginLongitude,
                ReceiverPartyId, ReceiverName, ReceiverPhone, ReceiverNtn, DestinationCity, DestinationAddress, DestinationLatitude, DestinationLongitude,
                CurrentPlace, CurrentLatitude, CurrentLongitude,
                Goods, Packing, PackageCount, WeightKg, GoodsValue, Reason, Freight, CurrencyCode, PaymentTerm, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @BiltyNo, @PublicCode, @ClientRequestId,
                @SenderId, @SenderName, @SenderPhone, @SenderNtn, @OriginCity, @OriginAddress, @OriginLatitude, @OriginLongitude,
                @ReceiverId, @ReceiverName, @ReceiverPhone, @ReceiverNtn, @DestinationCity, @DestinationAddress, @DestinationLatitude, @DestinationLongitude,
                @OriginPlace, @OriginLatitude, @OriginLongitude,
                @Goods, @Packing, @PackageCount, @WeightKg, @GoodsValue, @Reason, @Freight, @CurrencyCode, @PaymentTerm, @UserId);
            """, args, tx, cancellationToken: ct));

        await InsertPackagesAsync(conn, tx, tenantId, id, number, request.PackageCount, ct);
        await InsertEventAsync(conn, tx, tenantId, userId, id, null, BiltyEventType.Created, args.Get<string>("OriginPlace"), request.PackageCount, null, DateTime.UtcNow, ct);
        tx.Commit();
        return new SavedBilty(id, number, IsNew: true);
    }

    public async Task<bool> UpdateBiltyAsync(int tenantId, int? userId, int id, SaveBiltyRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var row = (await LockBiltiesAsync(conn, tx, tenantId, [id], ct)).SingleOrDefault();
        if (row is null) return false;
        if (row.Status != nameof(BiltyStatus.Waiting) || await HasTravelledAsync(conn, tx, tenantId, id, ct))
            throw new ConflictException("These goods have already been on a vehicle, so the bilty can no longer be changed.");

        var (sender, receiver) = await PartiesAsync(conn, tx, tenantId, request, ct);
        var args = BiltyArgs(tenantId, userId, request, sender, receiver);
        args.Add("Id", id);
        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Consignments SET
                SenderPartyId = @SenderId, SenderName = @SenderName, SenderPhone = @SenderPhone, SenderNtn = @SenderNtn,
                OriginCity = @OriginCity, OriginAddress = @OriginAddress, OriginLatitude = @OriginLatitude, OriginLongitude = @OriginLongitude,
                ReceiverPartyId = @ReceiverId, ReceiverName = @ReceiverName, ReceiverPhone = @ReceiverPhone, ReceiverNtn = @ReceiverNtn,
                DestinationCity = @DestinationCity, DestinationAddress = @DestinationAddress,
                DestinationLatitude = @DestinationLatitude, DestinationLongitude = @DestinationLongitude,
                CurrentPlace = @OriginPlace, CurrentLatitude = @OriginLatitude, CurrentLongitude = @OriginLongitude,
                Goods = @Goods, Packing = @Packing, PackageCount = @PackageCount, WeightKg = @WeightKg, GoodsValue = @GoodsValue,
                Reason = @Reason, Freight = @Freight, CurrencyCode = @CurrencyCode, PaymentTerm = @PaymentTerm,
                UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @Id;
            """, args, tx, cancellationToken: ct));

        if (row.PackageCount != request.PackageCount)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM Cargo.ConsignmentPackages WHERE TenantId = @TenantId AND ConsignmentId = @Id;",
                new { TenantId = tenantId, Id = id }, tx, cancellationToken: ct));
            await InsertPackagesAsync(conn, tx, tenantId, id, row.BiltyNo, request.PackageCount, ct);
        }

        await InsertEventAsync(conn, tx, tenantId, userId, id, null, BiltyEventType.Edited, null, request.PackageCount, null, DateTime.UtcNow, ct);
        tx.Commit();
        return true;
    }

    public async Task<bool> CancelBiltyAsync(int tenantId, int? userId, int id, string reason, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var row = (await LockBiltiesAsync(conn, tx, tenantId, [id], ct)).SingleOrDefault();
        if (row is null) return false;
        if (row.Status != nameof(BiltyStatus.Waiting))
            throw new ConflictException(row.Status switch
            {
                nameof(BiltyStatus.OnTheWay) => $"{row.BiltyNo} is on a vehicle. Take the goods off first.",
                nameof(BiltyStatus.Delivered) => $"{row.BiltyNo} is already delivered.",
                _ => $"{row.BiltyNo} is already cancelled."
            });

        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Consignments
            SET Status = N'Cancelled', CancelledAt = SYSUTCDATETIME(), CancelReason = @Reason, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @Id;
            """, new { TenantId = tenantId, Id = id, Reason = reason, UserId = userId }, tx, cancellationToken: ct));
        await InsertEventAsync(conn, tx, tenantId, userId, id, null, BiltyEventType.Cancelled, null, null, reason, DateTime.UtcNow, ct);
        tx.Commit();
        return true;
    }

    // ── Shared steps ────────────────────────────────────────────────────────

    private sealed record BiltyRow
    {
        public int Id { get; init; }
        public string BiltyNo { get; init; } = "";
        public string Status { get; init; } = "";
        public int PackageCount { get; init; }
        public decimal WeightKg { get; init; }
        public string CurrentPlace { get; init; } = "";
        public double? CurrentLatitude { get; init; }
        public double? CurrentLongitude { get; init; }
        public string DestinationCity { get; init; } = "";
        public string? DestinationAddress { get; init; }
        public double? DestinationLatitude { get; init; }
        public double? DestinationLongitude { get; init; }
    }

    internal static string Place(string? address, string city)
        => string.IsNullOrWhiteSpace(address) ? city : $"{address}, {city}";

    private static async Task<IReadOnlyList<BiltyRow>> LockBiltiesAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, IReadOnlyList<int> ids, CancellationToken ct)
        => (await conn.QueryAsync<BiltyRow>(new CommandDefinition("""
            SELECT Id, BiltyNo, Status, PackageCount, WeightKg, CurrentPlace, CurrentLatitude, CurrentLongitude,
                   DestinationCity, DestinationAddress, DestinationLatitude, DestinationLongitude
            FROM Cargo.Consignments WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
            WHERE TenantId = @TenantId AND Id IN @Ids
            ORDER BY Id;
            """, new { TenantId = tenantId, Ids = ids }, tx, cancellationToken: ct))).ToList();

    private static async Task<bool> HasTravelledAsync(IDbConnection conn, IDbTransaction tx, int tenantId, int biltyId, CancellationToken ct)
        => await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Cargo.LoadPackages WHERE TenantId = @TenantId AND ConsignmentId = @Id;",
            new { TenantId = tenantId, Id = biltyId }, tx, cancellationToken: ct)) > 0;

    private static async Task<(CargoPartyDto Sender, CargoPartyDto Receiver)> PartiesAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, SaveBiltyRequest request, CancellationToken ct)
    {
        var parties = (await conn.QueryAsync<CargoPartyDto>(new CommandDefinition("""
            SELECT Id, Name, Phone, City, Address, Ntn, Latitude, Longitude
            FROM Cargo.Parties WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN (@SenderId, @ReceiverId);
            """, new { TenantId = tenantId, request.SenderId, request.ReceiverId }, tx, cancellationToken: ct))).ToDictionary(p => p.Id);
        if (!parties.TryGetValue(request.SenderId, out var sender)) throw new NotFoundException("Sender", request.SenderId);
        if (!parties.TryGetValue(request.ReceiverId, out var receiver)) throw new NotFoundException("Receiver", request.ReceiverId);
        return (sender, receiver);
    }

    /// <summary>Names and addresses are copied: the bilty must keep saying what was printed.</summary>
    private static DynamicParameters BiltyArgs(int tenantId, int? userId, SaveBiltyRequest request, CargoPartyDto sender, CargoPartyDto receiver)
        => new(new
        {
            TenantId = tenantId,
            UserId = userId,
            request.SenderId,
            SenderName = sender.Name,
            SenderPhone = sender.Phone,
            SenderNtn = sender.Ntn,
            OriginCity = sender.City,
            OriginAddress = sender.Address,
            OriginLatitude = sender.Latitude,
            OriginLongitude = sender.Longitude,
            OriginPlace = Place(sender.Address, sender.City)[..Math.Min(300, Place(sender.Address, sender.City).Length)],
            request.ReceiverId,
            ReceiverName = receiver.Name,
            ReceiverPhone = receiver.Phone,
            ReceiverNtn = receiver.Ntn,
            DestinationCity = receiver.City,
            DestinationAddress = receiver.Address,
            DestinationLatitude = receiver.Latitude,
            DestinationLongitude = receiver.Longitude,
            request.Goods,
            request.Packing,
            request.PackageCount,
            request.WeightKg,
            request.GoodsValue,
            request.Reason,
            request.Freight,
            request.CurrencyCode,
            PaymentTerm = request.PaymentTerm.ToString()
        });

    private static Task InsertPackagesAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int biltyId, string biltyNo, int count, CancellationToken ct)
        => conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO Cargo.ConsignmentPackages (TenantId, ConsignmentId, PackageNo, Label)
            SELECT @TenantId, @BiltyId, n.No, CONCAT(@BiltyNo, N'-', CASE WHEN n.No < 1000 THEN RIGHT(CONCAT(N'00', n.No), 3) ELSE CAST(n.No AS NVARCHAR(10)) END)
            FROM (
                SELECT TOP (@Count) CAST(ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS INT) AS No
                FROM sys.all_columns a CROSS JOIN sys.all_columns b
            ) n;
            """, new { TenantId = tenantId, BiltyId = biltyId, BiltyNo = biltyNo, Count = count }, tx, cancellationToken: ct));

    private static Task InsertEventAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int? userId, int biltyId, int? loadId, BiltyEventType type,
        string? place, int? packages, string? note, DateTime occurredAt, CancellationToken ct)
        => conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO Cargo.ConsignmentEvents (TenantId, ConsignmentId, LoadId, EventType, Place, PackageCount, Note, OccurredAt, CreatedBy)
            VALUES (@TenantId, @BiltyId, @LoadId, @Type, @Place, @Packages, @Note, @OccurredAt, @UserId);
            """, new
        {
            TenantId = tenantId, BiltyId = biltyId, LoadId = loadId, Type = type.ToString(), Place = place,
            Packages = packages, Note = note, OccurredAt = occurredAt, UserId = userId
        }, tx, cancellationToken: ct));
}
