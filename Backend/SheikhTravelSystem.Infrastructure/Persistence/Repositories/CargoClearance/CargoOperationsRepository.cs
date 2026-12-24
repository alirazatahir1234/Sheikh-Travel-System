using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

public sealed class CargoOperationsRepository(IDbConnectionFactory dbFactory) : ICargoOperationsRepository
{
    public async Task<IReadOnlyList<CargoWarehouseReceiptDto>> GetWarehouseReceiptsAsync(
        int tenantId, int? shipmentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) w.Id, w.ShipmentId, s.ShipmentNo, w.WarehouseName, w.StorageLocation,
                   w.ReceivedPackages, w.DamagedPackages, w.ShortPackages, w.ConditionNotes,
                   w.HandedOverTo, w.HandedOverAt, w.Status, w.ReceivedAt
            FROM Cargo.WarehouseReceipts w
            INNER JOIN Cargo.Shipments s ON s.Id = w.ShipmentId AND s.TenantId = w.TenantId AND s.IsDeleted = 0
            WHERE w.TenantId = @TenantId
              AND (@ShipmentId IS NULL OR w.ShipmentId = @ShipmentId)
            ORDER BY w.ReceivedAt DESC, w.Id DESC;
            """;

        var rows = await conn.QueryAsync<CargoWarehouseReceiptDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, ShipmentId = shipmentId, Limit = CargoSql.DefaultListLimit }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<int> CreateWarehouseReceiptAsync(
        int tenantId, int? userId, CreateCargoWarehouseReceiptRequest request, CancellationToken ct = default)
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
            INSERT INTO Cargo.WarehouseReceipts (
                TenantId, ShipmentId, WarehouseName, StorageLocation, ReceivedPackages,
                DamagedPackages, ShortPackages, ConditionNotes, Status, ReceivedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @ShipmentId, @WarehouseName, @StorageLocation, @ReceivedPackages,
                @DamagedPackages, @ShortPackages, @ConditionNotes, N'Stored', @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.ShipmentId,
            request.WarehouseName,
            request.StorageLocation,
            request.ReceivedPackages,
            request.DamagedPackages,
            request.ShortPackages,
            request.ConditionNotes,
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<bool> HandoverWarehouseReceiptAsync(
        int tenantId, int receiptId, string handedOverTo, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Cargo.WarehouseReceipts
            SET HandedOverTo = @HandedOverTo,
                HandedOverAt = SYSUTCDATETIME(),
                Status = N'HandedOver'
            WHERE TenantId = @TenantId AND Id = @ReceiptId;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, ReceiptId = receiptId, HandedOverTo = handedOverTo }, cancellationToken: ct));
        return rows > 0;
    }

    public async Task<IReadOnlyList<CargoDeliveryDto>> GetDeliveriesByShipmentAsync(
        int tenantId, int shipmentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, ShipmentId, DeliveryAddress, City, VehicleNo, DriverName, DriverPhone,
                   ScheduledDate, DispatchedAt, DeliveredAt, ReceivedBy, Status, Remarks
            FROM Cargo.Deliveries
            WHERE TenantId = @TenantId AND ShipmentId = @ShipmentId
            ORDER BY Id DESC;
            """;

        var rows = await conn.QueryAsync<CargoDeliveryDto>(new CommandDefinition(
            sql, new { TenantId = tenantId, ShipmentId = shipmentId }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<int> ScheduleDeliveryAsync(
        int tenantId, int? userId, ScheduleCargoDeliveryRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var prevStatus = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT Status FROM Cargo.Shipments WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.ShipmentId }, tx, cancellationToken: ct));

        if (prevStatus is null)
            throw new NotFoundException("Shipment", request.ShipmentId);

        if (string.Equals(prevStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Cannot schedule delivery for a cancelled shipment.");

        const string insertDel = """
            INSERT INTO Cargo.Deliveries (
                TenantId, ShipmentId, DeliveryAddress, City, VehicleNo, DriverName, DriverPhone, ScheduledDate, Status, Remarks, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @ShipmentId, @DeliveryAddress, @City, @VehicleNo, @DriverName, @DriverPhone, @ScheduledDate, N'Scheduled', @Remarks, @UserId);
            """;

        var id = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertDel, new
        {
            TenantId = tenantId,
            request.ShipmentId,
            request.DeliveryAddress,
            request.City,
            request.VehicleNo,
            request.DriverName,
            request.DriverPhone,
            request.ScheduledDate,
            request.Remarks,
            UserId = userId
        }, tx, cancellationToken: ct));

        // A truck may be booked before customs lets the goods go; the shipment itself waits for the release.
        if (!string.Equals(prevStatus, "Delivered", StringComparison.OrdinalIgnoreCase)
            && await IsReleasedAsync(conn, tx, tenantId, request.ShipmentId, ct))
        {
            await conn.ExecuteAsync(new CommandDefinition("""
                UPDATE Cargo.Shipments SET Status = N'DeliveryPending', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;

                INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Location, Source, UpdatedBy)
                VALUES (@TenantId, @ShipmentId, @PreviousStatus, N'DeliveryPending', N'Local delivery scheduled', @City, N'Web', @UserId);
                """,
                new { TenantId = tenantId, request.ShipmentId, PreviousStatus = prevStatus, request.City, UserId = userId },
                tx, cancellationToken: ct));
        }

        tx.Commit();
        return id;
    }

    /// <summary>True when no customs declaration on the shipment is still waiting for its release.</summary>
    private static async Task<bool> IsReleasedAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int shipmentId, CancellationToken ct)
        => await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM Customs.Declarations
            WHERE TenantId = @TenantId AND ShipmentId = @ShipmentId AND IsDeleted = 0
              AND Status NOT IN (N'Released', N'Cancelled');
            """,
            new { TenantId = tenantId, ShipmentId = shipmentId }, tx, cancellationToken: ct)) == 0;

    private static async Task EnsureReleasedAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int shipmentId, CancellationToken ct)
    {
        if (!await IsReleasedAsync(conn, tx, tenantId, shipmentId, ct))
            throw new ConflictException("Customs has not released this shipment yet.");
    }

    public async Task<bool> CompleteDeliveryAsync(
        int tenantId, int deliveryId, int? userId, CompleteCargoDeliveryRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var delivery = await conn.QuerySingleOrNullAsync<(int ShipmentId, string Status)>(new CommandDefinition(
            "SELECT ShipmentId, Status FROM Cargo.Deliveries WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @DeliveryId;",
            new { TenantId = tenantId, DeliveryId = deliveryId }, tx, cancellationToken: ct));

        if (delivery is null) return false;
        if (string.Equals(delivery.Value.Status, "Delivered", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("This delivery is already completed.");

        var prevShipmentStatus = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT Status FROM Cargo.Shipments WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
            new { TenantId = tenantId, ShipmentId = delivery.Value.ShipmentId }, tx, cancellationToken: ct));

        if (prevShipmentStatus is null)
            throw new NotFoundException("Shipment", delivery.Value.ShipmentId);
        if (string.Equals(prevShipmentStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Cannot deliver a cancelled shipment.");
        await EnsureReleasedAsync(conn, tx, tenantId, delivery.Value.ShipmentId, ct);

        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Deliveries
            SET Status = N'Delivered',
                DeliveredAt = SYSUTCDATETIME(),
                ReceivedBy = @ReceivedBy,
                SignatureStorageKey = @SignatureStorageKey,
                PhotoStorageKey = @PhotoStorageKey,
                Remarks = COALESCE(@Remarks, Remarks)
            WHERE TenantId = @TenantId AND Id = @DeliveryId;

            UPDATE Cargo.Shipments
            SET Status = N'Delivered', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
            WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;

            INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Source, UpdatedBy)
            VALUES (@TenantId, @ShipmentId, @PreviousStatus, N'Delivered', N'Delivered to: ' + @ReceivedBy, N'Web', @UserId);
            """,
            new
            {
                TenantId = tenantId,
                DeliveryId = deliveryId,
                ShipmentId = delivery.Value.ShipmentId,
                PreviousStatus = prevShipmentStatus,
                request.ReceivedBy,
                request.SignatureStorageKey,
                request.PhotoStorageKey,
                request.Remarks,
                UserId = userId
            }, tx, cancellationToken: ct));

        tx.Commit();
        return true;
    }

    public async Task<CargoCompanyDefaultsDto> GetCompanyDefaultsAsync(int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        return await conn.QuerySingleOrDefaultAsync<CargoCompanyDefaultsDto>(new CommandDefinition("""
            SELECT NULLIF(LTRIM(RTRIM(Country)), N'') AS Country,
                   UPPER(NULLIF(LTRIM(RTRIM(CurrencyCode)), N'')) AS CurrencyCode
            FROM dbo.TenantBranding
            WHERE TenantId = @TenantId;
            """, new { TenantId = tenantId }, cancellationToken: ct)) ?? new CargoCompanyDefaultsDto();
    }

    public async Task<IReadOnlyList<CargoNotificationRuleDto>> GetNotificationRulesAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, EventCode, Channel, RecipientRole, IsEnabled, TemplateText
            FROM Cargo.NotificationRules
            WHERE TenantId = @TenantId
            ORDER BY EventCode, Channel;
            """;

        var rows = await conn.QueryAsync<CargoNotificationRuleDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<int> UpsertNotificationRuleAsync(
        int tenantId, UpsertCargoNotificationRuleRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            MERGE Cargo.NotificationRules WITH (HOLDLOCK) AS target
            USING (SELECT @TenantId AS TenantId, @EventCode AS EventCode, @Channel AS Channel, @RecipientRole AS RecipientRole) AS src
            ON target.TenantId = src.TenantId AND target.EventCode = src.EventCode
               AND target.Channel = src.Channel AND target.RecipientRole = src.RecipientRole
            WHEN MATCHED THEN
                UPDATE SET IsEnabled = @IsEnabled, TemplateText = @TemplateText, UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT (TenantId, EventCode, Channel, RecipientRole, IsEnabled, TemplateText)
                VALUES (@TenantId, @EventCode, @Channel, @RecipientRole, @IsEnabled, @TemplateText)
            OUTPUT INSERTED.Id;
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.EventCode,
            request.Channel,
            request.RecipientRole,
            request.IsEnabled,
            request.TemplateText
        }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<CargoExchangeRateDto>> GetExchangeRatesAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) Id, FromCurrency, ToCurrency, Rate, EffectiveDate, IsActive
            FROM Cargo.ExchangeRates
            WHERE TenantId = @TenantId
            ORDER BY EffectiveDate DESC, Id DESC;
            """;

        var rows = await conn.QueryAsync<CargoExchangeRateDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, Limit = CargoSql.DefaultListLimit }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<int> CreateExchangeRateAsync(
        int tenantId, int? userId, CreateCargoExchangeRateRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            INSERT INTO Cargo.ExchangeRates (TenantId, FromCurrency, ToCurrency, Rate, EffectiveDate, IsActive, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @FromCurrency, @ToCurrency, @Rate, @EffectiveDate, 1, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.FromCurrency,
            request.ToCurrency,
            request.Rate,
            request.EffectiveDate,
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<CargoChargeCategoryDto>> GetChargeCategoriesAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, CategoryCode, CategoryName, IsPassThrough, DefaultCurrencyCode, IsActive
            FROM Cargo.ChargeCategories
            WHERE TenantId = @TenantId
            ORDER BY CategoryName;
            """;

        var rows = await conn.QueryAsync<CargoChargeCategoryDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.ToList();
    }

    public Task<int> CreateChargeCategoryAsync(
        int tenantId, CreateCargoChargeCategoryRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            const string sql = """
                INSERT INTO Cargo.ChargeCategories (TenantId, CategoryCode, CategoryName, IsPassThrough, DefaultCurrencyCode, IsActive)
                OUTPUT INSERTED.Id
                VALUES (@TenantId, @CategoryCode, @CategoryName, @IsPassThrough, @DefaultCurrencyCode, 1);
                """;

            return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
            {
                TenantId = tenantId,
                request.CategoryCode,
                request.CategoryName,
                request.IsPassThrough,
                request.DefaultCurrencyCode
            }, cancellationToken: ct));
        }, $"Charge category '{request.CategoryCode}' already exists.");

    public async Task<IReadOnlyList<CargoShipmentReportRowDto>> GetShipmentRegisterReportAsync(
        int tenantId,
        DateTime? fromDate,
        DateTime? toDate,
        string? status,
        string? transportMode,
        bool includeFinancials,
        CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) s.Id AS ShipmentId, s.ShipmentNo, i.CompanyName AS ImporterName,
                   s.TransportMode, s.DestinationCity, s.BookingDate, s.Status,
                   N'PKR' AS CurrencyCode,
                   CASE WHEN @IncludeFinancials = 1 THEN COALESCE(SUM(ROUND(inv.TotalAmount * inv.ExchangeRate, 2)), 0) ELSE 0 END AS TotalInvoiced,
                   CASE WHEN @IncludeFinancials = 1 THEN COALESCE(SUM(ROUND(inv.PaidAmount * inv.ExchangeRate, 2)), 0) ELSE 0 END AS TotalPaid,
                   CASE WHEN @IncludeFinancials = 1 THEN COALESCE(SUM(ROUND(inv.BalanceAmount * inv.ExchangeRate, 2)), 0) ELSE 0 END AS BalanceAmount
            FROM Cargo.Shipments s
            INNER JOIN Cargo.Importers i ON i.Id = s.ImporterId AND i.TenantId = s.TenantId
            LEFT JOIN Cargo.Invoices inv
                   ON inv.ShipmentId = s.Id AND inv.TenantId = s.TenantId AND inv.IsDeleted = 0 AND inv.Status <> N'Void'
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
              AND (@FromDate IS NULL OR s.BookingDate >= @FromDate)
              AND (@ToDate IS NULL OR s.BookingDate <= @ToDate)
              AND (@Status IS NULL OR s.Status = @Status)
              AND (@TransportMode IS NULL OR s.TransportMode = @TransportMode)
            GROUP BY s.Id, s.ShipmentNo, i.CompanyName, s.TransportMode, s.DestinationCity, s.BookingDate, s.Status
            ORDER BY s.BookingDate DESC, s.Id DESC;
            """;

        var rows = await conn.QueryAsync<CargoShipmentReportRowDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            FromDate = fromDate?.Date,
            ToDate = toDate?.Date,
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            TransportMode = string.IsNullOrWhiteSpace(transportMode) ? null : transportMode.Trim(),
            IncludeFinancials = includeFinancials ? 1 : 0,
            Limit = CargoSql.DefaultListLimit
        }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<IReadOnlyList<CargoOutstandingImporterDto>> GetOutstandingImportersReportAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT i.Id AS ImporterId, i.ImporterCode, i.CompanyName,
                   COUNT(inv.Id) AS OpenInvoices,
                   N'PKR' AS CurrencyCode,
                   COALESCE(SUM(ROUND(inv.TotalAmount * inv.ExchangeRate, 2)), 0) AS TotalBilled,
                   COALESCE(SUM(ROUND(inv.PaidAmount * inv.ExchangeRate, 2)), 0) AS TotalPaid,
                   COALESCE(SUM(ROUND(inv.BalanceAmount * inv.ExchangeRate, 2)), 0) AS OutstandingBalance
            FROM Cargo.Importers i
            INNER JOIN Cargo.Invoices inv ON inv.ImporterId = i.Id AND inv.TenantId = i.TenantId
            WHERE i.TenantId = @TenantId AND i.IsDeleted = 0 AND inv.IsDeleted = 0
              AND inv.BalanceAmount > 0 AND inv.Status <> N'Void'
            GROUP BY i.Id, i.ImporterCode, i.CompanyName
            ORDER BY OutstandingBalance DESC;
            """;

        var rows = await conn.QueryAsync<CargoOutstandingImporterDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<CargoRevenueSummaryDto> GetRevenueSummaryReportAsync(
        int tenantId, DateTime? fromDate, DateTime? toDate, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT
                COUNT(DISTINCT s.Id) AS TotalShipments,
                COALESCE(SUM(CASE WHEN c.IsPassThrough = 0 THEN ROUND(c.BillableAmount * c.ExchangeRate, 2) ELSE 0 END), 0) AS TotalServiceRevenue,
                COALESCE(SUM(CASE WHEN c.IsPassThrough = 0 THEN ROUND(c.CostAmount * c.ExchangeRate, 2) ELSE 0 END), 0) AS TotalOperatingCost,
                COALESCE(SUM(CASE WHEN c.IsPassThrough = 1 THEN ROUND(c.CostAmount * c.ExchangeRate, 2) ELSE 0 END), 0) AS TotalPassThroughDuty
            FROM Cargo.Shipments s
            LEFT JOIN Cargo.ShipmentCharges c ON c.ShipmentId = s.Id AND c.TenantId = s.TenantId
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
              AND s.Status <> N'Cancelled'
              AND (@FromDate IS NULL OR s.BookingDate >= @FromDate)
              AND (@ToDate IS NULL OR s.BookingDate <= @ToDate);
            """;

        var row = await conn.QueryFirstAsync<(int TotalShipments, decimal TotalServiceRevenue, decimal TotalOperatingCost, decimal TotalPassThroughDuty)>(
            new CommandDefinition(sql, new { TenantId = tenantId, FromDate = fromDate?.Date, ToDate = toDate?.Date }, cancellationToken: ct));

        var window = fromDate.HasValue || toDate.HasValue
            ? $"{fromDate?.ToString("yyyy-MM-dd") ?? "..."} to {toDate?.ToString("yyyy-MM-dd") ?? "..."}"
            : "All time";

        return new CargoRevenueSummaryDto
        {
            WindowLabel = window,
            CurrencyCode = "PKR",
            TotalShipments = row.TotalShipments,
            TotalServiceRevenue = row.TotalServiceRevenue,
            TotalOperatingCost = row.TotalOperatingCost,
            TotalPassThroughDuty = row.TotalPassThroughDuty,
            GrossProfit = row.TotalServiceRevenue - row.TotalOperatingCost
        };
    }

    public async Task<IReadOnlyList<CargoBranchPerformanceDto>> GetBranchPerformanceAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT s.DestinationCity,
                   COUNT(s.Id) AS TotalShipments,
                   SUM(CASE WHEN s.Status IN (N'CargoReleased', N'Delivered') THEN 1 ELSE 0 END) AS ReleasedOrDelivered,
                   N'PKR' AS CurrencyCode,
                   COALESCE(SUM(inv.TotalInvoicedPkr), 0) AS TotalInvoiced
            FROM Cargo.Shipments s
            LEFT JOIN (
                SELECT TenantId, ShipmentId, SUM(ROUND(TotalAmount * ExchangeRate, 2)) AS TotalInvoicedPkr
                FROM Cargo.Invoices
                WHERE IsDeleted = 0 AND Status <> N'Void'
                GROUP BY TenantId, ShipmentId
            ) inv ON inv.ShipmentId = s.Id AND inv.TenantId = s.TenantId
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
            GROUP BY s.DestinationCity
            ORDER BY TotalShipments DESC;
            """;

        var rows = await conn.QueryAsync<CargoBranchPerformanceDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.ToList();
    }
}
