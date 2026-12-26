using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetTenantEntitlements;

/// <summary>Why each module is on or off for a company: from the plan, from an override, or held back by the status.</summary>
public sealed record GetTenantEntitlementsQuery(int TenantId) : IRequest<ApiResponse<EntitlementsPageDto>>;

public sealed class GetTenantEntitlementsQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetTenantEntitlementsQuery, ApiResponse<EntitlementsPageDto>>
{
    public async Task<ApiResponse<EntitlementsPageDto>> Handle(GetTenantEntitlementsQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var data = await repository.GetEntitlementDataAsync(request.TenantId, utcNow, ct)
                   ?? throw new NotFoundException("Subscription", request.TenantId);
        var today = data.State.Today(utcNow);

        var dto = new EntitlementsPageDto(
            data.State.Status, data.State.PlanName, data.State.PlanVersion,
            SubscriptionViewBuilder.Modules(data, today),
            SubscriptionViewBuilder.Usage(EntitlementBuilder.Limits(data, today), EntitlementResolver.AllLimitKeys),
            data.Overrides
                .Where(o => o.Status is OverrideRecord.StatusPending or OverrideRecord.StatusActive
                            || o.RequestedAtUtc > utcNow.UtcDateTime.AddDays(-90))
                .Select(o => SubscriptionViewBuilder.Override(o, data.PlanLimits))
                .ToList(),
            SubscriptionOperations.RowVersion(data.State))
        {
            PaidModules = SubscriptionViewBuilder.PaidModules(data.State),
            PaidModuleOffers = SubscriptionViewBuilder.PaidModuleOffers(data, today)
        };

        await operations.AuditReadAsync(request.TenantId, "ViewEntitlements", ct);
        return ApiResponse<EntitlementsPageDto>.SuccessResponse(dto);
    }
}
