using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetSubscriptionsPage;

/// <summary>
/// Platform scope: every company's subscription with the KPIs and the "needs action" queue.
/// The KPIs always cover all companies; the filters narrow the rows only.
/// </summary>
/// <param name="Filter">needsAction, suspendsSoon or overLimit.</param>
public sealed record GetSubscriptionsPageQuery(string? Status, string? PlanCode, string? Search, string? Filter)
    : IRequest<ApiResponse<SubscriptionsPageDto>>;

public sealed class GetSubscriptionsPageQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetSubscriptionsPageQuery, ApiResponse<SubscriptionsPageDto>>
{
    public async Task<ApiResponse<SubscriptionsPageDto>> Handle(GetSubscriptionsPageQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        var states = await repository.GetAllStatesAsync(ct);
        var lastRun = await repository.GetLastLifecycleRunAsync(ct);
        var (monthStart, monthStartUtc) = SubscriptionViewBuilder.RevenueMonth(utcNow);
        var collected = await repository.GetCollectedAsync(monthStart, monthStartUtc, ct);
        var kpis = SubscriptionViewBuilder.Kpis(states, utcNow, lastRun, collected);
        var needsAction = SubscriptionViewBuilder.NeedsAction(
            states, utcNow,
            await repository.GetPendingOverridesAsync(ct),
            await repository.GetOpenChangeRequestsAsync(null, ct),
            kpis);

        IEnumerable<SubscriptionListRowDto> rows = states.Select(s => SubscriptionViewBuilder.Row(s, s.Today(utcNow)));

        if (SubscriptionStatusText.TryParse(request.Status, out var status))
            rows = rows.Where(r => r.Status == status);
        if (!string.IsNullOrWhiteSpace(request.PlanCode))
            rows = rows.Where(r => string.Equals(r.PlanCode, request.PlanCode.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            rows = rows.Where(r => r.TenantName.Contains(term, StringComparison.OrdinalIgnoreCase)
                                   || (r.TenantCode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        rows = request.Filter?.Trim().ToLowerInvariant() switch
        {
            "needsaction" => rows.Where(r => r.NeedsAction),
            "suspendssoon" => rows.Where(r => r.Status is SubscriptionStatus.PastDue or SubscriptionStatus.Restricted
                                              && r.SuspendsOn is { } on
                                              && on.DayNumber - SubscriptionClock.Today(utcNow, null).DayNumber <= 7),
            "overlimit" => rows.Where(r => r.OverLimit),
            _ => rows
        };

        // Most urgent first: by the date something happens, then by name.
        var ordered = rows
            .OrderBy(r => r.Status switch
            {
                SubscriptionStatus.Restricted => 0,
                SubscriptionStatus.PastDue => 1,
                SubscriptionStatus.Trial => 2,
                SubscriptionStatus.Active => 3,
                SubscriptionStatus.Cancelled => 4,
                SubscriptionStatus.Suspended => 5,
                SubscriptionStatus.Expired => 6,
                SubscriptionStatus.Pending => 7,
                _ => 8
            })
            .ThenBy(r => r.KeyDate ?? DateOnly.MaxValue)
            .ThenBy(r => r.TenantName)
            .ToList();

        await operations.AuditReadAllAsync("ListSubscriptions", states.Select(s => s.TenantId).ToList(), ct);
        return ApiResponse<SubscriptionsPageDto>.SuccessResponse(new SubscriptionsPageDto(kpis, needsAction, ordered));
    }
}
