using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

public sealed class CargoFinanceRepository(IDbConnectionFactory dbFactory) : ICargoFinanceRepository
{
    public async Task<IReadOnlyList<CargoInvoiceDto>> GetInvoicesByShipmentAsync(
        int tenantId, int shipmentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, InvoiceNo, ShipmentId, ImporterId, InvoiceType, InvoiceDate, DueDate,
                   CurrencyCode, ExchangeRate, SubTotal, TaxAmount, DiscountAmount,
                   TotalAmount, PaidAmount, BalanceAmount, Status, Notes
            FROM Cargo.Invoices
            WHERE TenantId = @TenantId AND ShipmentId = @ShipmentId AND IsDeleted = 0
            ORDER BY InvoiceDate DESC, Id DESC;

            SELECT l.Id, l.InvoiceId, l.LineType, l.Description, l.Quantity, l.UnitPrice, l.Amount, l.CurrencyCode, l.IsPassThrough
            FROM Cargo.InvoiceLines l
            INNER JOIN Cargo.Invoices i ON i.Id = l.InvoiceId AND i.TenantId = l.TenantId
            WHERE l.TenantId = @TenantId AND i.ShipmentId = @ShipmentId AND i.IsDeleted = 0;

            SELECT p.Id, p.InvoiceId, p.Amount, p.CurrencyCode, p.ExchangeRate, p.PaymentDate, p.PaymentMethod, p.ReferenceNo, p.Status
            FROM Cargo.CustomerPayments p
            INNER JOIN Cargo.Invoices i ON i.Id = p.InvoiceId AND i.TenantId = p.TenantId
            WHERE p.TenantId = @TenantId AND i.ShipmentId = @ShipmentId AND i.IsDeleted = 0
            ORDER BY p.PaymentDate DESC;
            """;

        using var multi = await conn.QueryMultipleAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, ShipmentId = shipmentId }, cancellationToken: ct));

        var invoices = (await multi.ReadAsync<InvoiceRow>()).ToList();
        var lines = (await multi.ReadAsync<LineRow>()).GroupBy(l => l.InvoiceId).ToDictionary(g => g.Key, g => g.ToList());
        var payments = (await multi.ReadAsync<CargoCustomerPaymentDto>()).GroupBy(p => p.InvoiceId).ToDictionary(g => g.Key, g => g.ToList());

        return invoices.Select(inv => new CargoInvoiceDto
        {
            Id = inv.Id,
            InvoiceNo = inv.InvoiceNo,
            ShipmentId = inv.ShipmentId,
            ImporterId = inv.ImporterId,
            InvoiceType = inv.InvoiceType,
            InvoiceDate = inv.InvoiceDate,
            DueDate = inv.DueDate,
            CurrencyCode = inv.CurrencyCode,
            ExchangeRate = inv.ExchangeRate,
            SubTotal = inv.SubTotal,
            TaxAmount = inv.TaxAmount,
            DiscountAmount = inv.DiscountAmount,
            TotalAmount = inv.TotalAmount,
            PaidAmount = inv.PaidAmount,
            BalanceAmount = inv.BalanceAmount,
            Status = inv.Status,
            Notes = inv.Notes,
            Lines = lines.TryGetValue(inv.Id, out var ls)
                ? ls.Select(l => new CargoInvoiceLineDto
                {
                    Id = l.Id,
                    LineType = l.LineType,
                    Description = l.Description,
                    Quantity = l.Quantity,
                    UnitPrice = l.UnitPrice,
                    Amount = l.Amount,
                    CurrencyCode = l.CurrencyCode,
                    IsPassThrough = l.IsPassThrough
                }).ToList()
                : [],
            Payments = payments.TryGetValue(inv.Id, out var ps) ? ps : []
        }).ToList();
    }

    public Task<int> CreateInvoiceAsync(
        int tenantId, int? userId, CreateCargoInvoiceRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            conn.Open();
            using var tx = conn.BeginTransaction();

            var importerId = await conn.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
                "SELECT ImporterId FROM Cargo.Shipments WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
                new { TenantId = tenantId, request.ShipmentId }, tx, cancellationToken: ct));

            if (importerId is null)
                throw new NotFoundException("Shipment", request.ShipmentId);

            var invoiceNo = await CargoNumberAllocator.NextAsync(
                conn, tx, tenantId, CargoNumberAllocator.Kind.Invoice, DateTime.UtcNow, ct);

            var subTotal = request.Lines.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2));
            if (request.DiscountAmount > subTotal + request.TaxAmount)
                throw new ConflictException("Discount amount cannot exceed subtotal plus tax.");

            var total = Math.Max(0m, subTotal + request.TaxAmount - request.DiscountAmount);

            const string insertInv = """
                INSERT INTO Cargo.Invoices (
                    TenantId, InvoiceNo, ShipmentId, ImporterId, InvoiceType, InvoiceDate, DueDate,
                    CurrencyCode, ExchangeRate, SubTotal, TaxAmount, DiscountAmount,
                    TotalAmount, PaidAmount, BalanceAmount, Status, Notes, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @InvoiceNo, @ShipmentId, @ImporterId, @InvoiceType, @InvoiceDate, @DueDate,
                    @CurrencyCode, @ExchangeRate, @SubTotal, @TaxAmount, @DiscountAmount,
                    @TotalAmount, 0, @TotalAmount, N'Unpaid', @Notes, @UserId);
                """;

            var invoiceId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertInv, new
            {
                TenantId = tenantId,
                InvoiceNo = invoiceNo,
                request.ShipmentId,
                ImporterId = importerId.Value,
                request.InvoiceType,
                request.InvoiceDate,
                request.DueDate,
                request.CurrencyCode,
                request.ExchangeRate,
                SubTotal = subTotal,
                request.TaxAmount,
                request.DiscountAmount,
                TotalAmount = total,
                request.Notes,
                UserId = userId
            }, tx, cancellationToken: ct));

            const string lineSql = """
                INSERT INTO Cargo.InvoiceLines (TenantId, InvoiceId, LineType, Description, Quantity, UnitPrice, Amount, CurrencyCode, IsPassThrough)
                VALUES (@TenantId, @InvoiceId, @LineType, @Description, @Quantity, @UnitPrice, @Amount, @CurrencyCode, @IsPassThrough);
                """;

            foreach (var l in request.Lines)
            {
                await conn.ExecuteAsync(new CommandDefinition(lineSql, new
                {
                    TenantId = tenantId,
                    InvoiceId = invoiceId,
                    l.LineType,
                    l.Description,
                    l.Quantity,
                    l.UnitPrice,
                    Amount = Math.Round(l.Quantity * l.UnitPrice, 2),
                    CurrencyCode = string.IsNullOrWhiteSpace(l.CurrencyCode) ? request.CurrencyCode : l.CurrencyCode.Trim().ToUpperInvariant(),
                    l.IsPassThrough
                }, tx, cancellationToken: ct));
            }

            tx.Commit();
            return invoiceId;
        }, "Duplicate invoice number generated. Please retry.");

    public async Task<int> RecordCustomerPaymentAsync(
        int tenantId, int? userId, RecordCargoCustomerPaymentRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var inv = await conn.QuerySingleOrNullAsync<(int ImporterId, decimal TotalAmount, string CurrencyCode, decimal ExchangeRate, string Status)>(
            new CommandDefinition(
                "SELECT ImporterId, TotalAmount, CurrencyCode, ExchangeRate, Status FROM Cargo.Invoices WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @InvoiceId AND IsDeleted = 0;",
                new { TenantId = tenantId, request.InvoiceId }, tx, cancellationToken: ct));

        if (inv is null)
            throw new NotFoundException("CargoInvoice", request.InvoiceId);

        if (string.Equals(inv.Value.Status, "Void", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Cannot record payment against a voided invoice.");

        const string sumPaidSql = """
            SELECT COALESCE(SUM(
                CASE WHEN UPPER(CurrencyCode) = UPPER(@TargetCurrency)
                     THEN Amount
                     ELSE ROUND((Amount * ExchangeRate) / NULLIF(@TargetRate, 0), 2)
                END), 0)
            FROM Cargo.CustomerPayments
            WHERE TenantId = @TenantId AND InvoiceId = @InvoiceId AND Status = N'Completed';
            """;

        var existingPaid = await conn.ExecuteScalarAsync<decimal>(new CommandDefinition(
            sumPaidSql,
            new { TenantId = tenantId, request.InvoiceId, TargetCurrency = inv.Value.CurrencyCode, TargetRate = inv.Value.ExchangeRate },
            tx, cancellationToken: ct));

        var incomingInInvoiceCurrency = CargoSql.ConvertToTargetCurrency(
            request.Amount, request.CurrencyCode, request.ExchangeRate, inv.Value.CurrencyCode, inv.Value.ExchangeRate);

        var remaining = Math.Max(0m, inv.Value.TotalAmount - existingPaid);
        if (incomingInInvoiceCurrency > remaining + 0.01m)
            throw new ConflictException($"Payment ({incomingInInvoiceCurrency:N2} {inv.Value.CurrencyCode}) exceeds remaining invoice balance ({remaining:N2} {inv.Value.CurrencyCode}).");

        const string insertPay = """
            INSERT INTO Cargo.CustomerPayments (
                TenantId, InvoiceId, ImporterId, Amount, CurrencyCode, ExchangeRate,
                PaymentDate, PaymentMethod, ReferenceNo, Status, Notes, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @InvoiceId, @ImporterId, @Amount, @CurrencyCode, @ExchangeRate,
                @PaymentDate, @PaymentMethod, @ReferenceNo, N'Completed', @Notes, @UserId);
            """;

        var paymentId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertPay, new
        {
            TenantId = tenantId,
            request.InvoiceId,
            ImporterId = inv.Value.ImporterId,
            request.Amount,
            request.CurrencyCode,
            request.ExchangeRate,
            request.PaymentDate,
            request.PaymentMethod,
            request.ReferenceNo,
            request.Notes,
            UserId = userId
        }, tx, cancellationToken: ct));

        var paidTotal = await conn.ExecuteScalarAsync<decimal>(new CommandDefinition(
            sumPaidSql,
            new { TenantId = tenantId, request.InvoiceId, TargetCurrency = inv.Value.CurrencyCode, TargetRate = inv.Value.ExchangeRate },
            tx, cancellationToken: ct));

        var balance = Math.Max(0m, inv.Value.TotalAmount - paidTotal);
        var status = balance == 0m ? "Paid" : (paidTotal > 0m ? "PartiallyPaid" : "Unpaid");

        await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE Cargo.Invoices
            SET PaidAmount = @PaidAmount, BalanceAmount = @BalanceAmount, Status = @Status, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @InvoiceId;
            """,
            new { TenantId = tenantId, request.InvoiceId, PaidAmount = paidTotal, BalanceAmount = balance, Status = status },
            tx, cancellationToken: ct));

        tx.Commit();
        return paymentId;
    }

    public async Task<CargoShipmentProfitabilityDto> GetShipmentProfitabilityAsync(
        int tenantId, int shipmentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, ShipmentId, PartnerId, ChargeCategory, Description, CostAmount, BillableAmount,
                   CurrencyCode, ExchangeRate, IsPassThrough
            FROM Cargo.ShipmentCharges
            WHERE TenantId = @TenantId AND ShipmentId = @ShipmentId
            ORDER BY Id;
            """;

        var charges = (await conn.QueryAsync<CargoShipmentChargeDto>(new CommandDefinition(
            sql, new { TenantId = tenantId, ShipmentId = shipmentId }, cancellationToken: ct))).ToList();

        var passThroughCost = Math.Round(charges.Where(c => c.IsPassThrough).Sum(c => c.CostAmount * c.ExchangeRate), 2);
        var operatingCost = Math.Round(charges.Where(c => !c.IsPassThrough).Sum(c => c.CostAmount * c.ExchangeRate), 2);
        var serviceRevenue = Math.Round(charges.Where(c => !c.IsPassThrough).Sum(c => c.BillableAmount * c.ExchangeRate), 2);
        var grossProfit = serviceRevenue - operatingCost;

        return new CargoShipmentProfitabilityDto
        {
            ShipmentId = shipmentId,
            CurrencyCode = "PKR",
            TotalPassThroughCost = passThroughCost,
            TotalOperatingCost = operatingCost,
            TotalServiceRevenue = serviceRevenue,
            GrossProfit = grossProfit,
            Charges = charges
        };
    }

    public async Task<int> AddShipmentChargeAsync(
        int tenantId, int? userId, AddCargoShipmentChargeRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Cargo.Shipments WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.ShipmentId },
            "Shipment",
            request.ShipmentId,
            ct: ct);

        if (request.PartnerId.HasValue)
        {
            await CargoSql.EnsureRecordExistsAsync(
                conn,
                "SELECT COUNT(1) FROM Cargo.Partners WHERE TenantId = @TenantId AND Id = @PartnerId AND IsDeleted = 0;",
                new { TenantId = tenantId, PartnerId = request.PartnerId.Value },
                "Partner",
                request.PartnerId.Value,
                ct: ct);
        }

        const string sql = """
            INSERT INTO Cargo.ShipmentCharges (
                TenantId, ShipmentId, PartnerId, ChargeCategory, Description, CostAmount, BillableAmount, CurrencyCode, ExchangeRate, IsPassThrough, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @ShipmentId, @PartnerId, @ChargeCategory, @Description, @CostAmount, @BillableAmount, @CurrencyCode, @ExchangeRate, @IsPassThrough, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.ShipmentId,
            request.PartnerId,
            request.ChargeCategory,
            request.Description,
            request.CostAmount,
            request.BillableAmount,
            request.CurrencyCode,
            request.ExchangeRate,
            request.IsPassThrough,
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<CargoPartnerDto>> GetPartnersAsync(
        int tenantId, string? partnerType, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) Id, PartnerCode, Name, PartnerType, ContactPerson, Phone, Email, City, Country, CurrencyCode, IsActive
            FROM Cargo.Partners
            WHERE TenantId = @TenantId AND IsDeleted = 0
              AND (@PartnerType IS NULL OR PartnerType = @PartnerType)
            ORDER BY Name;
            """;

        var rows = await conn.QueryAsync<CargoPartnerDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            PartnerType = string.IsNullOrWhiteSpace(partnerType) ? null : partnerType.Trim(),
            Limit = CargoSql.DefaultListLimit
        }, cancellationToken: ct));

        return rows.ToList();
    }

    public Task<int> CreatePartnerAsync(
        int tenantId, int? userId, CreateCargoPartnerRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            const string sql = """
                INSERT INTO Cargo.Partners (
                    TenantId, PartnerCode, Name, PartnerType, ContactPerson, Phone, Email, City, Country, CurrencyCode, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @PartnerCode, @Name, @PartnerType, @ContactPerson, @Phone, @Email, @City, @Country, @CurrencyCode, @UserId);
                """;

            return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
            {
                TenantId = tenantId,
                request.PartnerCode,
                request.Name,
                request.PartnerType,
                request.ContactPerson,
                request.Phone,
                request.Email,
                request.City,
                request.Country,
                request.CurrencyCode,
                UserId = userId
            }, cancellationToken: ct));
        }, $"Partner code '{request.PartnerCode}' already exists.");

    public async Task<IReadOnlyList<CargoVendorBillDto>> GetVendorBillsAsync(
        int tenantId, int? partnerId, string? status, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit) vb.Id, vb.PartnerId, p.Name AS PartnerName, vb.ShipmentId, s.ShipmentNo,
                   vb.BillNumber, vb.BillDate, vb.DueDate, vb.CurrencyCode, vb.ExchangeRate,
                   vb.TotalAmount, vb.PaidAmount, vb.BalanceAmount, vb.Status, vb.Notes
            FROM Cargo.VendorBills vb
            INNER JOIN Cargo.Partners p ON p.Id = vb.PartnerId AND p.TenantId = vb.TenantId
            LEFT JOIN Cargo.Shipments s ON s.Id = vb.ShipmentId AND s.TenantId = vb.TenantId AND s.IsDeleted = 0
            WHERE vb.TenantId = @TenantId AND vb.IsDeleted = 0
              AND (@PartnerId IS NULL OR vb.PartnerId = @PartnerId)
              AND (@Status IS NULL OR vb.Status = @Status)
            ORDER BY vb.BillDate DESC, vb.Id DESC;
            """;

        var rows = await conn.QueryAsync<CargoVendorBillDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            PartnerId = partnerId,
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            Limit = CargoSql.DefaultListLimit
        }, cancellationToken: ct));

        return rows.ToList();
    }

    public Task<int> CreateVendorBillAsync(
        int tenantId, int? userId, CreateCargoVendorBillRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            await CargoSql.EnsureRecordExistsAsync(
                conn,
                "SELECT COUNT(1) FROM Cargo.Partners WHERE TenantId = @TenantId AND Id = @PartnerId AND IsDeleted = 0;",
                new { TenantId = tenantId, request.PartnerId },
                "Partner",
                request.PartnerId,
                ct: ct);

            if (request.ShipmentId.HasValue)
            {
                await CargoSql.EnsureRecordExistsAsync(
                    conn,
                    "SELECT COUNT(1) FROM Cargo.Shipments WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
                    new { TenantId = tenantId, ShipmentId = request.ShipmentId.Value },
                    "Shipment",
                    request.ShipmentId.Value,
                    ct: ct);
            }

            const string sql = """
                INSERT INTO Cargo.VendorBills (
                    TenantId, PartnerId, ShipmentId, BillNumber, BillDate, DueDate,
                    CurrencyCode, ExchangeRate, TotalAmount, PaidAmount, BalanceAmount, Status, Notes, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @PartnerId, @ShipmentId, @BillNumber, @BillDate, @DueDate,
                    @CurrencyCode, @ExchangeRate, @TotalAmount, 0, @TotalAmount, N'Unpaid', @Notes, @UserId);
                """;

            return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
            {
                TenantId = tenantId,
                request.PartnerId,
                request.ShipmentId,
                request.BillNumber,
                request.BillDate,
                request.DueDate,
                request.CurrencyCode,
                request.ExchangeRate,
                request.TotalAmount,
                request.Notes,
                UserId = userId
            }, cancellationToken: ct));
        }, $"Vendor bill number '{request.BillNumber}' already exists.");

    public async Task<int> RecordVendorPaymentAsync(
        int tenantId, int? userId, RecordCargoVendorPaymentRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var bill = await conn.QuerySingleOrNullAsync<(int PartnerId, decimal TotalAmount, string CurrencyCode, decimal ExchangeRate, string Status)>(
            new CommandDefinition(
                "SELECT PartnerId, TotalAmount, CurrencyCode, ExchangeRate, Status FROM Cargo.VendorBills WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @VendorBillId AND IsDeleted = 0;",
                new { TenantId = tenantId, request.VendorBillId }, tx, cancellationToken: ct));

        if (bill is null)
            throw new NotFoundException("CargoVendorBill", request.VendorBillId);

        if (string.Equals(bill.Value.Status, "Void", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Cannot record payment against a voided vendor bill.");

        const string sumPaidSql = """
            SELECT COALESCE(SUM(
                CASE WHEN UPPER(CurrencyCode) = UPPER(@TargetCurrency)
                     THEN Amount
                     ELSE ROUND((Amount * ExchangeRate) / NULLIF(@TargetRate, 0), 2)
                END), 0)
            FROM Cargo.VendorPayments
            WHERE TenantId = @TenantId AND VendorBillId = @VendorBillId AND Status = N'Completed';
            """;

        var existingPaid = await conn.ExecuteScalarAsync<decimal>(new CommandDefinition(
            sumPaidSql,
            new { TenantId = tenantId, request.VendorBillId, TargetCurrency = bill.Value.CurrencyCode, TargetRate = bill.Value.ExchangeRate },
            tx, cancellationToken: ct));

        var incomingInBillCurrency = CargoSql.ConvertToTargetCurrency(
            request.Amount, request.CurrencyCode, request.ExchangeRate, bill.Value.CurrencyCode, bill.Value.ExchangeRate);

        var remaining = Math.Max(0m, bill.Value.TotalAmount - existingPaid);
        if (incomingInBillCurrency > remaining + 0.01m)
            throw new ConflictException($"Vendor payment ({incomingInBillCurrency:N2} {bill.Value.CurrencyCode}) exceeds remaining bill balance ({remaining:N2} {bill.Value.CurrencyCode}).");

        const string insertPay = """
            INSERT INTO Cargo.VendorPayments (
                TenantId, VendorBillId, PartnerId, Amount, CurrencyCode, ExchangeRate,
                PaymentDate, PaymentMethod, ReferenceNo, Status, Notes, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @VendorBillId, @PartnerId, @Amount, @CurrencyCode, @ExchangeRate,
                @PaymentDate, @PaymentMethod, @ReferenceNo, N'Completed', @Notes, @UserId);
            """;

        var paymentId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertPay, new
        {
            TenantId = tenantId,
            request.VendorBillId,
            PartnerId = bill.Value.PartnerId,
            request.Amount,
            request.CurrencyCode,
            request.ExchangeRate,
            request.PaymentDate,
            request.PaymentMethod,
            request.ReferenceNo,
            request.Notes,
            UserId = userId
        }, tx, cancellationToken: ct));

        var paidTotal = await conn.ExecuteScalarAsync<decimal>(new CommandDefinition(
            sumPaidSql,
            new { TenantId = tenantId, request.VendorBillId, TargetCurrency = bill.Value.CurrencyCode, TargetRate = bill.Value.ExchangeRate },
            tx, cancellationToken: ct));

        var balance = Math.Max(0m, bill.Value.TotalAmount - paidTotal);
        var status = balance == 0m ? "Paid" : (paidTotal > 0m ? "PartiallyPaid" : "Unpaid");

        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE Cargo.VendorBills SET PaidAmount = @PaidAmount, BalanceAmount = @BalanceAmount, Status = @Status WHERE TenantId = @TenantId AND Id = @VendorBillId;",
            new { TenantId = tenantId, request.VendorBillId, PaidAmount = paidTotal, BalanceAmount = balance, Status = status },
            tx, cancellationToken: ct));

        tx.Commit();
        return paymentId;
    }

    private sealed record InvoiceRow(
        int Id, string InvoiceNo, int ShipmentId, int ImporterId, string InvoiceType,
        DateTime InvoiceDate, DateTime? DueDate, string CurrencyCode, decimal ExchangeRate,
        decimal SubTotal, decimal TaxAmount, decimal DiscountAmount, decimal TotalAmount,
        decimal PaidAmount, decimal BalanceAmount, string Status, string? Notes);

    private sealed record LineRow(
        int Id, int InvoiceId, string LineType, string Description, decimal Quantity,
        decimal UnitPrice, decimal Amount, string CurrencyCode, bool IsPassThrough);
}
