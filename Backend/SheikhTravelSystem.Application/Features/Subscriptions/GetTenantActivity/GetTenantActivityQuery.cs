using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetTenantActivity;

/// <summary>The append-only log of one company's subscription.</summary>
/// <param name="Category">Status, Money, Override, Device, Notice or Plan; empty for all.</param>
public sealed record GetTenantActivityQuery(int TenantId, string? Category, int Take = 100)
    : IRequest<ApiResponse<IReadOnlyList<ActivityEntryDto>>>;

public sealed class GetTenantActivityQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetTenantActivityQuery, ApiResponse<IReadOnlyList<ActivityEntryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<ActivityEntryDto>>> Handle(GetTenantActivityQuery request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.View);
        var category = string.IsNullOrWhiteSpace(request.Category) ? null : request.Category.Trim();
        var rows = await repository.GetActivityAsync(request.TenantId, category, request.Take, ct);
        await operations.AuditReadAsync(request.TenantId, "ViewActivity", ct);
        return ApiResponse<IReadOnlyList<ActivityEntryDto>>.SuccessResponse(rows);
    }
}
