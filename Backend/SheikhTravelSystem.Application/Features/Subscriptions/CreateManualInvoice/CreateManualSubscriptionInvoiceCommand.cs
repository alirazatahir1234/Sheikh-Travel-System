using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.CreateManualInvoice;

/// <summary>An invoice raised by hand, in the subscription's own billing currency.</summary>
public sealed record CreateManualSubscriptionInvoiceCommand(
    int TenantId,
    string Description,
    decimal Amount,
    DateOnly? DueOn,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    string Reason) : IRequest<ApiResponse<string>>;

public sealed class CreateManualSubscriptionInvoiceCommandValidator : AbstractValidator<CreateManualSubscriptionInvoiceCommand>
{
    public CreateManualSubscriptionInvoiceCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("The amount must be more than zero.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500);
        RuleFor(x => x.PeriodEnd)
            .Must((command, end) => end is null || command.PeriodStart is null || end >= command.PeriodStart)
            .WithMessage("The service period must end on or after the day it starts.");
        RuleFor(x => x.PeriodStart)
            .Must((command, start) => (start is null) == (command.PeriodEnd is null))
            .WithMessage("Give both the start and the end of the service period, or neither.");
    }
}

public sealed class CreateManualSubscriptionInvoiceCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<CreateManualSubscriptionInvoiceCommand, ApiResponse<string>>
{
    public async Task<ApiResponse<string>> Handle(CreateManualSubscriptionInvoiceCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.RecordPayment);

        var utcNow = context.UtcNow;
        var state = await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var today = state.Today(utcNow);
        var amount = SubscriptionPricing.Round(request.Amount, state.CurrencyCode);
        var dueOn = request.DueOn ?? today.AddDays(state.Rules.PaymentTermsDays);
        if (dueOn < today) throw new SubscriptionRuleException("The due date cannot be in the past.");

        var draft = new InvoiceDraft(
            InvoiceDraft.KindInvoice, InvoiceDraft.SourceManual, request.PeriodStart, request.PeriodEnd, today, dueOn,
            amount, state.CurrencyCode, [new InvoiceLine(request.Description.Trim(), 1, amount, amount)],
            state.PlanName, state.PlanVersionId, Notes: request.Reason.Trim());

        var (_, number) = await repository.CreateManualInvoiceAsync(request.TenantId, draft, context.Actor, utcNow, ct);
        await operations.AfterChangeAsync(request.TenantId, ct);
        await operations.AuditWriteAsync(request.TenantId, "CreateManualInvoice", request.Reason,
            new { invoice = number, amount, state.CurrencyCode, dueOn }, ct);
        return ApiResponse<string>.SuccessResponse(number, $"Invoice {number} issued.");
    }
}
