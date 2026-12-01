using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetMyEntitlements;

/// <summary>
/// What the signed-in user's company may use right now. The web app, the driver app and the
/// banner all read this and nothing else. The tenant comes from the token.
/// </summary>
public sealed record GetMyEntitlementsQuery : IRequest<ApiResponse<MyEntitlementsDto>>;

public sealed class GetMyEntitlementsQueryHandler(IEntitlementService entitlements, ISubscriptionRequestContext context)
    : IRequestHandler<GetMyEntitlementsQuery, ApiResponse<MyEntitlementsDto>>
{
    public async Task<ApiResponse<MyEntitlementsDto>> Handle(GetMyEntitlementsQuery request, CancellationToken ct)
    {
        var e = await entitlements.GetAsync(context.TenantId, ct);
        var staff = context.IsPlatformStaff;
        var billingUser = staff || context.Has(SubscriptionPermissions.TenantBillingView);

        // Platform staff are never restricted by the company they are looking at: they get what
        // it is licensed for and a context bar instead of the company's banner.
        var modules = staff ? e.LicensedModules.Append(EntitlementResolver.BillingModuleCode) : e.Modules;
        MyBannerDto? banner = e.Banner is null
            ? null
            : new MyBannerDto(
                e.Banner.Level, e.Banner.Code,
                billingUser ? e.Banner.BillingMessage : e.Banner.UserMessage,
                e.Banner.ActionLabel,
                billingUser ? e.Banner.ActionRoute : string.Empty,
                e.Banner.Dismissible, e.Banner.SuspendsOn);

        return ApiResponse<MyEntitlementsDto>.SuccessResponse(new MyEntitlementsDto(
            e.TenantId, e.Status,
            staff ? AccessLevel.Full : e.Access,
            !staff && e.IsReadOnly,
            modules.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m).ToList(),
            e.Limits.ToDictionary(l => l.Key, l => new LimitUsageDto(l.Value.Used, l.Value.Limit)),
            banner, staff, billingUser, e.PlanName, e.SuspendsOn, e.Version));
    }
}
