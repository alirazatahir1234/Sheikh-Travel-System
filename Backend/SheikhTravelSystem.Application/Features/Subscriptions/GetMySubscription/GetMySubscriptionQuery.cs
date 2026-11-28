using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetMySubscription;

/// <summary>A company's own plan, usage and invoices. Reachable while suspended: billing-only access.</summary>
public sealed record GetMySubscriptionQuery : IRequest<ApiResponse<MySubscriptionDto>>;

public sealed class GetMySubscriptionQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetMySubscriptionQuery, ApiResponse<MySubscriptionDto>>
{
    private static readonly string[] UsageKeys =
    [
        EntitlementResolver.LimitVehicles, EntitlementResolver.LimitUsers,
        EntitlementResolver.LimitDrivers, EntitlementResolver.LimitBranches
    ];

    public async Task<ApiResponse<MySubscriptionDto>> Handle(GetMySubscriptionQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.TenantBillingView);

        var tenantId = context.TenantId;
        var utcNow = context.UtcNow;
        await repository.EnsureAsync(tenantId, utcNow, ct);
        var data = await repository.GetEntitlementDataAsync(tenantId, utcNow, ct)
                   ?? throw new NotFoundException("Subscription", tenantId);
        var s = data.State;
        var today = s.Today(utcNow);
        var timeline = s.Timeline(today);
        var invoices = await repository.GetInvoicesAsync(tenantId, today, ct);
        var requests = await repository.GetOpenChangeRequestsAsync(tenantId, ct);

        return ApiResponse<MySubscriptionDto>.SuccessResponse(new MySubscriptionDto(
            s.TenantName, s.Status, s.Access, s.PlanName, s.LicensedUnits, s.Cycle, s.RecurringAmount, s.CurrencyCode,
            s.AutoRenew, s.CancelAtPeriodEnd, s.CurrentPeriodEnd,
            SubscriptionDecisions.Renews(s) ? s.CurrentPeriodEnd.AddDays(1) : null,
            s.TrialEndsOn, s.Outstanding, data.OldestOpenInvoiceNumber, data.OldestOpenInvoiceId, data.OldestOpenInvoiceDueOn,
            timeline.SuspendsOn,
            s.Status is SubscriptionStatus.Suspended or SubscriptionStatus.Expired ? timeline.TerminationEligibleOn : null,
            await repository.GetBillingEmailAsync(tenantId, ct),
            SubscriptionViewBuilder.Usage(EntitlementBuilder.Limits(data, today), UsageKeys),
            // The company sees its documents, not drafts or internal notes.
            invoices.Where(i => i.Status != InvoiceDraft.StatusDraft).Select(i => i with { Notes = null, Actions = ["Pdf"] }).ToList(),
            context.Has(SubscriptionPermissions.TenantBillingManage),
            requests.Count > 0));
    }
}
