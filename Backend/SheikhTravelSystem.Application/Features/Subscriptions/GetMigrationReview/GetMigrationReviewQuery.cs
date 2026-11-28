using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetMigrationReview;

/// <summary>Platform scope: what the one-off move to the new model decided for each company, old label next to new status.</summary>
public sealed record GetMigrationReviewQuery : IRequest<ApiResponse<IReadOnlyList<MigrationReviewRowDto>>>;

public sealed class GetMigrationReviewQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetMigrationReviewQuery, ApiResponse<IReadOnlyList<MigrationReviewRowDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<MigrationReviewRowDto>>> Handle(GetMigrationReviewQuery request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.View);
        var rows = await repository.GetMigrationReviewAsync(ct);
        await operations.AuditReadAllAsync("ViewMigrationReview", rows.Select(r => r.TenantId).ToList(), ct);
        return ApiResponse<IReadOnlyList<MigrationReviewRowDto>>.SuccessResponse(rows);
    }
}
