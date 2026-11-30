using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionAction;

public enum SubscriptionActionKind
{
    StartTrial,
    Activate,
    Suspend,
    Reactivate,
    Extend,
    ChangePlan,
    Cancel,
    UndoCancel,
    SetAutoRenew,
    Terminate,
    RejectTermination
}

/// <summary>
/// One lifecycle action on a tenant subscription. With <see cref="Preview"/> nothing is stored:
/// the answer is the "What happens" box, computed by the same decision that would apply it.
/// </summary>
public sealed record SubscriptionActionCommand(
    int TenantId,
    SubscriptionActionKind Action,
    string Reason,
    string? RowVersion,
    bool Preview = false,
    int? TrialDays = null,
    DateOnly? EffectiveOn = null,
    int? KeepIngestDays = null,
    string? ConfirmCode = null,
    ExtensionType? ExtensionType = null,
    DateOnly? Until = null,
    int? PlanVersionId = null,
    BillingCycle? BillingCycle = null,
    int? Units = null,
    bool Immediately = true,
    bool? AutoRenew = null) : IRequest<ApiResponse<SubscriptionActionResultDto>>;

public sealed class SubscriptionActionCommandValidator : AbstractValidator<SubscriptionActionCommand>
{
    public SubscriptionActionCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Action).IsInEnum();

        // A reason is mandatory for every platform write; a preview stores nothing.
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500).When(x => !x.Preview);

        When(x => x.Action == SubscriptionActionKind.StartTrial, () =>
            RuleFor(x => x.TrialDays).InclusiveBetween(1, 365).When(x => x.TrialDays.HasValue));

        When(x => x.Action == SubscriptionActionKind.Suspend, () =>
        {
            RuleFor(x => x.KeepIngestDays).InclusiveBetween(0, 365).When(x => x.KeepIngestDays.HasValue);
            RuleFor(x => x.ConfirmCode).NotEmpty().WithMessage("Type the company code to confirm.").When(x => !x.Preview);
        });

        When(x => x.Action == SubscriptionActionKind.Extend, () =>
        {
            RuleFor(x => x.Until).NotNull().WithMessage("Choose the date to extend to.");
            RuleFor(x => x.ExtensionType).NotNull().IsInEnum();
        });

        When(x => x.Action == SubscriptionActionKind.ChangePlan, () =>
        {
            RuleFor(x => x.PlanVersionId).NotNull().GreaterThan(0);
            RuleFor(x => x.BillingCycle).NotNull().IsInEnum();
            RuleFor(x => x.Units).NotNull().GreaterThan(0);
        });

        When(x => x.Action == SubscriptionActionKind.SetAutoRenew, () =>
            RuleFor(x => x.AutoRenew).NotNull());

        When(x => x.Action == SubscriptionActionKind.Terminate, () =>
            RuleFor(x => x.ConfirmCode).NotEmpty().WithMessage("Type the company code to confirm."));
    }
}

public sealed class SubscriptionActionCommandHandler(
    ISubscriptionRepository repository,
    SubscriptionOperations operations)
    : IRequestHandler<SubscriptionActionCommand, ApiResponse<SubscriptionActionResultDto>>
{
    public static string PermissionFor(SubscriptionActionKind action) => action switch
    {
        SubscriptionActionKind.StartTrial or SubscriptionActionKind.Activate
            or SubscriptionActionKind.Suspend or SubscriptionActionKind.Reactivate => SubscriptionPermissions.Suspend,
        SubscriptionActionKind.Extend => SubscriptionPermissions.Extend,
        SubscriptionActionKind.Terminate or SubscriptionActionKind.RejectTermination => SubscriptionPermissions.Terminate,
        _ => SubscriptionPermissions.ChangePlan
    };

    public async Task<ApiResponse<SubscriptionActionResultDto>> Handle(SubscriptionActionCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(PermissionFor(request.Action));

        var utcNow = context.UtcNow;
        var current = await repository.EnsureAsync(request.TenantId, utcNow, ct);

        PlanVersionInfo? target = null;
        if (request.Action == SubscriptionActionKind.ChangePlan)
        {
            target = await repository.GetPlanVersionAsync(request.PlanVersionId!.Value, ct)
                     ?? throw new NotFoundException("Plan version", request.PlanVersionId.Value);
        }

        // Destructive actions need the company code typed, so the wrong company is not suspended.
        if (request.Action == SubscriptionActionKind.Suspend && !request.Preview)
        {
            var expected = string.IsNullOrWhiteSpace(current.TenantCode) ? current.TenantId.ToString() : current.TenantCode.Trim();
            if (!string.Equals(request.ConfirmCode?.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                throw new SubscriptionRuleException($"Type {expected} to confirm.");
        }

        var canExtendLong = context.Has(SubscriptionPermissions.ExtendLong);
        var actorUserId = context.UserId ?? 0;
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "Preview" : request.Reason.Trim();

        SubscriptionMutation? Decide(SubscriptionState s, DateOnly today, PlanVersionInfo? pending) => request.Action switch
        {
            SubscriptionActionKind.StartTrial => SubscriptionDecisions.StartTrial(s, today, request.TrialDays, reason),
            SubscriptionActionKind.Activate => SubscriptionDecisions.Activate(s, today, reason),
            SubscriptionActionKind.Suspend => SubscriptionDecisions.Suspend(s, today, request.EffectiveOn, request.KeepIngestDays, reason),
            SubscriptionActionKind.Reactivate => SubscriptionDecisions.Reactivate(s, today, reason),
            SubscriptionActionKind.Extend => SubscriptionDecisions.Extend(
                s, today, request.ExtensionType ?? ExtensionType.Grace, request.Until!.Value, canExtendLong, reason),
            SubscriptionActionKind.ChangePlan => SubscriptionDecisions.ChangePlan(
                s, today, target!, request.BillingCycle!.Value, request.Units!.Value, request.Immediately, reason),
            SubscriptionActionKind.Cancel => SubscriptionDecisions.CancelAtPeriodEnd(s, today, reason),
            SubscriptionActionKind.UndoCancel => SubscriptionDecisions.UndoCancel(s, today, reason),
            SubscriptionActionKind.SetAutoRenew => SubscriptionDecisions.SetAutoRenew(s, request.AutoRenew!.Value, reason),
            SubscriptionActionKind.Terminate => SubscriptionDecisions.Terminate(
                s, today, utcNow.UtcDateTime, actorUserId, request.ConfirmCode ?? string.Empty, reason),
            SubscriptionActionKind.RejectTermination => SubscriptionDecisions.CancelTerminationRequest(s, reason),
            _ => throw new SubscriptionRuleException($"Unknown action {request.Action}.")
        };

        if (request.Preview)
        {
            var (state, mutation, today) = await repository.PreviewAsync(request.TenantId, utcNow, Decide, ct);
            var lines = SubscriptionViewBuilder.Describe(state, mutation!, today).ToList();
            var notes = new List<string>();

            if (request.Action == SubscriptionActionKind.Suspend)
            {
                var data = await repository.GetEntitlementDataAsync(request.TenantId, utcNow, ct);
                if (data is not null)
                    lines.Insert(1, new PreviewLineDto("Users signed out", null,
                        $"{data.Usage.Users} (owner and billing admins can sign in to billing)"));
                notes.Add("Manual hold: a payment will not reactivate this subscription. Only Reactivate does.");
            }

            if (request.Action == SubscriptionActionKind.Terminate)
                notes.Add(state.TerminationRequestedByUserId is null
                    ? "This records the request. A second approver must confirm before anything changes."
                    : "This carries out the termination. Device licences are deactivated. Data is not deleted.");

            if (request.Action == SubscriptionActionKind.Extend && !canExtendLong)
                notes.Add($"You may extend up to {SubscriptionPermissions.ShortExtensionDays} days; longer needs a super admin.");

            return ApiResponse<SubscriptionActionResultDto>.SuccessResponse(new SubscriptionActionResultDto(
                state.Status, SubscriptionOperations.RowVersion(state), "Preview",
                new ConsequencePreviewDto("What happens", lines, notes)));
        }

        var result = await operations.ApplyAsync(request.TenantId, request.RowVersion, request.Action.ToString(), reason, Decide, ct);
        var message = request.Action switch
        {
            SubscriptionActionKind.Terminate when result.State.Status != SubscriptionStatus.Terminated =>
                "Termination requested. A second approver must confirm it.",
            SubscriptionActionKind.ChangePlan when result.State.PendingPlanVersionId is not null =>
                "Plan change scheduled for the next renewal.",
            _ => $"Done. The subscription is {result.State.Status.Display()}."
        };

        return ApiResponse<SubscriptionActionResultDto>.SuccessResponse(new SubscriptionActionResultDto(
            result.State.Status, SubscriptionOperations.RowVersion(result.State), message, null, result.InvoiceNumbers), message);
    }
}
