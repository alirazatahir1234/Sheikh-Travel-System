using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.TenantBillingRequest;

public enum TenantBillingAction
{
    /// <summary>Ask platform staff for a plan, unit or cycle change.</summary>
    RequestChange,
    /// <summary>End the subscription with the current period.</summary>
    CancelAtPeriodEnd,
    UndoCancel
}

/// <summary>
/// What a company's own owner or billing admin may do. The tenant comes from the token: there
/// is no tenant id on this request.
/// </summary>
public sealed record TenantBillingRequestCommand(
    TenantBillingAction Action,
    string? PlanCode,
    int? Units,
    string? BillingCycle,
    string? Note) : IRequest<ApiResponse<bool>>;

public sealed class TenantBillingRequestCommandValidator : AbstractValidator<TenantBillingRequestCommand>
{
    public TenantBillingRequestCommandValidator()
    {
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Units).GreaterThan(0).When(x => x.Units.HasValue);
        RuleFor(x => x.BillingCycle)
            .Must(c => BillingCycleText.TryParse(c, out _)).WithMessage("Unknown billing cycle.")
            .When(x => !string.IsNullOrWhiteSpace(x.BillingCycle));
        RuleFor(x => x).Must(x => x.PlanCode is not null || x.Units is not null || x.BillingCycle is not null || !string.IsNullOrWhiteSpace(x.Note))
            .WithMessage("Say what you would like changed.")
            .When(x => x.Action == TenantBillingAction.RequestChange);
    }
}

public sealed class TenantBillingRequestCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<TenantBillingRequestCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(TenantBillingRequestCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.TenantBillingManage);
        var tenantId = context.TenantId;
        var note = request.Note?.Trim();

        switch (request.Action)
        {
            case TenantBillingAction.RequestChange:
                await repository.EnsureAsync(tenantId, context.UtcNow, ct);
                await repository.CreateChangeRequestAsync(tenantId, "PlanChange", request.PlanCode?.Trim().ToUpperInvariant(),
                    request.Units, request.BillingCycle, note, context.Actor, ct);
                await repository.AppendEventAsync(tenantId, new SubscriptionEventDraft(
                    "ChangeRequested", SubscriptionEventDraft.CategoryPlan, "Company asked for a plan change", note), context.Actor, ct);
                return ApiResponse<bool>.SuccessResponse(true, "Your request was sent to SheikhGo billing.");

            case TenantBillingAction.CancelAtPeriodEnd:
                await operations.ApplyAsync(tenantId, null, "CancelAtPeriodEnd", note ?? "Cancelled by the company",
                    (s, today, _) => SubscriptionDecisions.CancelAtPeriodEnd(s, today, note ?? "Cancelled by the company"), ct);
                return ApiResponse<bool>.SuccessResponse(true, "Your subscription ends with the current period. You can undo this until then.");

            default:
                await operations.ApplyAsync(tenantId, null, "UndoCancel", note ?? "Cancellation undone by the company",
                    (s, today, _) => SubscriptionDecisions.UndoCancel(s, today, note ?? "Cancellation undone by the company"), ct);
                return ApiResponse<bool>.SuccessResponse(true, "Your subscription renews as before.");
        }
    }
}
