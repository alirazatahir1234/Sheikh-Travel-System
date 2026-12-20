using System.Data;
using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.GetInvoiceDocument;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class SubscriptionRepository
{
    private sealed class InvoiceRow
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public string? LegacyNumber { get; set; }
        public string Kind { get; set; } = InvoiceDraft.KindInvoice;
        public string Source { get; set; } = InvoiceDraft.SourceLegacy;
        public string? PlanName { get; set; }
        public DateTime? PeriodStart { get; set; }
        public DateTime? PeriodEnd { get; set; }
        public decimal Amount { get; set; }
        public decimal AmountPaid { get; set; }
        public string CurrencyCode { get; set; } = "PKR";
        public DateTime? IssuedOn { get; set; }
        public DateTime IssuedDate { get; set; }
        public DateTime? DueOn { get; set; }
        public DateTime? DueDate { get; set; }
        public string Status { get; set; } = InvoiceDraft.StatusOpen;
        public string? LinesJson { get; set; }
        public string? Notes { get; set; }
        public DateTime? EmailSentAt { get; set; }
    }

    private const string InvoiceSelect = """
        SELECT Id, InvoiceNumber, LegacyNumber, Kind, Source, PlanName, PeriodStart, PeriodEnd, Amount, AmountPaid,
               CurrencyCode, IssuedOn, IssuedDate, DueOn, DueDate, Status, LinesJson, Notes, EmailSentAt
        FROM TenantInvoices
        """;

    private static SubscriptionInvoiceDto ToInvoiceDto(InvoiceRow row, DateOnly today)
    {
        var issuedOn = Date(row.IssuedOn) ?? Date(row.IssuedDate);
        var dueOn = Date(row.DueOn) ?? Date(row.DueDate) ?? issuedOn;
        var balance = row.Amount - row.AmountPaid;
        var isCreditNote = row.Kind == InvoiceDraft.KindCreditNote;
        var collectable = !isCreditNote && balance > 0
                          && row.Status is InvoiceDraft.StatusOpen or InvoiceDraft.StatusPartiallyPaid;
        var isOverdue = collectable && today > dueOn;

        IReadOnlyList<InvoiceLineDto> lines = [];
        if (!string.IsNullOrWhiteSpace(row.LinesJson))
        {
            try
            {
                lines = (JsonSerializer.Deserialize<List<InvoiceLine>>(row.LinesJson, Json) ?? [])
                    .Select(l => new InvoiceLineDto(l.Description, l.Quantity, l.UnitPrice, l.Amount)).ToList();
            }
            catch (JsonException) { }
        }

        if (lines.Count == 0)
            lines = [new InvoiceLineDto(row.PlanName is null ? "Subscription" : $"{row.PlanName} subscription", 1, row.Amount, row.Amount)];

        // What an invoice's state allows (design S7).
        IReadOnlyList<string> actions = isCreditNote
            ? ["Pdf"]
            : row.Status switch
            {
                InvoiceDraft.StatusOpen when row.AmountPaid == 0 => ["RecordPayment", "Send", "Pdf", "Void"],
                InvoiceDraft.StatusOpen or InvoiceDraft.StatusPartiallyPaid => ["RecordPayment", "Send", "Pdf"],
                InvoiceDraft.StatusPaid => ["Pdf", "Send", "CreditNote"],
                _ => ["Pdf"]
            };

        return new SubscriptionInvoiceDto(
            row.Id, row.InvoiceNumber, row.LegacyNumber, row.Kind, row.Source, row.PlanName,
            Date(row.PeriodStart), Date(row.PeriodEnd), row.Amount, row.AmountPaid, balance, row.CurrencyCode,
            issuedOn, dueOn, row.Status, isOverdue, isOverdue ? today.DayNumber - dueOn.DayNumber : 0,
            lines, row.Notes, row.EmailSentAt, actions);
    }

    public async Task<IReadOnlyList<SubscriptionInvoiceDto>> GetInvoicesAsync(int tenantId, DateOnly today, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<InvoiceRow>(new CommandDefinition(
            InvoiceSelect + " WHERE TenantId = @TenantId ORDER BY COALESCE(IssuedOn, CAST(IssuedDate AS DATE)) DESC, Id DESC",
            new { TenantId = tenantId }, cancellationToken: ct));
        return rows.Select(r => ToInvoiceDto(r, today)).ToList();
    }

    public async Task<SubscriptionInvoiceDto?> GetInvoiceAsync(int tenantId, int invoiceId, DateOnly today, CancellationToken ct = default)
    {
        using var connection = Open();
        var row = await connection.QuerySingleOrDefaultAsync<InvoiceRow>(new CommandDefinition(
            InvoiceSelect + " WHERE TenantId = @TenantId AND Id = @Id",
            new { TenantId = tenantId, Id = invoiceId }, cancellationToken: ct));
        return row is null ? null : ToInvoiceDto(row, today);
    }

    private sealed class PaymentRow
    {
        public int Id { get; set; }
        public DateTime? ReceivedOn { get; set; }
        public DateTime PaidAt { get; set; }
        public decimal Amount { get; set; }
        public string CurrencyCode { get; set; } = "PKR";
        public string? PaymentMethod { get; set; }
        public string? Reference { get; set; }
        public int? InvoiceId { get; set; }
        public string? InvoiceNumber { get; set; }
        public string? ProofFileName { get; set; }
        public string? RecordedByName { get; set; }
        public string Status { get; set; } = "Completed";
    }

    public async Task<IReadOnlyList<SubscriptionPaymentDto>> GetPaymentsAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        // Money only: rows the old job wrote for lifecycle events carry Kind = 'LegacyEvent'.
        var rows = await connection.QueryAsync<PaymentRow>(new CommandDefinition("""
            SELECT h.Id, h.ReceivedOn, h.PaidAt, h.Amount, h.CurrencyCode, h.PaymentMethod, h.Reference,
                   h.InvoiceId, i.InvoiceNumber, h.ProofFileName, h.RecordedByName, h.Status
            FROM TenantBillingHistory h
            LEFT JOIN TenantInvoices i ON i.Id = h.InvoiceId AND i.TenantId = h.TenantId
            WHERE h.TenantId = @TenantId AND h.Kind = N'Payment'
            ORDER BY COALESCE(h.ReceivedOn, CAST(h.PaidAt AS DATE)) DESC, h.Id DESC
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.Select(r => new SubscriptionPaymentDto(
            r.Id, Date(r.ReceivedOn) ?? Date(r.PaidAt), r.Amount, r.CurrencyCode, r.PaymentMethod, r.Reference,
            r.InvoiceId, r.InvoiceNumber, r.ProofFileName, !string.IsNullOrWhiteSpace(r.ProofFileName),
            r.RecordedByName, r.Status)).ToList();
    }

    public async Task<(string? Path, string? FileName)> GetPaymentProofAsync(int tenantId, int paymentId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.QuerySingleOrDefaultAsync<(string? Path, string? FileName)>(new CommandDefinition("""
            SELECT ProofPath AS Path, ProofFileName AS FileName
            FROM TenantBillingHistory
            WHERE TenantId = @TenantId AND Id = @Id AND Kind = N'Payment'
            """, new { TenantId = tenantId, Id = paymentId }, cancellationToken: ct));
    }

    public async Task<string?> GetBillingEmailAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            PlatformRepository.ResolveBillingEmailSql, new { TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<InvoicePartyRecord> GetInvoicePartyAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.QuerySingleOrDefaultAsync<InvoicePartyRecord>(new CommandDefinition("""
            SELECT LegalName, CompanyTRN, BillingAddress, BillingContactName
            FROM TenantBilling
            WHERE TenantId = @TenantId
            """, new { TenantId = tenantId }, cancellationToken: ct))
            ?? new InvoicePartyRecord();
    }

    public async Task MarkInvoiceEmailedAsync(int tenantId, int invoiceId, CancellationToken ct = default)
    {
        using var connection = Open();
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE TenantInvoices SET EmailSentAt = SYSUTCDATETIME() WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = invoiceId, TenantId = tenantId }, cancellationToken: ct));
    }

    // ── Writing invoices ────────────────────────────────────────────────────────────────────

    private static SubscriptionEventDraft InvoiceIssuedEvent(InvoiceDraft draft, string number)
        => new(
            draft.Kind == InvoiceDraft.KindCreditNote ? "CreditNoteIssued" : "InvoiceIssued",
            SubscriptionEventDraft.CategoryMoney,
            $"{(draft.Kind == InvoiceDraft.KindCreditNote ? "Credit note" : "Invoice")} issued: {number} · {SubscriptionBannerBuilder.Money(draft.Amount, draft.CurrencyCode)}",
            draft.Notes,
            Data: new { number, draft.Amount, draft.CurrencyCode, draft.Source, draft.PeriodStart, draft.PeriodEnd, draft.DueOn });

    /// <summary>
    /// Numbers and inserts an invoice or credit note. A renewal invoice for a period that already
    /// has one is skipped (null), which is what makes the engine safe to run twice. Open credit is
    /// applied to a new invoice straight away.
    /// </summary>
    private static async Task<(int Id, string Number, List<SubscriptionEventDraft> CreditEvents)?> InsertInvoiceAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, InvoiceDraft draft, SubscriptionActor actor,
        DateTimeOffset utcNow, CancellationToken ct, int? relatedInvoiceId = null)
    {
        var isCreditNote = draft.Kind == InvoiceDraft.KindCreditNote;
        var isRenewal = !isCreditNote && draft.Source == InvoiceDraft.SourceRenewal && draft.PeriodStart is not null;

        if (isRenewal)
        {
            var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM TenantInvoices
                WHERE TenantId = @TenantId AND Kind = N'Invoice' AND Status <> N'Void'
                  AND Source IN (N'Renewal', N'Legacy') AND PeriodStart = @PeriodStart
                """, new { TenantId = tenantId, PeriodStart = Db(draft.PeriodStart) }, transaction: tx, cancellationToken: ct));
            if (exists > 0) return null;
        }

        var sequence = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT NEXT VALUE FOR dbo.SubscriptionInvoiceNumberSeq", transaction: tx, cancellationToken: ct));
        var number = isCreditNote
            ? SubscriptionInvoiceNumber.FormatCreditNote(draft.IssuedOn.Year, sequence)
            : SubscriptionInvoiceNumber.Format(draft.IssuedOn.Year, sequence);

        // A credit note with nothing on it (complimentary period) is settled the moment it exists.
        var status = isCreditNote && draft.Amount <= 0 ? InvoiceDraft.StatusPaid : InvoiceDraft.StatusOpen;
        decimal? exchangeRate = SubscriptionPlanPricing.IsPkr(draft.CurrencyCode) ? SubscriptionPlanPricing.UsdToPkrRate : null;

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO TenantInvoices (
                TenantId, InvoiceNumber, PlanName, Amount, CurrencyCode, Status, IssuedDate, DueDate, CreatedAt,
                BillingPeriodStart, BillingPeriodEnd, ExchangeRateUsed,
                Kind, Source, AmountPaid, PeriodStart, PeriodEnd, IssuedOn, DueOn, LinesJson, Notes,
                PlanVersionId, Units, UnitPrice, RelatedInvoiceId, CreatedByUserId)
            VALUES (
                @TenantId, @Number, @PlanName, @Amount, @CurrencyCode, @Status, @Now, @DueOn, @Now,
                @LegacyPeriodStart, @LegacyPeriodEnd, @ExchangeRate,
                @Kind, @Source, 0, @PeriodStart, @PeriodEnd, @IssuedOn, @DueOn, @LinesJson, @Notes,
                @PlanVersionId, @Units, @UnitPrice, @RelatedInvoiceId, @UserId);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            Number = number,
            draft.PlanName,
            draft.Amount,
            draft.CurrencyCode,
            Status = status,
            Now = utcNow.UtcDateTime,
            DueOn = Db(draft.DueOn),
            // The older period columns stay filled for renewal invoices only: their unique
            // index must not see two documents for one period.
            LegacyPeriodStart = isRenewal ? Db(draft.PeriodStart) : null,
            LegacyPeriodEnd = isRenewal ? Db(draft.PeriodEnd?.AddDays(1)) : null,
            ExchangeRate = exchangeRate,
            draft.Kind,
            draft.Source,
            PeriodStart = Db(draft.PeriodStart),
            PeriodEnd = Db(draft.PeriodEnd),
            IssuedOn = Db(draft.IssuedOn),
            LinesJson = JsonSerializer.Serialize(draft.Lines, Json),
            Notes = Truncate(draft.Notes, 500),
            draft.PlanVersionId,
            draft.Units,
            draft.UnitPrice,
            RelatedInvoiceId = relatedInvoiceId,
            actor.UserId
        }, transaction: tx, cancellationToken: ct));

        var creditEvents = new List<SubscriptionEventDraft>();
        if (!isCreditNote && draft.Amount > 0)
            creditEvents = await ApplyOpenCreditAsync(connection, tx, tenantId, id, number, draft.Amount, draft.CurrencyCode, utcNow, ct);

        return (id, number, creditEvents);
    }

    private sealed class CreditRow
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public decimal Available { get; set; }
    }

    /// <summary>Uses open credit notes, oldest first, against a new invoice.</summary>
    private static async Task<List<SubscriptionEventDraft>> ApplyOpenCreditAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, int invoiceId, string invoiceNumber,
        decimal invoiceAmount, string currencyCode, DateTimeOffset utcNow, CancellationToken ct)
    {
        var events = new List<SubscriptionEventDraft>();
        var credits = (await connection.QueryAsync<CreditRow>(new CommandDefinition("""
            SELECT Id, InvoiceNumber, Amount - AmountPaid AS Available
            FROM TenantInvoices WITH (UPDLOCK)
            WHERE TenantId = @TenantId AND Kind = N'CreditNote' AND Status = N'Open'
              AND Amount - AmountPaid > 0 AND CurrencyCode = @CurrencyCode
            ORDER BY Id
            """, new { TenantId = tenantId, CurrencyCode = currencyCode }, transaction: tx, cancellationToken: ct))).ToList();

        var remaining = invoiceAmount;
        foreach (var credit in credits)
        {
            if (remaining <= 0) break;
            var use = Math.Min(credit.Available, remaining);
            remaining -= use;

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantInvoices
                SET AmountPaid = AmountPaid + @Use,
                    Status = CASE WHEN Amount - (AmountPaid + @Use) <= 0 THEN N'Paid' ELSE Status END
                WHERE Id = @CreditId AND TenantId = @TenantId;

                UPDATE TenantInvoices
                SET AmountPaid = AmountPaid + @Use,
                    Status = CASE WHEN Amount - (AmountPaid + @Use) <= 0 THEN N'Paid' ELSE N'PartiallyPaid' END,
                    PaidDate = CASE WHEN Amount - (AmountPaid + @Use) <= 0 THEN @Now ELSE PaidDate END
                WHERE Id = @InvoiceId AND TenantId = @TenantId;
                """, new { Use = use, CreditId = credit.Id, InvoiceId = invoiceId, TenantId = tenantId, Now = utcNow.UtcDateTime },
                transaction: tx, cancellationToken: ct));

            events.Add(new SubscriptionEventDraft("CreditApplied", SubscriptionEventDraft.CategoryMoney,
                $"Credit {credit.InvoiceNumber} applied to {invoiceNumber}: {SubscriptionBannerBuilder.Money(use, currencyCode)}"));
        }

        if (remaining < invoiceAmount)
            await RecomputePaidThroughAsync(connection, tx, tenantId, ct);
        return events;
    }

    /// <summary>Paid through = end of the latest fully paid period. It never moves backwards.</summary>
    private static Task RecomputePaidThroughAsync(IDbConnection connection, IDbTransaction tx, int tenantId, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            UPDATE s
            SET PaidThrough = x.MaxEnd, PaidThroughUtc = x.MaxEnd
            FROM TenantSubscriptions s
            CROSS APPLY (
                SELECT MAX(i.PeriodEnd) AS MaxEnd
                FROM TenantInvoices i
                WHERE i.TenantId = s.TenantId AND i.Kind = N'Invoice' AND i.Status = N'Paid' AND i.PeriodEnd IS NOT NULL
            ) x
            WHERE s.TenantId = @TenantId
              AND x.MaxEnd IS NOT NULL
              AND (s.PaidThrough IS NULL OR x.MaxEnd > s.PaidThrough);
            """, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));

    private sealed class InvoiceForPayment
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public decimal AmountPaid { get; set; }
        public string CurrencyCode { get; set; } = "PKR";
        public string Status { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string? PlanName { get; set; }
    }

    private static Task<InvoiceForPayment?> LockInvoiceAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, int invoiceId, CancellationToken ct)
        => connection.QuerySingleOrDefaultAsync<InvoiceForPayment>(new CommandDefinition("""
            SELECT Id, InvoiceNumber, Amount, AmountPaid, CurrencyCode, Status, Kind, PlanName
            FROM TenantInvoices WITH (UPDLOCK, ROWLOCK)
            WHERE Id = @Id AND TenantId = @TenantId
            """, new { Id = invoiceId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));

    public async Task<PaymentResult> RecordPaymentAsync(
        int tenantId, int invoiceId, PaymentInput payment, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();

        // The subscription row is the lock every write for this tenant takes first.
        var state = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
                    ?? throw new NotFoundException("Subscription", tenantId);

        var replay = await connection.QuerySingleOrDefaultAsync<(int Id, int TenantId, int? InvoiceId)>(new CommandDefinition("""
            SELECT Id, TenantId, InvoiceId FROM TenantBillingHistory WHERE IdempotencyKey = @Key
            """, new { Key = payment.IdempotencyKey }, transaction: tx, cancellationToken: ct));

        var invoice = await LockInvoiceAsync(connection, tx, tenantId, invoiceId, ct)
                      ?? throw new NotFoundException("Invoice", invoiceId);

        if (replay.Id != 0)
        {
            if (replay.TenantId != tenantId || replay.InvoiceId != invoiceId)
                throw new ConflictException("This idempotency key was already used for another payment.");

            tx.Commit();
            return new PaymentResult(replay.Id, true, invoice.InvoiceNumber, invoice.Status,
                invoice.Amount - invoice.AmountPaid, new SubscriptionMutationResult(state, state.Status, false, []));
        }

        if (invoice.Kind != InvoiceDraft.KindInvoice
            || invoice.Status is not (InvoiceDraft.StatusOpen or InvoiceDraft.StatusPartiallyPaid))
            throw new SubscriptionRuleException($"{invoice.InvoiceNumber} is {invoice.Status}; it cannot take a payment.");
        if (!string.Equals(invoice.CurrencyCode, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            throw new SubscriptionRuleException($"The payment must be in the invoice's currency ({invoice.CurrencyCode}).");

        var balance = invoice.Amount - invoice.AmountPaid;
        if (payment.Amount <= 0 || payment.Amount > balance)
            throw new SubscriptionRuleException(
                $"The amount must be more than zero and not more than the balance of {SubscriptionBannerBuilder.Money(balance, invoice.CurrencyCode)}.");

        var paymentId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO TenantBillingHistory (
                TenantId, InvoiceId, Amount, CurrencyCode, PaymentMethod, Status, Reference, Notes, PaidAt,
                Kind, ReceivedOn, ProofFileName, ProofPath, RecordedByUserId, RecordedByName, IdempotencyKey)
            VALUES (
                @TenantId, @InvoiceId, @Amount, @CurrencyCode, @Method, N'Completed', @Reference, @Notes, @Now,
                N'Payment', @ReceivedOn, @ProofFileName, @ProofPath, @UserId, @UserName, @Key);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            InvoiceId = invoiceId,
            payment.Amount,
            CurrencyCode = invoice.CurrencyCode,
            payment.Method,
            Reference = Truncate(payment.Reference, 100),
            Notes = Truncate(payment.Reason, 500),
            Now = utcNow.UtcDateTime,
            ReceivedOn = Db(payment.ReceivedOn),
            payment.ProofFileName,
            payment.ProofPath,
            actor.UserId,
            UserName = Truncate(actor.Name, 200),
            Key = payment.IdempotencyKey
        }, transaction: tx, cancellationToken: ct));

        var fullyPaid = payment.Amount >= balance;
        var newStatus = fullyPaid ? InvoiceDraft.StatusPaid : InvoiceDraft.StatusPartiallyPaid;
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantInvoices
            SET AmountPaid = AmountPaid + @Amount,
                Status = @Status,
                PaidDate = CASE WHEN @FullyPaid = 1 THEN @Now ELSE PaidDate END
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new { payment.Amount, Status = newStatus, FullyPaid = fullyPaid, Now = utcNow.UtcDateTime, Id = invoiceId, TenantId = tenantId },
            transaction: tx, cancellationToken: ct));

        if (fullyPaid) await RecomputePaidThroughAsync(connection, tx, tenantId, ct);

        var paymentEvent = new SubscriptionEventDraft("PaymentRecorded", SubscriptionEventDraft.CategoryMoney,
            $"Payment recorded: {SubscriptionBannerBuilder.Money(payment.Amount, invoice.CurrencyCode)} · {payment.Reference} → {invoice.InvoiceNumber}",
            payment.Reason,
            Data: new
            {
                paymentId,
                invoice = invoice.InvoiceNumber,
                payment.Amount,
                invoice.CurrencyCode,
                payment.Method,
                payment.Reference,
                payment.ReceivedOn,
                hasProof = payment.ProofFileName is not null,
                invoiceStatus = new { before = invoice.Status, after = newStatus }
            });

        var result = await MutateInTransactionAsync(
            connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, [paymentEvent]);
        tx.Commit();

        var fresh = await LoadStateAsync(connection, null, tenantId, false, utcNow, ct);
        return new PaymentResult(paymentId, false, invoice.InvoiceNumber, newStatus, balance - payment.Amount,
            fresh is null ? result : result with { State = fresh });
    }

    public async Task<SubscriptionMutationResult> VoidInvoiceAsync(
        int tenantId, int invoiceId, string reason, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        _ = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
            ?? throw new NotFoundException("Subscription", tenantId);
        var invoice = await LockInvoiceAsync(connection, tx, tenantId, invoiceId, ct)
                      ?? throw new NotFoundException("Invoice", invoiceId);

        if (invoice.Kind != InvoiceDraft.KindInvoice || invoice.Status != InvoiceDraft.StatusOpen || invoice.AmountPaid > 0)
            throw new SubscriptionRuleException(
                $"{invoice.InvoiceNumber} cannot be voided: only an open invoice with nothing paid can. Issue a credit note instead.");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantInvoices
            SET Status = N'Void', VoidedAtUtc = @Now, VoidedByUserId = @UserId, VoidReason = @Reason
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new { Now = utcNow.UtcDateTime, actor.UserId, Reason = Truncate(reason, 500), Id = invoiceId, TenantId = tenantId },
            transaction: tx, cancellationToken: ct));

        var voided = new SubscriptionEventDraft("InvoiceVoided", SubscriptionEventDraft.CategoryMoney,
            $"Invoice voided: {invoice.InvoiceNumber} · {SubscriptionBannerBuilder.Money(invoice.Amount, invoice.CurrencyCode)}",
            reason, Data: new { invoice = invoice.InvoiceNumber, invoice.Amount, invoice.CurrencyCode });

        var result = await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, [voided]);
        tx.Commit();

        var fresh = await LoadStateAsync(connection, null, tenantId, false, utcNow, ct);
        return fresh is null ? result : result with { State = fresh };
    }

    public async Task<string> IssueCreditNoteAsync(
        int tenantId, int invoiceId, decimal amount, string reason, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        var state = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
                    ?? throw new NotFoundException("Subscription", tenantId);
        var invoice = await LockInvoiceAsync(connection, tx, tenantId, invoiceId, ct)
                      ?? throw new NotFoundException("Invoice", invoiceId);

        if (invoice.Kind != InvoiceDraft.KindInvoice || invoice.Status == InvoiceDraft.StatusVoid)
            throw new SubscriptionRuleException($"{invoice.InvoiceNumber} cannot take a credit note.");
        if (amount <= 0 || amount > invoice.Amount)
            throw new SubscriptionRuleException(
                $"The credit must be more than zero and not more than the invoice total of {SubscriptionBannerBuilder.Money(invoice.Amount, invoice.CurrencyCode)}.");

        var today = state.Today(utcNow);
        var draft = new InvoiceDraft(
            InvoiceDraft.KindCreditNote, InvoiceDraft.SourceManual, null, null, today, today, amount, invoice.CurrencyCode,
            [new InvoiceLine($"Credit against {invoice.InvoiceNumber}", 1, amount, amount)],
            invoice.PlanName ?? state.PlanName, state.PlanVersionId, Notes: reason);
        var inserted = await InsertInvoiceAsync(connection, tx, tenantId, draft, actor, utcNow, ct, invoiceId)
                       ?? throw new InvalidOperationException("A credit note is never skipped.");

        var events = new List<SubscriptionEventDraft> { InvoiceIssuedEvent(draft, inserted.Number) };

        // Credit first settles what is still open on the invoice it was raised against.
        var balance = invoice.Amount - invoice.AmountPaid;
        var use = Math.Min(balance, amount);
        if (use > 0)
        {
            var settles = use >= balance;
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantInvoices
                SET AmountPaid = AmountPaid + @Use,
                    Status = CASE WHEN @Settles = 1 THEN N'Paid' ELSE N'PartiallyPaid' END,
                    PaidDate = CASE WHEN @Settles = 1 THEN @Now ELSE PaidDate END
                WHERE Id = @InvoiceId AND TenantId = @TenantId;

                UPDATE TenantInvoices
                SET AmountPaid = AmountPaid + @Use,
                    Status = CASE WHEN Amount - (AmountPaid + @Use) <= 0 THEN N'Paid' ELSE Status END
                WHERE Id = @CreditId AND TenantId = @TenantId;
                """, new { Use = use, Settles = settles, Now = utcNow.UtcDateTime, InvoiceId = invoiceId, CreditId = inserted.Id, TenantId = tenantId },
                transaction: tx, cancellationToken: ct));
            if (settles) await RecomputePaidThroughAsync(connection, tx, tenantId, ct);
            events.Add(new SubscriptionEventDraft("CreditApplied", SubscriptionEventDraft.CategoryMoney,
                $"Credit {inserted.Number} applied to {invoice.InvoiceNumber}: {SubscriptionBannerBuilder.Money(use, invoice.CurrencyCode)}"));
        }

        await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, events);
        tx.Commit();
        return inserted.Number;
    }

    public async Task<(int InvoiceId, string Number)> CreateManualInvoiceAsync(
        int tenantId, InvoiceDraft draft, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        _ = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
            ?? throw new NotFoundException("Subscription", tenantId);

        var inserted = await InsertInvoiceAsync(connection, tx, tenantId, draft, actor, utcNow, ct)
                       ?? throw new SubscriptionRuleException("An invoice already exists for that service period.");
        var events = new List<SubscriptionEventDraft> { InvoiceIssuedEvent(draft, inserted.Number) };
        events.AddRange(inserted.CreditEvents);

        await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, events);
        tx.Commit();
        return (inserted.Id, inserted.Number);
    }
}
