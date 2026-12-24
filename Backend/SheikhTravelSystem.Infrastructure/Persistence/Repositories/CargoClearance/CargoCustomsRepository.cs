using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

public sealed class CargoCustomsRepository(IDbConnectionFactory dbFactory) : ICargoCustomsRepository
{
    public async Task<IReadOnlyList<CustomsDeclarationDetailDto>> GetDeclarationsByShipmentAsync(
        int tenantId, int shipmentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, ShipmentId, DeclarationType, GdNumber, GdDate, CustomsStation, Collectorate,
                   CustomsChannel, PswReference, ClearingAgentUserId, Status, Remarks, CreatedAt
            FROM Customs.Declarations
            WHERE TenantId = @TenantId AND ShipmentId = @ShipmentId AND IsDeleted = 0
            ORDER BY GdDate DESC, Id DESC;

            SELECT i.Id, i.DeclarationId, i.HsCode, i.Description, i.Quantity, i.UnitOfMeasure, i.CustomsValue, i.CurrencyCode
            FROM Customs.DeclarationItems i
            INNER JOIN Customs.Declarations d ON d.Id = i.DeclarationId AND d.TenantId = i.TenantId
            WHERE i.TenantId = @TenantId AND d.ShipmentId = @ShipmentId AND d.IsDeleted = 0;

            SELECT a.Id, a.DeclarationId, a.AssessmentReference, a.AssessmentDate, a.TotalAssessedAmount,
                   a.CurrencyCode, a.IsEstimated, a.Status, a.Notes
            FROM Customs.Assessments a
            INNER JOIN Customs.Declarations d ON d.Id = a.DeclarationId AND d.TenantId = a.TenantId
            WHERE a.TenantId = @TenantId AND d.ShipmentId = @ShipmentId AND d.IsDeleted = 0
            ORDER BY a.AssessmentDate DESC, a.Id DESC;

            SELECT l.Id, l.AssessmentId, l.TaxType, l.RatePercent, l.TaxableBase, l.Amount, l.CurrencyCode
            FROM Customs.AssessmentLines l
            INNER JOIN Customs.Assessments a ON a.Id = l.AssessmentId AND a.TenantId = l.TenantId
            INNER JOIN Customs.Declarations d ON d.Id = a.DeclarationId AND d.TenantId = a.TenantId
            WHERE l.TenantId = @TenantId AND d.ShipmentId = @ShipmentId AND d.IsDeleted = 0;

            SELECT p.Id, p.AssessmentId, p.Amount, p.CurrencyCode, p.ExchangeRate, p.PaymentDate,
                   p.PaymentMethod, p.PaymentReference, p.Status
            FROM Customs.Payments p
            INNER JOIN Customs.Assessments a ON a.Id = p.AssessmentId AND a.TenantId = p.TenantId
            INNER JOIN Customs.Declarations d ON d.Id = a.DeclarationId AND d.TenantId = a.TenantId
            WHERE p.TenantId = @TenantId AND d.ShipmentId = @ShipmentId AND d.IsDeleted = 0
            ORDER BY p.PaymentDate DESC;

            SELECT e.Id, e.DeclarationId, e.ExaminationDate, e.OfficerName, e.Findings, e.Status
            FROM Customs.Examinations e
            INNER JOIN Customs.Declarations d ON d.Id = e.DeclarationId AND d.TenantId = e.TenantId
            WHERE e.TenantId = @TenantId AND d.ShipmentId = @ShipmentId AND d.IsDeleted = 0
            ORDER BY e.ExaminationDate DESC;

            SELECT q.Id, q.DeclarationId, q.QueryText, q.ResponseText, q.Status, q.RaisedAt, q.ResolvedAt
            FROM Customs.Queries q
            INNER JOIN Customs.Declarations d ON d.Id = q.DeclarationId AND d.TenantId = q.TenantId
            WHERE q.TenantId = @TenantId AND d.ShipmentId = @ShipmentId AND d.IsDeleted = 0
            ORDER BY q.RaisedAt DESC;

            SELECT r.Id, r.DeclarationId, r.ShipmentId, r.ReleaseReference, r.GatePassNo, r.ReleaseDate, r.Remarks
            FROM Customs.Releases r
            WHERE r.TenantId = @TenantId AND r.ShipmentId = @ShipmentId
            ORDER BY r.ReleaseDate DESC;
            """;

        using var multi = await conn.QueryMultipleAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, ShipmentId = shipmentId }, cancellationToken: ct));

        var decls = (await multi.ReadAsync<DeclarationRow>()).ToList();
        var items = (await multi.ReadAsync<ItemRow>()).GroupBy(x => x.DeclarationId).ToDictionary(g => g.Key, g => g.ToList());
        var assessments = (await multi.ReadAsync<AssessmentRow>()).ToList();
        var lines = (await multi.ReadAsync<LineRow>()).GroupBy(x => x.AssessmentId).ToDictionary(g => g.Key, g => g.ToList());
        var payments = (await multi.ReadAsync<CustomsPaymentDto>()).GroupBy(x => x.AssessmentId).ToDictionary(g => g.Key, g => g.ToList());
        var exams = (await multi.ReadAsync<ExamRow>()).GroupBy(x => x.DeclarationId).ToDictionary(g => g.Key, g => g.ToList());
        var queries = (await multi.ReadAsync<QueryRow>()).GroupBy(x => x.DeclarationId).ToDictionary(g => g.Key, g => g.ToList());
        var releases = (await multi.ReadAsync<CustomsReleaseDto>()).GroupBy(x => x.DeclarationId).ToDictionary(g => g.Key, g => g.First());

        var assessmentsByDecl = assessments
            .Select(a => new CustomsAssessmentDto
            {
                Id = a.Id,
                DeclarationId = a.DeclarationId,
                AssessmentReference = a.AssessmentReference,
                AssessmentDate = a.AssessmentDate,
                TotalAssessedAmount = a.TotalAssessedAmount,
                CurrencyCode = a.CurrencyCode,
                IsEstimated = a.IsEstimated,
                Status = a.Status,
                Notes = a.Notes,
                Lines = lines.TryGetValue(a.Id, out var ls)
                    ? ls.Select(l => new CustomsAssessmentLineDto
                    {
                        Id = l.Id,
                        TaxType = l.TaxType,
                        RatePercent = l.RatePercent,
                        TaxableBase = l.TaxableBase,
                        Amount = l.Amount,
                        CurrencyCode = l.CurrencyCode
                    }).ToList()
                    : [],
                Payments = payments.TryGetValue(a.Id, out var ps) ? ps : []
            })
            .GroupBy(a => a.DeclarationId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return decls.Select(d => new CustomsDeclarationDetailDto
        {
            Id = d.Id,
            ShipmentId = d.ShipmentId,
            DeclarationType = d.DeclarationType,
            GdNumber = d.GdNumber,
            GdDate = d.GdDate,
            CustomsStation = d.CustomsStation,
            Collectorate = d.Collectorate,
            CustomsChannel = d.CustomsChannel,
            PswReference = d.PswReference,
            ClearingAgentUserId = d.ClearingAgentUserId,
            Status = d.Status,
            Remarks = d.Remarks,
            CreatedAt = d.CreatedAt,
            Items = items.TryGetValue(d.Id, out var its)
                ? its.Select(i => new CustomsDeclarationItemDto
                {
                    Id = i.Id,
                    HsCode = i.HsCode,
                    Description = i.Description,
                    Quantity = i.Quantity,
                    UnitOfMeasure = i.UnitOfMeasure,
                    CustomsValue = i.CustomsValue,
                    CurrencyCode = i.CurrencyCode
                }).ToList()
                : [],
            Assessments = assessmentsByDecl.TryGetValue(d.Id, out var asms) ? asms : [],
            Examinations = exams.TryGetValue(d.Id, out var exs)
                ? exs.Select(e => new CustomsExaminationDto
                {
                    Id = e.Id,
                    ExaminationDate = e.ExaminationDate,
                    OfficerName = e.OfficerName,
                    Findings = e.Findings,
                    Status = e.Status
                }).ToList()
                : [],
            Queries = queries.TryGetValue(d.Id, out var qs)
                ? qs.Select(q => new CustomsQueryDto
                {
                    Id = q.Id,
                    QueryText = q.QueryText,
                    ResponseText = q.ResponseText,
                    Status = q.Status,
                    RaisedAt = q.RaisedAt,
                    ResolvedAt = q.ResolvedAt
                }).ToList()
                : [],
            Release = releases.TryGetValue(d.Id, out var rel) ? rel : null
        }).ToList();
    }

    public Task<int> CreateDeclarationAsync(
        int tenantId, int? userId, CreateCustomsDeclarationRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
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
                throw new ConflictException("Cannot file a customs declaration for a cancelled shipment.");

            const string insertDecl = """
                INSERT INTO Customs.Declarations (
                    TenantId, ShipmentId, DeclarationType, GdNumber, GdDate, CustomsStation,
                    Collectorate, CustomsChannel, PswReference, ClearingAgentUserId, Status, Remarks, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @ShipmentId, @DeclarationType, @GdNumber, @GdDate, @CustomsStation,
                    @Collectorate, @CustomsChannel, @PswReference, @ClearingAgentUserId, N'Filed', @Remarks, @UserId);
                """;

            var declId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertDecl, new
            {
                TenantId = tenantId,
                request.ShipmentId,
                request.DeclarationType,
                request.GdNumber,
                request.GdDate,
                request.CustomsStation,
                request.Collectorate,
                CustomsChannel = request.CustomsChannel.ToString(),
                request.PswReference,
                request.ClearingAgentUserId,
                request.Remarks,
                UserId = userId
            }, tx, cancellationToken: ct));

            if (request.Items.Count > 0)
            {
                const string itemSql = """
                    INSERT INTO Customs.DeclarationItems (TenantId, DeclarationId, HsCode, Description, Quantity, UnitOfMeasure, CustomsValue, CurrencyCode)
                    VALUES (@TenantId, @DeclarationId, @HsCode, @Description, @Quantity, @UnitOfMeasure, @CustomsValue, @CurrencyCode);
                    """;
                foreach (var item in request.Items)
                {
                    await conn.ExecuteAsync(new CommandDefinition(itemSql, new
                    {
                        TenantId = tenantId,
                        DeclarationId = declId,
                        item.HsCode,
                        item.Description,
                        item.Quantity,
                        item.UnitOfMeasure,
                        item.CustomsValue,
                        item.CurrencyCode
                    }, tx, cancellationToken: ct));
                }
            }

            if (prevStatus is not ("Delivered" or "OutForDelivery" or "DeliveryPending" or "CargoReleased"))
            {
                await conn.ExecuteAsync(new CommandDefinition("""
                    UPDATE Cargo.Shipments
                    SET Status = N'UnderAssessment', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                    WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;

                    INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Location, Source, UpdatedBy)
                    VALUES (@TenantId, @ShipmentId, @PreviousStatus, N'UnderAssessment', N'GD Filed: ' + @GdNumber, @CustomsStation, N'Web', @UserId);
                    """,
                    new { TenantId = tenantId, request.ShipmentId, PreviousStatus = prevStatus, request.GdNumber, request.CustomsStation, UserId = userId },
                    tx, cancellationToken: ct));
            }

            tx.Commit();
            return declId;
        }, $"Declaration number '{request.GdNumber}' is already filed.");

    public async Task<int> AddAssessmentAsync(
        int tenantId, int? userId, CreateCustomsAssessmentRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var shipmentId = await conn.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
            "SELECT ShipmentId FROM Customs.Declarations WHERE TenantId = @TenantId AND Id = @DeclarationId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.DeclarationId }, tx, cancellationToken: ct));

        if (shipmentId is null)
            throw new NotFoundException("CustomsDeclaration", request.DeclarationId);

        var total = request.Lines.Sum(l => Math.Round(l.Amount, 2));
        var status = request.IsEstimated ? "Estimated" : "Assessed";

        const string insertAssess = """
            INSERT INTO Customs.Assessments (
                TenantId, DeclarationId, AssessmentReference, AssessmentDate, TotalAssessedAmount,
                CurrencyCode, IsEstimated, Status, Notes, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @DeclarationId, @AssessmentReference, @AssessmentDate, @TotalAssessedAmount,
                @CurrencyCode, @IsEstimated, @Status, @Notes, @UserId);
            """;

        var assessmentId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertAssess, new
        {
            TenantId = tenantId,
            request.DeclarationId,
            request.AssessmentReference,
            request.AssessmentDate,
            TotalAssessedAmount = total,
            request.CurrencyCode,
            request.IsEstimated,
            Status = status,
            request.Notes,
            UserId = userId
        }, tx, cancellationToken: ct));

        const string lineSql = """
            INSERT INTO Customs.AssessmentLines (TenantId, AssessmentId, TaxType, RatePercent, TaxableBase, Amount, CurrencyCode)
            VALUES (@TenantId, @AssessmentId, @TaxType, @RatePercent, @TaxableBase, @Amount, @CurrencyCode);
            """;
        foreach (var l in request.Lines)
        {
            await conn.ExecuteAsync(new CommandDefinition(lineSql, new
            {
                TenantId = tenantId,
                AssessmentId = assessmentId,
                l.TaxType,
                l.RatePercent,
                l.TaxableBase,
                Amount = Math.Round(l.Amount, 2),
                l.CurrencyCode
            }, tx, cancellationToken: ct));
        }

        if (!request.IsEstimated)
        {
            await conn.ExecuteAsync(new CommandDefinition("""
                UPDATE Customs.Declarations SET Status = N'Assessed', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                WHERE TenantId = @TenantId AND Id = @DeclarationId;

                UPDATE Cargo.Shipments SET Status = N'DutyPending', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0
                  AND Status NOT IN (N'CargoReleased', N'DeliveryPending', N'OutForDelivery', N'Delivered', N'Cancelled');
                """,
                new { TenantId = tenantId, request.DeclarationId, ShipmentId = shipmentId.Value, UserId = userId },
                tx, cancellationToken: ct));
        }

        tx.Commit();
        return assessmentId;
    }

    public async Task<int> RecordPaymentAsync(
        int tenantId, int? userId, RecordCustomsPaymentRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var assessment = await conn.QuerySingleOrNullAsync<(int DeclarationId, decimal TotalAssessedAmount, string CurrencyCode)>(
            new CommandDefinition(
                "SELECT DeclarationId, TotalAssessedAmount, CurrencyCode FROM Customs.Assessments WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @AssessmentId;",
                new { TenantId = tenantId, request.AssessmentId }, tx, cancellationToken: ct));

        if (assessment is null)
            throw new NotFoundException("CustomsAssessment", request.AssessmentId);

        if (request.Status == CustomsPaymentStatus.Completed)
        {
            var existingPaid = await conn.ExecuteScalarAsync<decimal>(new CommandDefinition("""
                SELECT COALESCE(SUM(
                    CASE WHEN UPPER(CurrencyCode) = UPPER(@TargetCurrency)
                         THEN Amount
                         ELSE ROUND(Amount * ExchangeRate, 2)
                    END), 0)
                FROM Customs.Payments
                WHERE TenantId = @TenantId AND AssessmentId = @AssessmentId AND Status = N'Completed';
                """,
                new
                {
                    TenantId = tenantId,
                    request.AssessmentId,
                    TargetCurrency = assessment.Value.CurrencyCode
                }, tx, cancellationToken: ct));

            var incomingInTarget = CargoSql.ConvertToTargetCurrency(
                request.Amount, request.CurrencyCode, request.ExchangeRate, assessment.Value.CurrencyCode, 1m);

            var remaining = Math.Max(0m, assessment.Value.TotalAssessedAmount - existingPaid);
            if (incomingInTarget > remaining + 0.01m)
                throw new ConflictException($"Duty payment ({incomingInTarget:N2} {assessment.Value.CurrencyCode}) exceeds remaining assessed duty ({remaining:N2} {assessment.Value.CurrencyCode}).");
        }

        const string insertPay = """
            INSERT INTO Customs.Payments (
                TenantId, AssessmentId, Amount, CurrencyCode, ExchangeRate, PaymentDate,
                PaymentMethod, PaymentReference, ReceiptStorageKey, Status, VerifiedBy, VerifiedAt, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @AssessmentId, @Amount, @CurrencyCode, @ExchangeRate, @PaymentDate,
                @PaymentMethod, @PaymentReference, @ReceiptStorageKey, @Status,
                CASE WHEN @Status = N'Completed' THEN @UserId ELSE NULL END,
                CASE WHEN @Status = N'Completed' THEN SYSUTCDATETIME() ELSE NULL END,
                @UserId);
            """;

        var paymentId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertPay, new
        {
            TenantId = tenantId,
            request.AssessmentId,
            request.Amount,
            request.CurrencyCode,
            request.ExchangeRate,
            request.PaymentDate,
            request.PaymentMethod,
            request.PaymentReference,
            request.ReceiptStorageKey,
            Status = request.Status.ToString(),
            UserId = userId
        }, tx, cancellationToken: ct));

        if (request.Status == CustomsPaymentStatus.Completed)
        {
            var totalPaid = await conn.ExecuteScalarAsync<decimal>(new CommandDefinition("""
                SELECT COALESCE(SUM(
                    CASE WHEN UPPER(CurrencyCode) = UPPER(@TargetCurrency)
                         THEN Amount
                         ELSE ROUND(Amount * ExchangeRate, 2)
                    END), 0)
                FROM Customs.Payments
                WHERE TenantId = @TenantId AND AssessmentId = @AssessmentId AND Status = N'Completed';
                """,
                new { TenantId = tenantId, request.AssessmentId, TargetCurrency = assessment.Value.CurrencyCode },
                tx, cancellationToken: ct));

            var assessStatus = totalPaid >= assessment.Value.TotalAssessedAmount ? "Paid" : "PartiallyPaid";
            await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE Customs.Assessments SET Status = @Status WHERE TenantId = @TenantId AND Id = @AssessmentId;",
                new { TenantId = tenantId, request.AssessmentId, Status = assessStatus }, tx, cancellationToken: ct));

            if (assessStatus == "Paid")
                await MoveOnAfterDutyPaidAsync(conn, tx, tenantId, assessment.Value.DeclarationId, userId, ct);
        }

        tx.Commit();
        return paymentId;
    }

    /// <summary>
    /// Duty paid in full: the shipment leaves DutyPending. Green channel goods, and goods already examined, are
    /// approved; the rest wait for their examination. Another unpaid assessment on the shipment keeps it pending.
    /// </summary>
    private static async Task MoveOnAfterDutyPaidAsync(
        IDbConnection conn, IDbTransaction tx, int tenantId, int declarationId, int? userId, CancellationToken ct)
    {
        await conn.ExecuteAsync(new CommandDefinition("""
            DECLARE @ShipmentId INT, @NewStatus NVARCHAR(30);

            SELECT @ShipmentId = d.ShipmentId,
                   @NewStatus = CASE
                       WHEN d.CustomsChannel = N'Green' OR EXISTS (
                           SELECT 1 FROM Customs.Examinations e
                           WHERE e.TenantId = d.TenantId AND e.DeclarationId = d.Id AND e.Status = N'Completed')
                       THEN N'CustomsApproved' ELSE N'Examination' END
            FROM Customs.Declarations d
            WHERE d.TenantId = @TenantId AND d.Id = @DeclarationId AND d.IsDeleted = 0;

            IF NOT EXISTS (
                SELECT 1 FROM Customs.Assessments a
                INNER JOIN Customs.Declarations d ON d.Id = a.DeclarationId AND d.TenantId = a.TenantId
                WHERE a.TenantId = @TenantId AND d.ShipmentId = @ShipmentId
                  AND d.IsDeleted = 0 AND d.Status <> N'Cancelled'
                  AND a.IsEstimated = 0 AND a.Status IN (N'Assessed', N'PartiallyPaid') AND a.TotalAssessedAmount > 0)
            BEGIN
                UPDATE Cargo.Shipments
                SET Status = @NewStatus, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0 AND Status = N'DutyPending';

                IF @@ROWCOUNT > 0
                    INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Source, UpdatedBy)
                    VALUES (@TenantId, @ShipmentId, N'DutyPending', @NewStatus, N'Duty paid in full', N'System', @UserId);
            END
            """,
            new { TenantId = tenantId, DeclarationId = declarationId, UserId = userId }, tx, cancellationToken: ct));
    }

    public async Task<int> RecordExaminationAsync(
        int tenantId, int? userId, RecordCustomsExaminationRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Customs.Declarations WHERE TenantId = @TenantId AND Id = @DeclarationId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.DeclarationId },
            "CustomsDeclaration",
            request.DeclarationId,
            ct: ct);

        const string sql = """
            INSERT INTO Customs.Examinations (TenantId, DeclarationId, ExaminationDate, OfficerName, Findings, Status, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @DeclarationId, @ExaminationDate, @OfficerName, @Findings, @Status, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.DeclarationId,
            request.ExaminationDate,
            request.OfficerName,
            request.Findings,
            Status = request.Status.ToString(),
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<int> RaiseQueryAsync(
        int tenantId, int? userId, RaiseCustomsQueryRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Customs.Declarations WHERE TenantId = @TenantId AND Id = @DeclarationId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.DeclarationId },
            "CustomsDeclaration",
            request.DeclarationId,
            ct: ct);

        const string sql = """
            INSERT INTO Customs.Queries (TenantId, DeclarationId, QueryText, Status, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @DeclarationId, @QueryText, N'Open', @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            sql, new { TenantId = tenantId, request.DeclarationId, request.QueryText, UserId = userId }, cancellationToken: ct));
    }

    public async Task<bool> ResolveQueryAsync(
        int tenantId, int queryId, string responseText, CustomsQueryStatus status, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Customs.Queries
            SET ResponseText = @ResponseText,
                Status = @Status,
                ResolvedAt = CASE WHEN @Status = N'Resolved' THEN SYSUTCDATETIME() ELSE ResolvedAt END
            WHERE TenantId = @TenantId AND Id = @QueryId;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, QueryId = queryId, ResponseText = responseText, Status = status.ToString() }, cancellationToken: ct));
        return rows > 0;
    }

    public Task<int> RecordReleaseAsync(
        int tenantId, int? userId, RecordCustomsReleaseRequest request, CancellationToken ct = default)
        => CargoSql.ExecuteUniqueAsync(async () =>
        {
            using var conn = dbFactory.CreateConnection();
            conn.Open();
            using var tx = conn.BeginTransaction();

            var decl = await conn.QuerySingleOrNullAsync<(int ShipmentId, string DeclStatus)>(new CommandDefinition(
                "SELECT ShipmentId, Status FROM Customs.Declarations WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @DeclarationId AND IsDeleted = 0;",
                new { TenantId = tenantId, request.DeclarationId }, tx, cancellationToken: ct));

            if (decl is null)
                throw new NotFoundException("CustomsDeclaration", request.DeclarationId);

            var alreadyReleased = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Customs.Releases WHERE TenantId = @TenantId AND DeclarationId = @DeclarationId;",
                new { TenantId = tenantId, request.DeclarationId }, tx, cancellationToken: ct));
            if (alreadyReleased > 0)
                throw new ConflictException("A release order has already been recorded for this declaration.");

            var prevShipmentStatus = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                "SELECT Status FROM Cargo.Shipments WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0;",
                new { TenantId = tenantId, ShipmentId = decl.Value.ShipmentId }, tx, cancellationToken: ct));

            if (string.Equals(prevShipmentStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                throw new ConflictException("Cannot release a cancelled shipment.");

            await CargoSql.EnsureNoUnpaidDutyAsync(conn, tx, tenantId, decl.Value.ShipmentId, ct);

            const string insertRel = """
                INSERT INTO Customs.Releases (TenantId, DeclarationId, ShipmentId, ReleaseReference, GatePassNo, ReleaseDate, Remarks, CreatedBy)
                OUTPUT INSERTED.Id
                VALUES (@TenantId, @DeclarationId, @ShipmentId, @ReleaseReference, @GatePassNo, @ReleaseDate, @Remarks, @UserId);
                """;

            var releaseId = await conn.ExecuteScalarAsync<int>(new CommandDefinition(insertRel, new
            {
                TenantId = tenantId,
                request.DeclarationId,
                ShipmentId = decl.Value.ShipmentId,
                request.ReleaseReference,
                request.GatePassNo,
                request.ReleaseDate,
                request.Remarks,
                UserId = userId
            }, tx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition("""
                UPDATE Customs.Declarations SET Status = N'Released', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                WHERE TenantId = @TenantId AND Id = @DeclarationId;

                UPDATE Cargo.Shipments SET Status = N'CargoReleased', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UserId
                WHERE TenantId = @TenantId AND Id = @ShipmentId AND IsDeleted = 0
                  AND Status NOT IN (N'DeliveryPending', N'OutForDelivery', N'Delivered');

                INSERT INTO Cargo.ShipmentTracking (TenantId, ShipmentId, PreviousStatus, NewStatus, Remarks, Source, UpdatedBy)
                VALUES (@TenantId, @ShipmentId, @PreviousStatus, N'CargoReleased', N'Release Ref: ' + @ReleaseReference, N'Web', @UserId);
                """,
                new
                {
                    TenantId = tenantId,
                    request.DeclarationId,
                    ShipmentId = decl.Value.ShipmentId,
                    PreviousStatus = prevShipmentStatus,
                    request.ReleaseReference,
                    UserId = userId
                },
                tx, cancellationToken: ct));

            tx.Commit();
            return releaseId;
        }, "A release order has already been recorded for this declaration.");

    public async Task<int> AddShipmentDocumentAsync(
        int tenantId, int? userId, AddCargoDocumentRequest request, CancellationToken ct = default)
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
            INSERT INTO Cargo.ShipmentDocuments (TenantId, ShipmentId, DocumentType, FileName, StorageKey, MimeType, SizeBytes, ExpiryDate, UploadedBy)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @ShipmentId, @DocumentType, @FileName, @StorageKey, @MimeType, @SizeBytes, @ExpiryDate, @UserId);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.ShipmentId,
            request.DocumentType,
            request.FileName,
            request.StorageKey,
            request.MimeType,
            request.SizeBytes,
            request.ExpiryDate,
            UserId = userId
        }, cancellationToken: ct));
    }

    public async Task<bool> VerifyShipmentDocumentAsync(
        int tenantId, int documentId, int? userId, CargoDocumentVerificationStatus status, string? rejectionRemarks, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Cargo.ShipmentDocuments
            SET VerificationStatus = @Status,
                RejectionRemarks = @RejectionRemarks,
                VerifiedBy = @UserId,
                VerifiedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @DocumentId AND IsDeleted = 0;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            DocumentId = documentId,
            UserId = userId,
            Status = status.ToString(),
            RejectionRemarks = rejectionRemarks
        }, cancellationToken: ct));

        return rows > 0;
    }

    public async Task<CargoDocumentOcrResultDto?> GetDocumentOcrAsync(
        int tenantId, int documentId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP 1 Id, DocumentId, InvoiceNumber, SupplierName, ItemDescription,
                         Quantity, TotalValue, CurrencyCode, SuggestedHsCode,
                         RequiresHumanVerification, ExtractedAt, VerifiedBy, VerifiedAt
            FROM Cargo.DocumentOcrResults
            WHERE TenantId = @TenantId AND DocumentId = @DocumentId
            ORDER BY ExtractedAt DESC;
            """;

        return await conn.QueryFirstOrDefaultAsync<CargoDocumentOcrResultDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, DocumentId = documentId }, cancellationToken: ct));
    }

    public async Task<int> SaveDocumentOcrAsync(
        int tenantId, SaveCargoDocumentOcrRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await CargoSql.EnsureRecordExistsAsync(
            conn,
            "SELECT COUNT(1) FROM Cargo.ShipmentDocuments WHERE TenantId = @TenantId AND Id = @DocumentId AND IsDeleted = 0;",
            new { TenantId = tenantId, request.DocumentId },
            "ShipmentDocument",
            request.DocumentId,
            ct: ct);

        const string sql = """
            INSERT INTO Cargo.DocumentOcrResults (
                TenantId, DocumentId, InvoiceNumber, SupplierName, ItemDescription,
                Quantity, TotalValue, CurrencyCode, SuggestedHsCode, RequiresHumanVerification)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @DocumentId, @InvoiceNumber, @SupplierName, @ItemDescription,
                @Quantity, @TotalValue, @CurrencyCode, @SuggestedHsCode, 1);
            """;

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            request.DocumentId,
            request.InvoiceNumber,
            request.SupplierName,
            request.ItemDescription,
            request.Quantity,
            request.TotalValue,
            request.CurrencyCode,
            request.SuggestedHsCode
        }, cancellationToken: ct));
    }

    public async Task<bool> VerifyDocumentOcrAsync(
        int tenantId, int ocrId, int? userId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            UPDATE Cargo.DocumentOcrResults
            SET RequiresHumanVerification = 0,
                VerifiedBy = @UserId,
                VerifiedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @OcrId;
            """;

        var rows = await conn.ExecuteAsync(new CommandDefinition(
            sql, new { TenantId = tenantId, OcrId = ocrId, UserId = userId }, cancellationToken: ct));
        return rows > 0;
    }

    private sealed record DeclarationRow(
        int Id, int ShipmentId, string DeclarationType, string GdNumber, DateTime GdDate,
        string CustomsStation, string? Collectorate, string CustomsChannel, string? PswReference,
        int? ClearingAgentUserId, string Status, string? Remarks, DateTime CreatedAt);

    private sealed record ItemRow(
        int Id, int DeclarationId, string HsCode, string Description, decimal Quantity,
        string UnitOfMeasure, decimal CustomsValue, string CurrencyCode);

    private sealed record AssessmentRow(
        int Id, int DeclarationId, string? AssessmentReference, DateTime AssessmentDate,
        decimal TotalAssessedAmount, string CurrencyCode, bool IsEstimated, string Status, string? Notes);

    private sealed record LineRow(
        int Id, int AssessmentId, string TaxType, decimal RatePercent, decimal TaxableBase,
        decimal Amount, string CurrencyCode);

    private sealed record ExamRow(
        int Id, int DeclarationId, DateTime ExaminationDate, string? OfficerName, string? Findings, string Status);

    private sealed record QueryRow(
        int Id, int DeclarationId, string QueryText, string? ResponseText, string Status,
        DateTime RaisedAt, DateTime? ResolvedAt);
}
