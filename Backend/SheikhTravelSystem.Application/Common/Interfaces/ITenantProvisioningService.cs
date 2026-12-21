using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Application.Common.Interfaces;

public interface ITenantProvisioningService
{
    /// <summary>
    /// Provision a company in one transaction: the company, admin, legacy subscription row,
    /// the managed subscription state, the first invoice and the EntitlementsChanged outbox row
    /// all commit together or not at all. Steps that cannot join the transaction (module sync,
    /// security policies, invitation) stay after the commit and are best effort.
    /// </summary>
    Task<int> ProvisionAsync(
        ProvisionTenantCommand request,
        SubscriptionSetup subscriptionSetup,
        SubscriptionActor actor,
        DateTimeOffset utcNow,
        int? createdByUserId,
        CancellationToken cancellationToken = default);
}
