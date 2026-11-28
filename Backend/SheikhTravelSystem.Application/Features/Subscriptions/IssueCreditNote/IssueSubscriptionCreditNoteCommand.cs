using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.IssueCreditNote;

/// <summary>
/// A credit note against an invoice. It first settles what is still open on that invoice; the
/// rest stays as credit and is used on the next invoice.
/// </summary>
public sealed record IssueSubscriptionCreditNoteCommand(int TenantId, int InvoiceId, decimal Amount, string Reason)
    : IRequest<ApiResponse<string>>;

public sealed class IssueSubscriptionCreditNoteCommandValidator : AbstractValidator<IssueSubscriptionCreditNoteCommand>
{
    public IssueSubscriptionCreditNoteCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("The credit must be more than zero.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500);
    }
}

public sealed class IssueSubscriptionCreditNoteCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<IssueSubscriptionCreditNoteCommand, ApiResponse<string>>
{
    public async Task<ApiResponse<string>> Handle(IssueSubscriptionCreditNoteCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.RecordPayment);

        var number = await repository.IssueCreditNoteAsync(
            request.TenantId, request.InvoiceId, request.Amount, request.Reason.Trim(), context.Actor, context.UtcNow, ct);
        await operations.AfterChangeAsync(request.TenantId, ct);
        await operations.AuditWriteAsync(request.TenantId, "IssueCreditNote", request.Reason,
            new { invoiceId = request.InvoiceId, creditNote = number, request.Amount }, ct);
        return ApiResponse<string>.SuccessResponse(number, $"Credit note {number} issued.");
    }
}
