using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.Subscriptions.RecordPayment;

/// <summary>
/// Records money received against one invoice. The same idempotency key records it once,
/// however often the request is repeated. A partial amount is allowed; the status lifts only
/// when nothing is overdue any more.
/// </summary>
public sealed record RecordSubscriptionPaymentCommand(
    int TenantId,
    int InvoiceId,
    decimal Amount,
    string CurrencyCode,
    DateOnly ReceivedOn,
    string Method,
    string Reference,
    Guid IdempotencyKey,
    string Reason,
    string? ProofFileName,
    string? ProofContentType,
    byte[]? ProofContent,
    bool EmailReceipt = false,
    bool Preview = false) : IRequest<ApiResponse<SubscriptionActionResultDto>>;

public sealed class RecordSubscriptionPaymentCommandValidator : AbstractValidator<RecordSubscriptionPaymentCommand>
{
    public const int MaxProofBytes = 10 * 1024 * 1024;

    private static readonly string[] ProofExtensions = [".pdf", ".png", ".jpg", ".jpeg", ".webp"];

    public RecordSubscriptionPaymentCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("The amount must be more than zero.");
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3);

        When(x => !x.Preview, () =>
        {
            RuleFor(x => x.Method).NotEmpty().MaximumLength(50);
            RuleFor(x => x.Reference).NotEmpty().WithMessage("A payment reference is required.").MaximumLength(100);
            RuleFor(x => x.IdempotencyKey).NotEmpty();
            RuleFor(x => x.ReceivedOn).Must(d => d <= DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
                .WithMessage("The received date cannot be in the future.");
            RuleFor(x => x.ProofContent).NotNull().WithMessage("Attach the proof of payment.")
                .Must(c => c is null || c.Length is > 0 and <= MaxProofBytes)
                .WithMessage("The proof must be a file of at most 10 MB.");
            RuleFor(x => x.ProofFileName).NotEmpty().WithMessage("Attach the proof of payment.")
                .Must(n => n is null || ProofExtensions.Contains(Path.GetExtension(n).ToLowerInvariant()))
                .WithMessage("The proof must be a PDF or an image (PNG, JPG, WEBP).");
        });
    }
}

public sealed class RecordSubscriptionPaymentCommandHandler(
    ISubscriptionRepository repository,
    SubscriptionOperations operations,
    IFileStorageService files,
    ISubscriptionNotifier notifier)
    : IRequestHandler<RecordSubscriptionPaymentCommand, ApiResponse<SubscriptionActionResultDto>>
{
    public async Task<ApiResponse<SubscriptionActionResultDto>> Handle(RecordSubscriptionPaymentCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.RecordPayment);

        var utcNow = context.UtcNow;
        var state = await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var today = state.Today(utcNow);

        if (request.Preview)
            return ApiResponse<SubscriptionActionResultDto>.SuccessResponse(await PreviewAsync(request, state, today, ct));

        string? proofPath = null;
        string? proofName = null;
        if (request.ProofContent is { Length: > 0 } content)
        {
            proofName = Path.GetFileName(request.ProofFileName!);
            await using var stream = new MemoryStream(content, writable: false);
            var stored = await files.SaveAsync(
                stream, proofName, request.ProofContentType ?? "application/octet-stream",
                $"subscription-proofs/{request.TenantId}", ct);
            proofPath = stored.StorageKey;
        }

        var result = await repository.RecordPaymentAsync(
            request.TenantId, request.InvoiceId,
            new PaymentInput(request.Amount, request.CurrencyCode.Trim().ToUpperInvariant(), request.ReceivedOn,
                request.Method.Trim(), request.Reference.Trim(), proofName, proofPath, request.IdempotencyKey, request.Reason.Trim()),
            context.Actor, utcNow, ct);

        if (!result.Replayed)
        {
            await operations.AfterChangeAsync(request.TenantId, ct);
            await operations.AuditWriteAsync(request.TenantId, "RecordPayment", request.Reason, new
            {
                invoice = result.InvoiceNumber,
                request.Amount,
                request.CurrencyCode,
                request.Reference,
                invoiceStatus = result.InvoiceStatus,
                statusBefore = result.Subscription.PreviousStatus.ToString(),
                statusAfter = result.Subscription.State.Status.ToString()
            }, ct);

            if (request.EmailReceipt)
                await notifier.SendReceiptAsync(request.TenantId, result.InvoiceNumber, request.Amount, request.CurrencyCode, request.Reference, ct);
        }

        var money = SubscriptionBannerBuilder.Money(request.Amount, request.CurrencyCode);
        var message = result.Replayed
            ? $"This payment was already recorded against {result.InvoiceNumber}."
            : $"Recorded {money} against {result.InvoiceNumber}. The subscription is {result.Subscription.State.Status.Display()}.";
        return ApiResponse<SubscriptionActionResultDto>.SuccessResponse(new SubscriptionActionResultDto(
            result.Subscription.State.Status, SubscriptionOperations.RowVersion(result.Subscription.State), message), message);
    }

    /// <summary>"What happens": the invoice and the status after this amount, by the same rules.</summary>
    private async Task<SubscriptionActionResultDto> PreviewAsync(
        RecordSubscriptionPaymentCommand request, SubscriptionState state, DateOnly today, CancellationToken ct)
    {
        var invoices = await repository.GetInvoicesAsync(request.TenantId, today, ct);
        var invoice = invoices.FirstOrDefault(i => i.Id == request.InvoiceId)
                      ?? throw new NotFoundException("Invoice", request.InvoiceId);
        if (request.Amount > invoice.Balance)
            throw new SubscriptionRuleException(
                $"The amount cannot be more than the balance of {SubscriptionBannerBuilder.Money(invoice.Balance, invoice.CurrencyCode)}.");

        var settles = request.Amount >= invoice.Balance;
        var stillOpen = invoices
            .Where(i => i.Kind == InvoiceDraft.KindInvoice && i.Balance > 0
                        && i.Status is InvoiceDraft.StatusOpen or InvoiceDraft.StatusPartiallyPaid
                        && !(i.Id == invoice.Id && settles))
            .ToList();
        DateOnly? oldestDue = stillOpen.Count == 0 ? null : stillOpen.Min(i => i.DueOn);
        var paidThrough = settles && invoice.PeriodEnd is { } end && (state.PaidThrough is null || end > state.PaidThrough)
            ? end
            : state.PaidThrough;

        var after = state with { OldestUnpaidDueOn = oldestDue, PaidThrough = paidThrough };
        var statusAfter = SubscriptionEvaluator.Evaluate(after.Snapshot(), today);
        var access = SubscriptionEvaluator.AccessFor(statusAfter);
        var paidThroughText = paidThrough is { } p ? $" · paid through {p:d MMM yyyy}" : string.Empty;

        var lines = new List<PreviewLineDto>
        {
            new("Invoice", invoice.IsOverdue ? "Overdue" : invoice.Status, settles ? "Paid" : "Partially paid", settles ? "good" : "warn", true),
            new("Status", state.Status.Display(), statusAfter.Display() + (settles ? paidThroughText : string.Empty),
                access == AccessLevel.Full ? "good" : access == AccessLevel.ReadOnly ? "warn" : "bad", true),
            new("Balance left on this invoice", null,
                SubscriptionBannerBuilder.Money(invoice.Balance - request.Amount, invoice.CurrencyCode))
        };

        var notes = new List<string> { "A partial amount is allowed. The status lifts only when nothing is overdue." };
        if (state.IsManualHold)
            notes.Add("This subscription is on a manual hold. A payment does not lift it; use Reactivate.");

        return new SubscriptionActionResultDto(state.Status, SubscriptionOperations.RowVersion(state), "Preview",
            new ConsequencePreviewDto("What happens", lines, notes));
    }
}
