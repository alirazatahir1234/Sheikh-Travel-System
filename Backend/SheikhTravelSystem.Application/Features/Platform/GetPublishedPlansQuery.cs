using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>
/// Returns the published plan versions available for Add Company.
/// Requires Platform.TenantsManage — not Subscriptions.View, so an operator who can only add
/// companies sees the list without having full subscription access.
/// </summary>
public sealed record GetPublishedPlansQuery : IRequest<ApiResponse<IReadOnlyList<PublishedPlanDto>>>;

/// <summary>A plan option for Add Company: just enough to pick and show its terms.</summary>
public sealed record PublishedPlanDto(
    string PlanCode,
    string PlanName,
    string CurrencyCode,
    decimal UnitPriceMonthly,
    decimal? PriceYearly,
    decimal YearlyDiscountPct,
    int MinUnits,
    int TrialDays,
    bool OfferMonthly,
    bool OfferYearly,
    int InvoiceLeadDays,
    IReadOnlyList<string> DefaultModuleCodes);

public class GetPublishedPlansQueryHandler(
    IPlatformScope platformScope,
    SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionRepository subscriptions)
    : IRequestHandler<GetPublishedPlansQuery, ApiResponse<IReadOnlyList<PublishedPlanDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<PublishedPlanDto>>> Handle(
        GetPublishedPlansQuery request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            return ApiResponse<IReadOnlyList<PublishedPlanDto>>.FailResponse(
                "Only platform operators can list plans for provisioning.");

        var versions = await subscriptions.GetPlanVersionsAsync(cancellationToken);
        var catalog = SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionViewBuilder.PlanCatalog(versions);
        var result = catalog.Plans
            .Where(p => p.Current is not null)
            .Select(p => p.Current!)
            .Select(v => new PublishedPlanDto(
                v.PlanCode,
                v.PlanName,
                v.CurrencyCode,
                v.UnitPriceMonthly,
                v.PriceYearly,
                v.YearlyDiscountPct,
                v.MinUnits,
                v.TrialDays,
                v.OfferMonthly,
                v.OfferYearly,
                v.InvoiceLeadDays,
                v.Modules))
            .ToList();

        return ApiResponse<IReadOnlyList<PublishedPlanDto>>.SuccessResponse(result);
    }
}
