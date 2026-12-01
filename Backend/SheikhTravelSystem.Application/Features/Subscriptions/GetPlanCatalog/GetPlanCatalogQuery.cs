using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetPlanCatalog;

/// <summary>Every plan with its versions and the module matrix.</summary>
public sealed record GetPlanCatalogQuery : IRequest<ApiResponse<PlanCatalogDto>>;

public sealed class GetPlanCatalogQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetPlanCatalogQuery, ApiResponse<PlanCatalogDto>>
{
    public async Task<ApiResponse<PlanCatalogDto>> Handle(GetPlanCatalogQuery request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.View);
        var versions = await repository.GetPlanVersionsAsync(ct);
        return ApiResponse<PlanCatalogDto>.SuccessResponse(SubscriptionViewBuilder.PlanCatalog(versions));
    }
}
