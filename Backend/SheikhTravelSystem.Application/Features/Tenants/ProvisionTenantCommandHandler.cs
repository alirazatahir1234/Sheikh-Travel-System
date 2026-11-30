using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Tenants;

public class ProvisionTenantCommandHandler(
    ITenantRepository tenantRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    ITenantProvisioningService provisioningService,
    IPlatformRepository platformRepository,
    SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionRepository subscriptions,
    SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionModuleSync moduleSync)
    : IRequestHandler<ProvisionTenantCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(ProvisionTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            return ApiResponse<int>.FailResponse("Only platform operators can provision tenants.");

        var slug = request.Slug.Trim().ToLowerInvariant();
        if (await tenantRepository.SlugExistsAsync(slug, cancellationToken))
            return ApiResponse<int>.FailResponse("Tenant slug already exists.");

        var tenantId = await provisioningService.ProvisionAsync(
            request with { Slug = slug }, currentUser.UserId, cancellationToken);
        // The new company gets its subscription on the published version of the chosen plan:
        // Trial when the plan has trial days, otherwise Active with its first invoice. The
        // modules picked in the wizard are kept; where they differ from the plan they are
        // recorded as overrides.
        var chosenModules = await platformRepository.GetTenantModuleCodesOrderedAsync(tenantId, cancellationToken);
        await subscriptions.InitialiseAsync(
            tenantId,
            new SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetup(
                request.PlanName,
                SheikhTravelSystem.Application.Features.Subscriptions.Rules.BillingCycleText.ParseOr(request.BillingCycle),
                request.MaxGpsDevices,
                string.Equals(request.Status, "Pending", StringComparison.OrdinalIgnoreCase)
                    ? SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetupMode.Pending
                    : SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetupMode.Provisioned,
                chosenModules.Count > 0 ? chosenModules : null),
            new SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionActor(
                SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionActor.TypePlatform,
                currentUser.UserId, currentUser.UserId is { } id ? $"User {id}" : "Platform"),
            DateTimeOffset.UtcNow,
            cancellationToken);
        await moduleSync.SyncAsync(tenantId, cancellationToken);

        return ApiResponse<int>.SuccessResponse(tenantId, "Tenant provisioned.");
    }
}
