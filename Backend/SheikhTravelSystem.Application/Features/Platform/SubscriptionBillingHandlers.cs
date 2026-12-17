using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>
/// The revenue page reads the same subscriptions and the same figures as the Subscriptions
/// overview (<see cref="SubscriptionViewBuilder.Kpis"/>): one status source, one set of KPIs.
/// Amounts are in the currency most subscriptions are billed in; other currencies are not
/// added into it.
/// </summary>
public class GetSubscriptionRevenueDashboardQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetSubscriptionRevenueDashboardQuery, ApiResponse<SubscriptionRevenueDashboardDto>>
{
    public async Task<ApiResponse<SubscriptionRevenueDashboardDto>> Handle(
        GetSubscriptionRevenueDashboardQuery request, CancellationToken cancellationToken)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        var states = await repository.GetAllStatesAsync(cancellationToken);
        var (monthStart, monthStartUtc) = SubscriptionViewBuilder.RevenueMonth(utcNow);
        var kpis = SubscriptionViewBuilder.Kpis(
            states, utcNow, await repository.GetLastLifecycleRunAsync(cancellationToken),
            await repository.GetCollectedAsync(monthStart, monthStartUtc, cancellationToken));
        var currency = kpis.Mrr.FirstOrDefault()?.CurrencyCode ?? kpis.Outstanding.FirstOrDefault()?.CurrencyCode ?? "PKR";
        decimal In(IReadOnlyList<CurrencyAmountDto> amounts)
            => amounts.FirstOrDefault(a => a.CurrencyCode == currency)?.Amount ?? 0m;

        var renewals = states
            .Where(s => s.CurrencyCode == currency)
            .Select(s => (State: s, Next: s.Timeline(s.Today(utcNow)).NextInvoiceOn, Today: s.Today(utcNow)))
            .Where(x => x.Next is { } next && next.DayNumber - x.Today.DayNumber <= 14)
            .OrderBy(x => x.Next)
            .Take(20)
            .Select(x => new SubscriptionRenewalRowDto(
                x.State.TenantId, x.State.TenantName, x.State.PlanName,
                x.Next!.Value.ToDateTime(TimeOnly.MinValue), x.State.MonthlyRecurring, x.State.CurrencyCode,
                x.State.Cycle.ToString(), x.State.RecurringAmount))
            .ToList();

        var overdue = states
            .Where(s => s.CurrencyCode == currency && s.Outstanding > 0 && s.OldestUnpaidDueOn is { } due && due < s.Today(utcNow))
            .OrderByDescending(s => s.Outstanding)
            .Select(s => new SubscriptionOverdueAccountDto(
                s.TenantId, s.TenantName, s.PlanName, s.Outstanding,
                s.OldestUnpaidDueOn!.Value.ToDateTime(TimeOnly.MinValue), s.OpenInvoiceCount,
                s.Access != AccessLevel.Full))
            .ToList();

        var mrr = In(kpis.Mrr);
        await operations.AuditReadAllAsync("ViewSubscriptionRevenue", states.Select(s => s.TenantId).ToList(), cancellationToken);
        return ApiResponse<SubscriptionRevenueDashboardDto>.SuccessResponse(new SubscriptionRevenueDashboardDto(
            ActiveSubscriptions: kpis.Active + kpis.Cancelled,
            AutoRenewSubscriptions: states.Count(SubscriptionDecisions.Renews),
            OverdueAccounts: overdue.Count,
            MonthlyRecurringRevenue: mrr,
            OutstandingAmount: In(kpis.Outstanding),
            CollectedThisMonth: In(kpis.CollectedThisMonth),
            UpcomingRenewals: renewals,
            OverdueAccountRows: overdue,
            AnnualRecurringRevenue: In(kpis.Arr),
            ExpiredSubscriptions: kpis.Expired,
            DeactivatedTenants: kpis.Suspended,
            CollectedAllTime: In(kpis.CollectedAllTime)));
    }
}
