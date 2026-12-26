using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.PublishPlanVersion;

public enum PublishApplyMode
{
    /// <summary>Companies on the replaced version move at their next renewal.</summary>
    NextRenewal,
    /// <summary>Companies on the replaced version move now, prorated by day.</summary>
    Now,
    /// <summary>Only new companies get the new version; existing ones keep theirs.</summary>
    NewOnly
}

/// <summary>
/// Publishes a draft. The version it replaces is archived, not changed: a company keeps its
/// version until its renewal or an explicit move.
/// </summary>
public sealed record PublishPlanVersionCommand(int PlanVersionId, PublishApplyMode ApplyMode, string Reason)
    : IRequest<ApiResponse<string>>;

public sealed class PublishPlanVersionCommandValidator : AbstractValidator<PublishPlanVersionCommand>
{
    public PublishPlanVersionCommandValidator()
    {
        RuleFor(x => x.PlanVersionId).GreaterThan(0);
        RuleFor(x => x.ApplyMode).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500);
    }
}

public sealed class PublishPlanVersionCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<PublishPlanVersionCommand, ApiResponse<string>>
{
    public async Task<ApiResponse<string>> Handle(PublishPlanVersionCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.PlansManage);

        // Chunk D: belt + suspenders against cross-vertical modules. The Save guard is where the
        // check first bites; this re-runs it off the detail DTO (which carries Modules/AddOnModules/
        // PlanGroup) so a draft saved before the guard landed still cannot publish.
        var detail = await repository.GetPlanVersionDetailAsync(request.PlanVersionId, ct)
                     ?? throw new NotFoundException("Plan version", request.PlanVersionId);
        var preCheck = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: detail.PlanGroup,
            modules: detail.Modules,
            addOnModules: detail.AddOnModules,
            includedVerticals: null); // MULTI_VERTICAL_BACKEND_PENDING(B.4): wire detail.IncludedVerticals.
        if (!preCheck.IsValid) throw new SubscriptionRuleException(preCheck.ErrorMessage!);

        var affected = await repository.PublishVersionAsync(request.PlanVersionId, context.Actor, ct);
        var version = await repository.GetPlanVersionAsync(request.PlanVersionId, ct)
                      ?? throw new NotFoundException("Plan version", request.PlanVersionId);

        var moved = 0;
        var skipped = new List<string>();
        if (request.ApplyMode != PublishApplyMode.NewOnly && affected.Count > 0)
        {
            // Moving companies changes what they pay, so it needs the change-plan permission too.
            context.Require(SubscriptionPermissions.ChangePlan);
            var reason = $"{version.PlanName} v{version.Version} published: {request.Reason.Trim()}";
            foreach (var tenantId in affected)
            {
                try
                {
                    await operations.ApplyAsync(tenantId, null, "ChangePlan", reason, (s, today, _) =>
                        SubscriptionDecisions.ChangePlan(
                            s, today, version,
                            version.Offers(s.Cycle) ? s.Cycle : BillingCycle.Monthly,
                            Math.Max(s.LicensedUnits, version.MinUnits),
                            immediately: request.ApplyMode == PublishApplyMode.Now, reason), ct);
                    moved++;
                }
                catch (Exception ex) when (ex is SubscriptionRuleException or InvalidSubscriptionTransitionException)
                {
                    // One company that cannot move (terminated, other currency) does not stop the others.
                    skipped.Add($"company {tenantId}: {ex.Message}");
                }
            }
        }

        var summary = request.ApplyMode switch
        {
            PublishApplyMode.NewOnly => $"{version.PlanName} v{version.Version} published. Existing companies keep their version.",
            PublishApplyMode.Now => $"{version.PlanName} v{version.Version} published. {moved} of {affected.Count} companies moved now.",
            _ => $"{version.PlanName} v{version.Version} published. {moved} of {affected.Count} companies move at their next renewal."
        };
        if (skipped.Count > 0) summary += $" Not moved: {string.Join("; ", skipped)}";
        return ApiResponse<string>.SuccessResponse(summary, summary);
    }
}
