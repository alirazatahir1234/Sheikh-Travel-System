using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetTenantBilling;

/// <summary>Invoices and payments of one company. Payments are money only; lifecycle events live in the activity log.</summary>
public sealed record GetTenantBillingQuery(int TenantId) : IRequest<ApiResponse<BillingPageDto>>;

public sealed class GetTenantBillingQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetTenantBillingQuery, ApiResponse<BillingPageDto>>
{
    public async Task<ApiResponse<BillingPageDto>> Handle(GetTenantBillingQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        var state = await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var invoices = await repository.GetInvoicesAsync(request.TenantId, state.Today(utcNow), ct);
        var payments = await repository.GetPaymentsAsync(request.TenantId, ct);

        await operations.AuditReadAsync(request.TenantId, "ViewBilling", ct);
        return ApiResponse<BillingPageDto>.SuccessResponse(new BillingPageDto(
            invoices, payments, SubscriptionViewBuilder.Reconciliation(invoices, payments), state.Outstanding, state.CurrencyCode));
    }
}
