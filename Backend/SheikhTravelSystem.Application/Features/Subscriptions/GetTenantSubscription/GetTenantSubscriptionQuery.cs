using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetTenantSubscription;

/// <summary>One company's subscription: status, the sentence that explains it, dates, balance, usage.</summary>
public sealed record GetTenantSubscriptionQuery(int TenantId) : IRequest<ApiResponse<TenantSubscriptionDto>>;

public sealed class GetTenantSubscriptionQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetTenantSubscriptionQuery, ApiResponse<TenantSubscriptionDto>>
{
    private static readonly string[] UsageKeys =
    [
        EntitlementResolver.LimitVehicles, EntitlementResolver.LimitGpsDevices, EntitlementResolver.LimitUsers,
        EntitlementResolver.LimitDrivers, EntitlementResolver.LimitBranches, EntitlementResolver.LimitAiCredits
    ];

    public async Task<ApiResponse<TenantSubscriptionDto>> Handle(GetTenantSubscriptionQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var data = await repository.GetEntitlementDataAsync(request.TenantId, utcNow, ct)
                   ?? throw new NotFoundException("Subscription", request.TenantId);
        var s = data.State;
        var today = s.Today(utcNow);

        var payments = await repository.GetPaymentsAsync(request.TenantId, ct);
        var lastPayment = payments.FirstOrDefault(p => p.Status == "Completed");
        var (reminders, lastReminderAt) = await repository.GetReminderStatsAsync(request.TenantId, ct);
        var profile = await repository.GetTenantProfileAsync(request.TenantId, ct);
        var activity = await repository.GetActivityAsync(request.TenantId, null, 4, ct);
        var licences = await repository.GetDeviceLicencesAsync(request.TenantId, s.CurrentPeriodEnd, ct);

        PendingPlanChangeDto? pending = null;
        if (s.PendingPlanVersionId is { } pendingId && await repository.GetPlanVersionAsync(pendingId, ct) is { } plan)
            pending = new PendingPlanChangeDto(plan.Id, plan.PlanName, plan.Version, s.PendingCycle ?? s.Cycle,
                s.PendingUnits ?? s.LicensedUnits, s.CurrentPeriodEnd.AddDays(1));

        var dto = new TenantSubscriptionDto(
            s.TenantId, s.TenantName, s.TenantCode, profile.CreatedAtUtc, s.Status, s.Access, s.IsManualHold, s.ManualHoldReason,
            SubscriptionViewBuilder.StatusSentence(data, today),
            SubscriptionViewBuilder.Plan(s),
            SubscriptionViewBuilder.Dates(s, today),
            new SubscriptionBalanceDto(
                s.Outstanding, s.OpenInvoiceCount, s.CurrencyCode, data.OldestOpenInvoiceNumber, data.OldestOpenInvoiceId,
                lastPayment?.Amount, lastPayment?.ReceivedOn, lastPayment?.Method, lastPayment?.Reference, reminders, lastReminderAt)
            {
                PaymentStatus = SubscriptionViewBuilder.PaymentStatus(s, today, data.OldestOpenInvoiceId, payments),
                PaidToDate = SubscriptionViewBuilder.PaidToDate(s, payments)
            },
            SubscriptionViewBuilder.Experience(s, today, licences.Count(l => l.Status == "Active")),
            SubscriptionViewBuilder.Usage(EntitlementBuilder.Limits(data, today), UsageKeys),
            activity,
            SubscriptionViewBuilder.Timeline(s, today),
            SubscriptionViewBuilder.Actions(s),
            pending,
            s.TerminationRequestedByUserId is { } requestedBy
                ? new PendingTerminationDto(requestedBy, profile.TerminationRequestedByName,
                    s.TerminationRequestedAtUtc ?? utcNow.UtcDateTime, s.TerminationReason)
                : null,
            licences.Count,
            SubscriptionOperations.RowVersion(s));

        await operations.AuditReadAsync(request.TenantId, "ViewSubscription", ct);
        return ApiResponse<TenantSubscriptionDto>.SuccessResponse(dto);
    }
}
