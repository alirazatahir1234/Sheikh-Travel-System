using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.RestorePlan;

/// <summary>
/// Brings an archived plan back (SG-47: plans can be switched off and on). The version that was
/// published when it was archived is published again, so the plan can be assigned at once.
/// </summary>
public sealed record RestorePlanCommand(string PlanCode) : IRequest<ApiResponse<bool>>;

public sealed class RestorePlanCommandValidator : AbstractValidator<RestorePlanCommand>
{
    public RestorePlanCommandValidator() => RuleFor(x => x.PlanCode).NotEmpty().MaximumLength(40);
}

public sealed class RestorePlanCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<RestorePlanCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(RestorePlanCommand request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.PlansManage);
        await repository.SetPlanArchivedAsync(request.PlanCode.Trim().ToUpperInvariant(), archived: false, ct);
        return ApiResponse<bool>.SuccessResponse(true, "Plan restored. It can be assigned again.");
    }
}
