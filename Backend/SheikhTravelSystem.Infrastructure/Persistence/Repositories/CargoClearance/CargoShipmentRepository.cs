using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

public sealed class CargoShipmentRepository(IDbConnectionFactory dbFactory) : ICargoShipmentRepository
{
    private static string? MaskCnic(string? cnic, bool unmasked = false)
    {
        if (string.IsNullOrWhiteSpace(cnic)) return null;
        if (unmasked) return cnic;
        var trimmed = cnic.Trim();
        if (trimmed.Length <= 4) return "****";
        return new string('*', trimmed.Length - 4) + trimmed[^4..];
    }

    public async Task<CargoDashboardSummaryDto> GetDashboardSummaryAsync(int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT
                COUNT(1) AS TotalShipments,
                SUM(CASE WHEN Status IN (N'UnderAssessment', N'DutyPending', N'Examination') THEN 1 ELSE 0 END) AS PendingClearance,
                SUM(CASE WHEN Status IN (N'CargoReleased', N'DeliveryPending', N'OutForDelivery', N'Delivered') THEN 1 ELSE 0 END) AS ReleasedCargo,
                SUM(CASE WHEN Status = N'InTransit' THEN 1 ELSE 0 END) AS InTransitCount
            FROM Cargo.Shipments
            WHERE TenantId = @TenantId AND IsDeleted = 0;

            SELECT COUNT(1)
            FROM Cargo.FollowUpTasks
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Status IN (N'Open', N'InProgress');

            SELECT COUNT(1)
            FROM Cargo.Importers
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1;
            """;

        using var multi = await conn.QueryMultipleAsync(new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        var counts = await multi.ReadFirstAsync<(int TotalShipments, int? PendingClearance, int? ReleasedCargo, int? InTransitCount)>();
        var openTasks = await multi.ReadFirstAsync<int>();
        var activeImporters = await multi.ReadFirstAsync<int>();

        return new CargoDashboardSummaryDto
        {
            TotalShipments = counts.TotalShipments,
            PendingClearance = counts.PendingClearance ?? 0,
            ReleasedCargo = counts.ReleasedCargo ?? 0,
            InTransitCount = counts.InTransitCount ?? 0,
            OpenFollowUpTasks = openTasks,
            ActiveImporters = activeImporters,
            WindowLabel = "All time"
        };
    }

    public async Task<IReadOnlyList<CargoImporterDto>> GetImportersAsync(
        int tenantId, string? search, bool? isActive, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) Id, ImporterCode, CompanyName, ContactPerson, NTN AS Ntn, STRN AS Strn,
                   CNIC, Email, Mobile, WhatsApp, Address, City, Country, CustomerType,
                   CreditLimit, CurrencyCode, PaymentTermsDays, IsActive, CreatedAt
            FROM Cargo.Importers
            WHERE TenantId = @TenantId AND IsDeleted = 0
              AND (@IsActive IS NULL OR IsActive = @IsActive)
              AND (@Pattern IS NULL OR CompanyName LIKE @Pattern OR ImporterCode LIKE @Pattern OR NTN LIKE @Pattern)
            ORDER BY CompanyName;
            """;

        var pattern = CargoSql.ToLikePattern(search);
        var rows = await conn.QueryAsync<ImporterRow>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, IsActive = isActive, Pattern = pattern, Limit = CargoSql.DefaultListLimit },
            cancellationToken: ct));

        return rows.Select(r => MapImporter(r, includeUnmaskedPii: false)).ToList();
    }

    public async Task<CargoImporterDto?> GetImporterByIdAsync(
        int tenantId, int id, bool includeUnmaskedPii, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, ImporterCode, CompanyName, ContactPerson, NTN AS Ntn, STRN AS Strn,
                   CNIC, Email, Mobile, WhatsApp, Address, City, Country, CustomerType,
                   CreditLimit, CurrencyCode, PaymentTermsDays, IsActive, CreatedAt
            FROM Cargo.Importers
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0;
            """;

        var r = await conn.QueryFirstOrDefaultAsync<ImporterRow>(new CommandDefinition(
            sql, new { TenantId = tenantId, Id = id }, cancellationToken: ct));

        return r is null ? null : MapImporter(r, includeUnmaskedPii);
    }

    public Task<int> CreateImporterAsync(
        int tenantId, int? userId, CreateCargoImporterRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            const string sql = """
                INSERT INTO Cargo.Importers (
                    TenantId, ImporterCode, CompanyName, ContactPerson, NTN, STRN, CNIC,
                    Email, Mobile, WhatsApp, Address, City, Country, CustomerType,
                    CreditLimit, CurrencyCode, PaymentTermsDays, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @ImporterCode, @CompanyName, @ContactPerson, @Ntn, @Strn, @Cnic,
                    @Email, @Mobile, @WhatsApp, @Address, @City, @Country, @CustomerType,
                    @CreditLimit, @CurrencyCode, @PaymentTermsDays, @UserId);
                """;

            return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
            {
                TenantId = tenantId,
                request.ImporterCode,
                request.CompanyName,
                request.ContactPerson,
                request.Ntn,
                request.Strn,
                request.Cnic,
                request.Email,
                request.Mobile,
                request.WhatsApp,
                request.Address,
                request.City,
                request.Country,
                request.CustomerType,
                request.CreditLimit,
                request.CurrencyCode,
                request.PaymentTermsDays,
                UserId = userId
            }, cancellationToken: ct));
        }, $"Importer code '{request.ImporterCode}' already exists.");

    public async Task<bool> UpdateImporterAsync(
        int tenantId,
        int id,
        int? userId,
        bool canManageFinance,
        UpdateCargoImporterRequest request,
        CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Cargo.Importers
            SET CompanyName = @CompanyName,
                ContactPerson = @ContactPerson,
                NTN = @Ntn,
                STRN = @Strn,
                CNIC = COALESCE(NULLIF(@Cnic, N''), CNIC),
                Email = @Email,
                Mobile = @Mobile,
                WhatsApp = @WhatsApp,
                Address = @Address,
                City = @City,
                Country = @Country,
                CustomerType = @CustomerType,
                CreditLimit = CASE WHEN @CanManageFinance = 1 THEN @CreditLimit ELSE CreditLimit END,
                CurrencyCode = @CurrencyCode,
                PaymentTermsDays = @PaymentTermsDays,
                IsActive = @IsActive,
                UpdatedAt = SYSUTCDATETIME(),
                UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            Id = id,
            UserId = userId,
            CanManageFinance = canManageFinance,
            request.CompanyName,
            request.ContactPerson,
            request.Ntn,
            request.Strn,
            request.Cnic,
            request.Email,
            request.Mobile,
            request.WhatsApp,
            request.Address,
            request.City,
            request.Country,
            request.CustomerType,
            request.CreditLimit,
            request.CurrencyCode,
            request.PaymentTermsDays,
            request.IsActive
        }, cancellationToken: ct));

        return rows > 0;
    }

    public async Task<bool> SoftDeleteImporterAsync(int tenantId, int id, int? userId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Cargo.Importers
            SET IsDeleted = 1, IsActive = 0, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, Id = id, UserId = userId }, cancellationToken: ct));
        return rows > 0;
    }

    public async Task<IReadOnlyList<CargoPswAuthorizationDto>> GetPswAuthorizationsAsync(
        int tenantId, int? importerId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) p.Id, p.ImporterId, i.CompanyName AS ImporterName, p.PswTraderId,
                   p.ClearingAgentNtn, p.AuthorizationRef, p.ValidFrom, p.ValidTo, p.Status, p.Notes
            FROM Cargo.PswAuthorizations p
            INNER JOIN Cargo.Importers i ON i.Id = p.ImporterId AND i.TenantId = p.TenantId
            WHERE p.TenantId = @TenantId
              AND (@ImporterId IS NULL OR p.ImporterId = @ImporterId)
            ORDER BY p.ValidFrom DESC, p.Id DESC;
            """;

        var rows = await conn.QueryAsync<CargoPswAuthorizationDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, ImporterId = importerId, Limit = CargoSql.DefaultListLimit }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<int> CreatePswAuthorizationAsync(
        int tenantId, int? userId, CreateCargoPswAuthRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Cargo.Importers WHERE TenantId = @TenantId AND Id = @ImporterId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.ImporterId },
            "Importer",
            request.ImporterId,
            ct: ct);

        const string sql = """
            INSERT INTO Cargo.PswAuthorizations (
                TenantId, ImporterId, PswTraderId, ClearingAgentNtn, AuthorizationRef, ValidFrom, ValidTo, Status, Notes, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @ImporterId, @PswTraderId, @ClearingAgentNtn, @AuthorizationRef, @ValidFrom, @ValidTo, N'Active', @Notes, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.ImporterId,
            request.PswTraderId,
            request.ClearingAgentNtn,
            request.AuthorizationRef,
            request.ValidFrom,
            request.ValidTo,
            request.Notes,
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<CargoShipmentListDto>> GetShipmentsAsync(
        int tenantId,
        string? status,
        string? transportMode,
        int? importerId,
        DateTime? fromDate,
        DateTime? toDate,
        string? search,
        CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) s.Id, s.ShipmentNo, s.ImporterId, i.CompanyName AS ImporterName,
                   s.TransportMode, s.OriginCity, s.OriginCountry, s.DestinationCity,
                   s.AwbNumber, s.BlNumber, s.RoadConsignmentNo, s.PackageCount,
                   s.GrossWeight, s.BookingDate, s.EstimatedArrival, s.Status,
                   s.CurrencyCode, s.CreatedAt
            FROM Cargo.Shipments s
            INNER JOIN Cargo.Importers i ON i.Id = s.ImporterId AND i.TenantId = s.TenantId
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
              AND (@Status IS NULL OR s.Status = @Status)
              AND (@TransportMode IS NULL OR s.TransportMode = @TransportMode)
              AND (@ImporterId IS NULL OR s.ImporterId = @ImporterId)
              AND (@FromDate IS NULL OR s.BookingDate >= @FromDate)
              AND (@ToDate IS NULL OR s.BookingDate <= @ToDate)
              AND (@Pattern IS NULL OR s.ShipmentNo LIKE @Pattern OR s.AwbNumber LIKE @Pattern OR s.BlNumber LIKE @Pattern OR i.CompanyName LIKE @Pattern)
            ORDER BY s.BookingDate DESC, s.Id DESC;
            """;

        var list = await conn.QueryAsync<CargoShipmentListDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            TransportMode = string.IsNullOrWhiteSpace(transportMode) ? null : transportMode.Trim(),
            ImporterId = importerId,
            FromDate = fromDate?.Date,
            ToDate = toDate?.Date,
            Pattern = CargoSql.ToLikePattern(search),
            Limit = CargoSql.DefaultListLimit
        }, cancellationToken: ct));

        return list.ToList();
    }

    public async Task<CargoShipmentDetailDto?> GetShipmentByIdAsync(int tenantId, int id, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT s.Id, s.ShipmentNo, s.ImporterId, i.CompanyName AS ImporterName,
                   s.TransportMode, s.OriginCity, s.OriginCountry, s.DestinationCity,
                   s.AwbNumber, s.BlNumber, s.RoadConsignmentNo, s.PackageCount,
                   s.GrossWeight, s.BookingDate, s.EstimatedArrival, s.Status,
                   s.CurrencyCode, s.CreatedAt,
                   s.CargoDescription, s.FreightPartnerName, s.NetWeight, s.VolumeCbm,
                   s.ActualArrival, s.BranchId, s.AssignedAgentUserId, s.Notes
            FROM Cargo.Shipments s
            INNER JOIN Cargo.Importers i ON i.Id = s.ImporterId AND i.TenantId = s.TenantId
            WHERE s.TenantId = @TenantId AND s.Id = @Id AND s.IsDeleted = 0;

            SELECT Id, PackageType, Quantity, WeightKg, VolumeCbm, MarksAndNumbers, Description
            FROM Cargo.CargoPackages
            WHERE TenantId = @TenantId AND ShipmentId = @Id
            ORDER BY Id;

            SELECT Id, PreviousStatus, NewStatus, Remarks, Location, Source, EventDate, UpdatedBy
            FROM Cargo.ShipmentTracking
            WHERE TenantId = @TenantId AND ShipmentId = @Id
            ORDER BY EventDate DESC, Id DESC;

            SELECT Id, DocumentType, FileName, MimeType, SizeBytes, VerificationStatus, RejectionRemarks, ExpiryDate, CreatedAt
            FROM Cargo.ShipmentDocuments
            WHERE TenantId = @TenantId AND ShipmentId = @Id AND IsDeleted = 0
            ORDER BY CreatedAt DESC;

            SELECT t.Id, t.ShipmentId, s.ShipmentNo, t.TaskTitle, t.TargetParty, t.AssignedToUserId,
                   t.Priority, t.DueDate, t.Status, t.Remarks, t.CreatedAt
            FROM Cargo.FollowUpTasks t
            INNER JOIN Cargo.Shipments s ON s.Id = t.ShipmentId AND s.TenantId = t.TenantId
            WHERE t.TenantId = @TenantId AND t.ShipmentId = @Id AND t.IsDeleted = 0
            ORDER BY t.CreatedAt DESC;
            """;

        using var multi = await conn.QueryMultipleAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, Id = id }, cancellationToken: ct));

        var header = await multi.ReadFirstOrDefaultAsync<ShipmentHeaderRow>();
        if (header is null) return null;

        var packages = (await multi.ReadAsync<CargoPackageDto>()).ToList();
        var tracking = (await multi.ReadAsync<CargoTrackingEventDto>()).ToList();
        var docs = (await multi.ReadAsync<CargoDocumentDto>()).ToList();
        var tasks = (await multi.ReadAsync<CargoFollowUpTaskDto>()).ToList();

        return new CargoShipmentDetailDto
        {
            Summary = new CargoShipmentListDto
            {
                Id = header.Id,
                ShipmentNo = header.ShipmentNo,
                ImporterId = header.ImporterId,
                ImporterName = header.ImporterName,
                TransportMode = header.TransportMode,
                OriginCity = header.OriginCity,
                OriginCountry = header.OriginCountry,
                DestinationCity = header.DestinationCity,
                AwbNumber = header.AwbNumber,
                BlNumber = header.BlNumber,
                RoadConsignmentNo = header.RoadConsignmentNo,
                PackageCount = header.PackageCount,
                GrossWeight = header.GrossWeight,
                BookingDate = header.BookingDate,
                EstimatedArrival = header.EstimatedArrival,
                Status = header.Status,
                CurrencyCode = header.CurrencyCode,
                CreatedAt = header.CreatedAt
            },
            CargoDescription = header.CargoDescription,
            FreightPartnerName = header.FreightPartnerName,
            NetWeight = header.NetWeight,
            VolumeCbm = header.VolumeCbm,
            ActualArrival = header.ActualArrival,
            BranchId = header.BranchId,
            AssignedAgentUserId = header.AssignedAgentUserId,
            Notes = header.Notes,
            Packages = packages,
            TrackingHistory = tracking,
            Documents = docs,
            FollowUpTasks = tasks
        };
    }

    public async Task<bool> ShipmentExistsAsync(int tenantId, int shipmentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var count = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Cargo.Shipments WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0;",
            new { TenantId = tenantId, Id = shipmentId },
            cancellationToken: ct));
        return count > 0;
    }

    public Task<int> CreateShipmentAsync(
        int tenantId, int? userId, CreateCargoShipmentRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            conn.Open();
            using var tx = conn.BeginTransaction();

            await CargoSql.EnsureRecordExistsAsync(
                conn,
                "SELECT COUNT(1) FROM Cargo.Importers WHERE TenantId = @TenantId AND Id = @ImporterId AND IsDeleted = 0;",
                new { TenantId = tenantId, request.ImporterId },
                "Importer",
                request.ImporterId,
                tx,
                ct);

            var shipmentNo = await CargoNumberAllocator.NextAsync(
                conn, tx, tenantId, CargoNumberAllocator.Kind.Shipment, DateTime.UtcNow, ct);

            const string insertSql = """
                INSERT INTO Cargo.Shipments (
                    TenantId, ShipmentNo, ImporterId, BranchId, TransportMode, CargoDescription,
                    OriginCountry, OriginCity, DestinationCity, AwbNumber, BlNumber, RoadConsignmentNo,
                    FreightPartnerName, GrossWeight, NetWeight, VolumeCbm, PackageCount,
                    BookingDate, EstimatedArrival, Status, CurrencyCode, Notes, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @ShipmentNo, @ImporterId, @BranchId, @TransportMode, @CargoDescription,
                    @OriginCountry, @OriginCity, @DestinationCity, @AwbNumber, @BlNumber, @RoadConsignmentNo,
                    @FreightPartnerName, @GrossWeight, @NetWeight, @VolumeCbm, @PackageCount,
                    @BookingDate, @EstimatedArrival, N'BookingConfirmed', @CurrencyCode, @Notes, @UserId);
                """;

            var shipmentId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertSql, new
            {
                TenantId = tenantId,
                ShipmentNo = shipmentNo,
                request.ImporterId,
                request.BranchId,
                TransportMode = request.TransportMode.ToString(),
                request.CargoDescription,
                request.OriginCountry,
                request.OriginCity,
                request.DestinationCity,
                request.AwbNumber,
                request.BlNumber,
                request.RoadConsignmentNo,
                request.FreightPartnerName,
                request.GrossWeight,
                request.NetWeight,
                request.VolumeCbm,
                request.PackageCount,
                request.BookingDate,
                request.EstimatedArrival,
                request.CurrencyCode,
                request.Notes,
                UserId = userId
            }, tx, cancellationToken: ct));

            if (request.Packages.Count > 0)
            {
                const string pkgSql = """
                    INSERT INTO Cargo.CargoPackages (TenantId, ShipmentId, PackageType, Quantity, WeightKg, VolumeCbm, MarksAndNumbers, Description)
                    VALUES (@TenantId, @ShipmentId, @PackageType, @Quantity, @WeightKg, @VolumeCbm, @MarksAndNumbers, @Description);
                    """;
                foreach (var p in request.Packages)
                {
                    await conn.ExecuteAsync(new CommandDefinition(pkgSql, new
                    {
                        TenantId = tenantId,
                        ShipmentId = shipmentId,
                        p.PackageType,
                        p.Quantity,
                        p.WeightKg,
                        p.VolumeCbm,
                        p.MarksAndNumbers,
                        p.Description
                    }, tx, cancellationToken: ct));
                }
            }

            await conn.ExecuteAsync(new CommandDefinition("""
                INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Location, Source, UpdatedBy)
                VALUES (@TenantId, @ShipmentId, NULL, N'BookingConfirmed', N'Shipment booking created', @Location, N'Web', @UserId);
                """,
                new { TenantId = tenantId, ShipmentId = shipmentId, Location = request.OriginCity, UserId = userId },
                tx, cancellationToken: ct));

            tx.Commit();
            return shipmentId;
        }, "Duplicate shipment number generated. Please retry.");

    public async Task<bool> AddTrackingEventAsync(
        int tenantId, int shipmentId, int? userId, AddCargoTrackingEventRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var currentStatus = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT Status FROM Cargo.Shipments WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0;",
            new { TenantId = tenantId, Id = shipmentId }, tx, cancellationToken: ct));

        if (currentStatus is null) return false;

        var current = Enum.Parse<CargoShipmentStatus>(currentStatus, ignoreCase: true);
        if (current == CargoShipmentStatus.Cancelled)
            throw new ConflictException("Cannot update status of a cancelled shipment.");
        if (current == CargoShipmentStatus.Delivered)
            throw new ConflictException("This shipment is already delivered.");

        // A hold must not be a way around the order: judge the move from the status before the hold.
        if (current == CargoShipmentStatus.OnHold)
        {
            var beforeHold = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition("""
                SELECT TOP 1 PreviousStatus FROM Cargo.ShipmentTracking
                WHERE TenantId = @TenantId AND ShipmentId = @Id AND NewStatus = N'OnHold'
                  AND PreviousStatus IS NOT NULL AND PreviousStatus <> N'OnHold'
                ORDER BY Id DESC;
                """,
                new { TenantId = tenantId, Id = shipmentId }, tx, cancellationToken: ct));
            if (request.NewStatus != CargoShipmentStatus.OnHold
                && Enum.TryParse<CargoShipmentStatus>(beforeHold, ignoreCase: true, out var earlier))
                current = earlier;
        }

        if (!CargoShipmentStatusRules.CanMove(current, request.NewStatus))
            throw new ConflictException($"A shipment cannot go from {current} to {request.NewStatus}.");
        if (CargoShipmentStatusRules.NeedsRelease(request.NewStatus))
            await CargoSql.EnsureNoUnpaidDutyAsync(conn, tx, tenantId, shipmentId, ct);

        var newStatus = request.NewStatus.ToString();

        await conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Location, Source, UpdatedBy)
            VALUES (@TenantId, @ShipmentId, @PreviousStatus, @NewStatus, @Remarks, @Location, @Source, @UserId);

            UPDATE Cargo.Shipments
            SET Status = @NewStatus,
                ActualArrival = CASE WHEN @NewStatus = N'Arrived' AND ActualArrival IS NULL THEN SYSUTCDATETIME() ELSE ActualArrival END,
                UpdatedAt = SYSUTCDATETIME(),
                UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;
            """,
            new
            {
                TenantId = tenantId,
                ShipmentId = shipmentId,
                PreviousStatus = currentStatus,
                NewStatus = newStatus,
                request.Remarks,
                request.Location,
                request.Source,
                UserId = userId
            }, tx, cancellationToken: ct));

        tx.Commit();
        return true;
    }

    public async Task<CargoPortalTrackingDto?> TrackShipmentByNumberAsync(
        int tenantId, string shipmentNo, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT s.Id, s.ShipmentNo, i.CompanyName AS ImporterName, s.TransportMode,
                   s.OriginCity, s.DestinationCity, s.Status, s.EstimatedArrival,
                   s.PackageCount, s.GrossWeight
            FROM Cargo.Shipments s
            INNER JOIN Cargo.Importers i ON i.Id = s.ImporterId AND i.TenantId = s.TenantId
            WHERE s.TenantId = @TenantId AND s.ShipmentNo = @ShipmentNo AND s.IsDeleted = 0;
            """;

        var header = await conn.QueryFirstOrDefaultAsync<PortalHeaderRow>(
            new CommandDefinition(sql, new { TenantId = tenantId, ShipmentNo = shipmentNo }, cancellationToken: ct));
        if (header is null) return null;

        const string timelineSql = """
            SELECT Id, PreviousStatus, NewStatus, Remarks, Location, Source, EventDate, UpdatedBy
            FROM Cargo.ShipmentTracking
            WHERE TenantId = @TenantId AND ShipmentId = @ShipmentId
            ORDER BY EventDate DESC, Id DESC;
            """;

        var timeline = (await conn.QueryAsync<CargoTrackingEventDto>(
            new CommandDefinition(timelineSql, new { TenantId = tenantId, ShipmentId = header.Id }, cancellationToken: ct))).ToList();

        return new CargoPortalTrackingDto
        {
            ShipmentNo = header.ShipmentNo,
            ImporterName = header.ImporterName,
            TransportMode = header.TransportMode,
            OriginCity = header.OriginCity,
            DestinationCity = header.DestinationCity,
            Status = header.Status,
            EstimatedArrival = header.EstimatedArrival,
            PackageCount = header.PackageCount,
            GrossWeight = header.GrossWeight,
            Timeline = timeline
        };
    }

    public async Task<IReadOnlyList<CargoFollowUpTaskDto>> GetFollowUpTasksAsync(
        int tenantId, int? shipmentId, string? status, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) t.Id, t.ShipmentId, s.ShipmentNo, t.TaskTitle, t.TargetParty, t.AssignedToUserId,
                   t.Priority, t.DueDate, t.Status, t.Remarks, t.CreatedAt
            FROM Cargo.FollowUpTasks t
            INNER JOIN Cargo.Shipments s ON s.Id = t.ShipmentId AND s.TenantId = t.TenantId
            WHERE t.TenantId = @TenantId AND t.IsDeleted = 0
              AND (@ShipmentId IS NULL OR t.ShipmentId = @ShipmentId)
              AND (@Status IS NULL OR t.Status = @Status)
            ORDER BY CASE t.Priority WHEN N'Urgent' THEN 1 WHEN N'High' THEN 2 WHEN N'Medium' THEN 3 ELSE 4 END, t.DueDate ASC;
            """;

        var rows = await conn.QueryAsync<CargoFollowUpTaskDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            ShipmentId = shipmentId,
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            Limit = CargoSql.DefaultListLimit
        }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<int> CreateFollowUpTaskAsync(
        int tenantId, int? userId, CreateCargoFollowUpTaskRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Cargo.Shipments WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.ShipmentId },
            "Shipment",
            request.ShipmentId,
            ct: ct);

        const string sql = """
            INSERT INTO Cargo.FollowUpTasks (TenantId, ShipmentId, TaskTitle, TargetParty, AssignedToUserId, Priority, DueDate, Remarks, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @ShipmentId, @TaskTitle, @TargetParty, @AssignedToUserId, @Priority, @DueDate, @Remarks, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.ShipmentId,
            request.TaskTitle,
            request.TargetParty,
            request.AssignedToUserId,
            Priority = request.Priority.ToString(),
            request.DueDate,
            request.Remarks,
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<bool> UpdateFollowUpTaskStatusAsync(
        int tenantId, int taskId, string status, string? remarks, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Cargo.FollowUpTasks
            SET Status = @Status,
                Remarks = COALESCE(@Remarks, Remarks),
                CompletedAt = CASE WHEN @Status = N'Completed' THEN SYSUTCDATETIME() ELSE CompletedAt END
            WHERE TenantId = @TenantId AND Id = @TaskId AND IsDeleted = 0;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            TaskId = taskId,
            Status = status,
            Remarks = remarks
        }, cancellationToken: ct));

        return rows > 0;
    }

    public async Task<IReadOnlyList<CargoDemurrageRecordDto>> GetDemurrageRecordsAsync(
        int tenantId, string? status, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) d.Id, d.ShipmentId, s.ShipmentNo, d.PortOrAirport, d.FreeDays,
                   d.ArrivedAt, d.FreeDaysExpiry, d.DailyRate, d.CurrencyCode,
                   CASE
                       WHEN d.Status = N'Active' AND SYSUTCDATETIME() > d.FreeDaysExpiry
                       THEN DATEDIFF(DAY, d.FreeDaysExpiry, SYSUTCDATETIME()) * d.DailyRate
                       ELSE d.AccruedAmount
                   END AS AccruedAmount,
                   d.Status, d.Remarks
            FROM Cargo.DemurrageRecords d
            INNER JOIN Cargo.Shipments s ON s.Id = d.ShipmentId AND s.TenantId = d.TenantId AND s.IsDeleted = 0
            WHERE d.TenantId = @TenantId
              AND (@Status IS NULL OR d.Status = @Status)
            ORDER BY d.FreeDaysExpiry ASC;
            """;

        var rows = await conn.QueryAsync<CargoDemurrageRecordDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            Limit = CargoSql.DefaultListLimit
        }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<int> CreateDemurrageRecordAsync(
        int tenantId, int? userId, CreateCargoDemurrageRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Cargo.Shipments WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.ShipmentId },
            "Shipment",
            request.ShipmentId,
            ct: ct);

        var expiry = request.ArrivedAt.AddDays(request.FreeDays);
        var overdueDays = Math.Max(0, (DateTime.UtcNow.Date - expiry.Date).Days);
        var accrued = overdueDays * request.DailyRate;

        const string sql = """
            INSERT INTO Cargo.DemurrageRecords (
                TenantId, ShipmentId, PortOrAirport, FreeDays, ArrivedAt, FreeDaysExpiry,
                DailyRate, CurrencyCode, AccruedAmount, Status, Remarks, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @ShipmentId, @PortOrAirport, @FreeDays, @ArrivedAt, @FreeDaysExpiry,
                @DailyRate, @CurrencyCode, @AccruedAmount, N'Active', @Remarks, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.ShipmentId,
            request.PortOrAirport,
            request.FreeDays,
            request.ArrivedAt,
            FreeDaysExpiry = expiry,
            request.DailyRate,
            request.CurrencyCode,
            AccruedAmount = accrued,
            request.Remarks,
            UserId = userId
        }, cancellationToken: ct));
    }

    private static CargoImporterDto MapImporter(ImporterRow r, bool includeUnmaskedPii) => new()
    {
        Id = r.Id,
        ImporterCode = r.ImporterCode,
        CompanyName = r.CompanyName,
        ContactPerson = r.ContactPerson,
        Ntn = r.Ntn,
        Strn = r.Strn,
        MaskedCnic = MaskCnic(r.CNIC, includeUnmaskedPii),
        Email = r.Email,
        Mobile = r.Mobile,
        WhatsApp = r.WhatsApp,
        Address = r.Address,
        City = r.City,
        Country = r.Country,
        CustomerType = r.CustomerType,
        CreditLimit = r.CreditLimit,
        CurrencyCode = r.CurrencyCode,
        PaymentTermsDays = r.PaymentTermsDays,
        IsActive = r.IsActive,
        CreatedAt = r.CreatedAt
    };

    private sealed class ImporterRow
    {
        public int Id { get; init; }
        public string ImporterCode { get; init; } = string.Empty;
        public string CompanyName { get; init; } = string.Empty;
        public string? ContactPerson { get; init; }
        public string? Ntn { get; init; }
        public string? Strn { get; init; }
        public string? CNIC { get; init; }
        public string? Email { get; init; }
        public string? Mobile { get; init; }
        public string? WhatsApp { get; init; }
        public string? Address { get; init; }
        public string? City { get; init; }
        public string Country { get; init; } = "Pakistan";
        public string CustomerType { get; init; } = "Company";
        public decimal CreditLimit { get; init; }
        public string CurrencyCode { get; init; } = "PKR";
        public int PaymentTermsDays { get; init; }
        public bool IsActive { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private sealed class ShipmentHeaderRow
    {
        public int Id { get; init; }
        public string ShipmentNo { get; init; } = string.Empty;
        public int ImporterId { get; init; }
        public string ImporterName { get; init; } = string.Empty;
        public string TransportMode { get; init; } = string.Empty;
        public string? OriginCity { get; init; }
        public string? OriginCountry { get; init; }
        public string DestinationCity { get; init; } = string.Empty;
        public string? AwbNumber { get; init; }
        public string? BlNumber { get; init; }
        public string? RoadConsignmentNo { get; init; }
        public int PackageCount { get; init; }
        public decimal? GrossWeight { get; init; }
        public DateTime BookingDate { get; init; }
        public DateTime? EstimatedArrival { get; init; }
        public string Status { get; init; } = string.Empty;
        public string CurrencyCode { get; init; } = "PKR";
        public DateTime CreatedAt { get; init; }
        public string? CargoDescription { get; init; }
        public string? FreightPartnerName { get; init; }
        public decimal? NetWeight { get; init; }
        public decimal? VolumeCbm { get; init; }
        public DateTime? ActualArrival { get; init; }
        public int? BranchId { get; init; }
        public int? AssignedAgentUserId { get; init; }
        public string? Notes { get; init; }
    }

    private sealed record PortalHeaderRow(
        int Id, string ShipmentNo, string ImporterName, string TransportMode,
        string? OriginCity, string DestinationCity, string Status, DateTime? EstimatedArrival,
        int PackageCount, decimal? GrossWeight);
}
