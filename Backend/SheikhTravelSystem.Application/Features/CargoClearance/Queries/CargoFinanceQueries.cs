using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Queries;

public sealed record GetCargoInvoicesByShipmentQuery(int ShipmentId)
    : IRequest<IReadOnlyList<CargoInvoiceDto>>;

public sealed class GetCargoInvoicesByShipmentQueryHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoInvoicesByShipmentQuery, IReadOnlyList<CargoInvoiceDto>>
{
    public Task<IReadOnlyList<CargoInvoiceDto>> Handle(GetCargoInvoicesByShipmentQuery request, CancellationToken ct)
        => repository.GetInvoicesByShipmentAsync(tenantContext.GetRequiredTenantId(), request.ShipmentId, ct);
}

public sealed record GetCargoShipmentProfitabilityQuery(int ShipmentId)
    : IRequest<CargoShipmentProfitabilityDto>;

public sealed class GetCargoShipmentProfitabilityQueryHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoShipmentProfitabilityQuery, CargoShipmentProfitabilityDto>
{
    public Task<CargoShipmentProfitabilityDto> Handle(GetCargoShipmentProfitabilityQuery request, CancellationToken ct)
        => repository.GetShipmentProfitabilityAsync(tenantContext.GetRequiredTenantId(), request.ShipmentId, ct);
}

public sealed record GetCargoPartnersQuery(string? PartnerType = null)
    : IRequest<IReadOnlyList<CargoPartnerDto>>;

public sealed class GetCargoPartnersQueryHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoPartnersQuery, IReadOnlyList<CargoPartnerDto>>
{
    public Task<IReadOnlyList<CargoPartnerDto>> Handle(GetCargoPartnersQuery request, CancellationToken ct)
        => repository.GetPartnersAsync(tenantContext.GetRequiredTenantId(), request.PartnerType, ct);
}

public sealed record GetCargoVendorBillsQuery(int? PartnerId = null, string? Status = null)
    : IRequest<IReadOnlyList<CargoVendorBillDto>>;

public sealed class GetCargoVendorBillsQueryHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoVendorBillsQuery, IReadOnlyList<CargoVendorBillDto>>
{
    public Task<IReadOnlyList<CargoVendorBillDto>> Handle(GetCargoVendorBillsQuery request, CancellationToken ct)
        => repository.GetVendorBillsAsync(tenantContext.GetRequiredTenantId(), request.PartnerId, request.Status, ct);
}
