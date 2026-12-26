using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetVerticalCatalog;

/// <summary>
/// Snapshot of <see cref="PlanVerticalCatalog"/> for the ERP: the five business verticals with their
/// default modules, add-ons, required modules and (for Enterprise) composable sub-verticals. Read-only;
/// returns the static in-memory catalog — no DB hit, no tenant scope.
/// </summary>
public sealed record GetVerticalCatalogQuery : IRequest<ApiResponse<IReadOnlyList<VerticalCatalogEntryDto>>>;

public sealed record VerticalCatalogEntryDto(
    string Code,
    string DisplayName,
    string Description,
    int SortOrder,
    IReadOnlyList<string> IncludedModuleCodes,
    IReadOnlyList<string> AddOnModuleCodes,
    IReadOnlyList<string> RequiredModuleCodes,
    IReadOnlyList<string> IncludedVerticals);

public sealed class GetVerticalCatalogQueryHandler(SubscriptionOperations operations)
    : IRequestHandler<GetVerticalCatalogQuery, ApiResponse<IReadOnlyList<VerticalCatalogEntryDto>>>
{
    public Task<ApiResponse<IReadOnlyList<VerticalCatalogEntryDto>>> Handle(GetVerticalCatalogQuery request, CancellationToken ct)
    {
        // Same gate as the Plan Catalog read: anyone who can see plans can see the vertical list.
        operations.Context.Require(SubscriptionPermissions.View);
        IReadOnlyList<VerticalCatalogEntryDto> entries = PlanVerticalCatalog.All
            .Where(v => v.Visible)
            .OrderBy(v => v.SortOrder)
            .ThenBy(v => v.Code, StringComparer.OrdinalIgnoreCase)
            .Select(v => new VerticalCatalogEntryDto(
                v.Code,
                v.DisplayName,
                v.Description,
                v.SortOrder,
                v.IncludedModuleCodes,
                v.AddOnModuleCodes,
                v.RequiredModuleCodes,
                v.IncludedVerticals))
            .ToArray();
        return Task.FromResult(ApiResponse<IReadOnlyList<VerticalCatalogEntryDto>>.SuccessResponse(entries));
    }
}
