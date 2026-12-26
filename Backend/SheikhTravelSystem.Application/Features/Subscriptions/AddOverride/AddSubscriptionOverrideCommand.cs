using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.AddOverride;

/// <summary>
/// An explicit exception on top of the plan: add or remove a module, change a limit or a
/// lifecycle rule. Always with a reason; a module added outside the plan always with an end date.
/// </summary>
public sealed record AddSubscriptionOverrideCommand(
    int TenantId,
    string Kind,
    string Key,
    int? Value,
    DateOnly? ExpiresOn,
    string Reason) : IRequest<ApiResponse<int>>;

public sealed class AddSubscriptionOverrideCommandValidator : AbstractValidator<AddSubscriptionOverrideCommand>
{
    /// <summary>An added module that runs longer than this needs a second approver.</summary>
    public const int SecondApproverAfterDays = 30;

    private static readonly string[] Kinds =
        [OverrideRecord.KindAddModule, OverrideRecord.KindRemoveModule, OverrideRecord.KindLimit, OverrideRecord.KindRule];

    public AddSubscriptionOverrideCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Kind).Must(k => Kinds.Contains(k)).WithMessage("Unknown override kind.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500);
        RuleFor(x => x.Key).NotEmpty();

        When(x => x.Kind is OverrideRecord.KindAddModule or OverrideRecord.KindRemoveModule, () =>
        {
            RuleFor(x => x.Key)
                .Must(k => SubscriptionLabels.AssignableModules.Contains(k, StringComparer.OrdinalIgnoreCase))
                .WithMessage("This module cannot be switched for a company.");
            RuleFor(x => x.Key)
                .Must(k => !TenantModuleCatalog.IsCore(k))
                .WithMessage("A core module is always on and cannot be overridden.");
        });

        When(x => x.Kind == OverrideRecord.KindAddModule, () =>
            RuleFor(x => x.ExpiresOn).NotNull()
                .WithMessage("A module outside the plan needs an end date."));

        When(x => x.Kind == OverrideRecord.KindLimit, () =>
        {
            RuleFor(x => x.Key)
                .Must(k => EntitlementResolver.PlanLimitKeys.Contains(k.ToUpperInvariant()))
                .WithMessage("This limit comes from the licensed units. Change the units on the subscription instead.");
            RuleFor(x => x.Value).GreaterThanOrEqualTo(0).When(x => x.Value.HasValue);
        });

        When(x => x.Kind == OverrideRecord.KindRule, () =>
        {
            RuleFor(x => x.Key).Must(k => LifecycleRules.Keys.Contains(k.ToUpperInvariant())).WithMessage("Unknown lifecycle rule.");
            RuleFor(x => x.Value).NotNull().InclusiveBetween(0, 3650);
        });
    }
}

public sealed class AddSubscriptionOverrideCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<AddSubscriptionOverrideCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(AddSubscriptionOverrideCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.Override);

        var utcNow = context.UtcNow;
        var state = await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var today = state.Today(utcNow);
        if (request.ExpiresOn is { } expires && expires < today)
            throw new SubscriptionRuleException("The end date cannot be in the past.");

        var key = request.Key.Trim().ToUpperInvariant();
        if (request.Kind is OverrideRecord.KindAddModule or OverrideRecord.KindRemoveModule)
        {
            var data = await repository.GetEntitlementDataAsync(request.TenantId, utcNow, ct);
            var inPlan = data!.PlanModules.Any(m => !m.IsAddOn && string.Equals(m.ModuleCode, key, StringComparison.OrdinalIgnoreCase));
            if (request.Kind == OverrideRecord.KindAddModule && inPlan)
                throw new SubscriptionRuleException($"{SubscriptionLabels.Module(key)} is already part of the plan.");
            if (request.Kind == OverrideRecord.KindRemoveModule && !inPlan)
                throw new SubscriptionRuleException($"{SubscriptionLabels.Module(key)} is not part of the plan, so there is nothing to remove.");

            // Chunk B.4: a module required by the plan's vertical (GPS on Fleet Tracking, etc.)
            // can't be overridden off — switch the plan's vertical instead.
            if (request.Kind == OverrideRecord.KindRemoveModule && data.State.PlanVersionId is { } versionId)
            {
                var detail = await repository.GetPlanVersionDetailAsync(versionId, ct);
                if (detail is not null)
                {
                    var required = PlanVerticalCatalog.RequiredModulesFor(detail.PlanGroup);
                    if (required.Contains(key, StringComparer.OrdinalIgnoreCase))
                    {
                        var vertical = PlanVerticalCatalog.ResolveByCodeOrLegacyGroup(detail.PlanGroup);
                        var verticalName = vertical?.DisplayName ?? detail.PlanGroup;
                        throw new SubscriptionRuleException(
                            $"{SubscriptionLabels.Module(key)} is required for {verticalName} plans. " +
                            "Switch the plan's vertical instead.");
                    }
                }
            }
        }

        // Two-person rule: a module added for more than 30 days waits for a second approver.
        var needsSecondApprover = request.Kind == OverrideRecord.KindAddModule
                                  && request.ExpiresOn is { } until
                                  && until.DayNumber - today.DayNumber > AddSubscriptionOverrideCommandValidator.SecondApproverAfterDays;

        var id = await repository.AddOverrideAsync(
            request.TenantId, request.Kind, key, request.Value, today, request.ExpiresOn, request.Reason.Trim(),
            needsSecondApprover, context.Actor, ct);
        await operations.AfterChangeAsync(request.TenantId, ct);
        await operations.AuditWriteAsync(request.TenantId, needsSecondApprover ? "RequestOverride" : "AddOverride", request.Reason,
            new { overrideId = id, request.Kind, key, request.Value, request.ExpiresOn, needsSecondApprover }, ct);

        return ApiResponse<int>.SuccessResponse(id, needsSecondApprover
            ? "Override requested. A second approver must approve it before it takes effect."
            : "Override added.");
    }
}
