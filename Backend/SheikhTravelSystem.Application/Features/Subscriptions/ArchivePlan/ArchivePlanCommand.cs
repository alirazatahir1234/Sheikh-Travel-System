using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.ArchivePlan;

/// <summary>
/// Archives a whole plan (it can no longer be assigned; companies on it keep it), or deletes a
/// draft version that was never published.
/// </summary>
public sealed record ArchivePlanCommand(string? PlanCode, int? DraftVersionId) : IRequest<ApiResponse<bool>>;

public sealed class ArchivePlanCommandValidator : AbstractValidator<ArchivePlanCommand>
{
    public ArchivePlanCommandValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.PlanCode) ^ x.DraftVersionId is not null)
            .WithMessage("Give either a plan code to archive or a draft version to delete.");
    }
}

public sealed class ArchivePlanCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<ArchivePlanCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ArchivePlanCommand request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.PlansManage);

        if (request.DraftVersionId is { } draftId)
        {
            await repository.DeleteDraftVersionAsync(draftId, ct);
            return ApiResponse<bool>.SuccessResponse(true, "Draft deleted.");
        }

        await repository.SetPlanArchivedAsync(request.PlanCode!.Trim().ToUpperInvariant(), archived: true, ct);
        return ApiResponse<bool>.SuccessResponse(true, "Plan archived. Companies already on it keep it.");
    }
}
