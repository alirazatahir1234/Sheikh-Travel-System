using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetInvoiceDocument;

/// <summary>
/// One invoice with what its print page needs. With a tenant id it is a platform read; without
/// one it is the caller's own company, taken from the token.
/// </summary>
public sealed record GetInvoiceDocumentQuery(int? TenantId, int InvoiceId) : IRequest<ApiResponse<InvoiceDocumentDto>>;

public sealed class GetInvoiceDocumentQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetInvoiceDocumentQuery, ApiResponse<InvoiceDocumentDto>>
{
    public async Task<ApiResponse<InvoiceDocumentDto>> Handle(GetInvoiceDocumentQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        int tenantId;
        if (request.TenantId is { } platformTenantId)
        {
            context.Require(SubscriptionPermissions.View);
            tenantId = platformTenantId;
        }
        else
        {
            context.Require(SubscriptionPermissions.TenantBillingView);
            tenantId = context.TenantId;
        }

        var utcNow = context.UtcNow;
        var state = await repository.GetStateAsync(tenantId, ct) ?? throw new NotFoundException("Subscription", tenantId);
        var invoice = await repository.GetInvoiceAsync(tenantId, request.InvoiceId, state.Today(utcNow), ct)
                      ?? throw new NotFoundException("Invoice", request.InvoiceId);
        var payments = (await repository.GetPaymentsAsync(tenantId, ct)).Where(p => p.InvoiceId == invoice.Id).ToList();

        var party = await repository.GetInvoicePartyAsync(tenantId, ct);

        if (request.TenantId is not null) await operations.AuditReadAsync(tenantId, "ViewInvoice", ct);
        return ApiResponse<InvoiceDocumentDto>.SuccessResponse(new InvoiceDocumentDto(
            invoice, state.TenantName, state.TenantCode, await repository.GetBillingEmailAsync(tenantId, ct), payments)
        {
            LegalName = party.LegalName,
            CompanyTRN = party.CompanyTRN,
            BillingAddress = party.BillingAddress,
            BillingContactName = party.BillingContactName
        });
    }
}
