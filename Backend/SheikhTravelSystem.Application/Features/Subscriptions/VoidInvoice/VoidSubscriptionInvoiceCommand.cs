using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.VoidInvoice;

/// <summary>Voids an open invoice that has nothing paid on it. Anything else needs a credit note.</summary>
public sealed record VoidSubscriptionInvoiceCommand(int TenantId, int InvoiceId, string Reason)
    : IRequest<ApiResponse<SubscriptionActionResultDto>>;

public sealed class VoidSubscriptionInvoiceCommandValidator : AbstractValidator<VoidSubscriptionInvoiceCommand>
{
    public VoidSubscriptionInvoiceCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500);
    }
}

public sealed class VoidSubscriptionInvoiceCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<VoidSubscriptionInvoiceCommand, ApiResponse<SubscriptionActionResultDto>>
{
    public async Task<ApiResponse<SubscriptionActionResultDto>> Handle(VoidSubscriptionInvoiceCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.RecordPayment);

        var result = await repository.VoidInvoiceAsync(request.TenantId, request.InvoiceId, request.Reason.Trim(), context.Actor, context.UtcNow, ct);
        await operations.AfterChangeAsync(request.TenantId, ct);
        await operations.AuditWriteAsync(request.TenantId, "VoidInvoice", request.Reason, new
        {
            invoiceId = request.InvoiceId,
            statusBefore = result.PreviousStatus.ToString(),
            statusAfter = result.State.Status.ToString()
        }, ct);

        var message = $"Invoice voided. The subscription is {result.State.Status.Display()}.";
        return ApiResponse<SubscriptionActionResultDto>.SuccessResponse(
            new SubscriptionActionResultDto(result.State.Status, SubscriptionOperations.RowVersion(result.State), message), message);
    }
}
