using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Queries;

public sealed record GetCargoWarehouseReceiptsQuery(int? ShipmentId = null)
    : IRequest<IReadOnlyList<CargoWarehouseReceiptDto>>;

public sealed class GetCargoWarehouseReceiptsQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoWarehouseReceiptsQuery, IReadOnlyList<CargoWarehouseReceiptDto>>
{
    public Task<IReadOnlyList<CargoWarehouseReceiptDto>> Handle(GetCargoWarehouseReceiptsQuery request, CancellationToken ct)
        => repository.GetWarehouseReceiptsAsync(tenantContext.GetRequiredTenantId(), request.ShipmentId, ct);
}

public sealed record GetCargoDeliveriesByShipmentQuery(int ShipmentId)
    : IRequest<IReadOnlyList<CargoDeliveryDto>>;

public sealed class GetCargoDeliveriesByShipmentQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoDeliveriesByShipmentQuery, IReadOnlyList<CargoDeliveryDto>>
{
    public Task<IReadOnlyList<CargoDeliveryDto>> Handle(GetCargoDeliveriesByShipmentQuery request, CancellationToken ct)
        => repository.GetDeliveriesByShipmentAsync(tenantContext.GetRequiredTenantId(), request.ShipmentId, ct);
}

public sealed record GetCargoNotificationRulesQuery : IRequest<IReadOnlyList<CargoNotificationRuleDto>>;

public sealed class GetCargoNotificationRulesQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoNotificationRulesQuery, IReadOnlyList<CargoNotificationRuleDto>>
{
    public Task<IReadOnlyList<CargoNotificationRuleDto>> Handle(GetCargoNotificationRulesQuery request, CancellationToken ct)
        => repository.GetNotificationRulesAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetCargoExchangeRatesQuery : IRequest<IReadOnlyList<CargoExchangeRateDto>>;

public sealed class GetCargoExchangeRatesQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoExchangeRatesQuery, IReadOnlyList<CargoExchangeRateDto>>
{
    public Task<IReadOnlyList<CargoExchangeRateDto>> Handle(GetCargoExchangeRatesQuery request, CancellationToken ct)
        => repository.GetExchangeRatesAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetCargoCompanyDefaultsQuery : IRequest<CargoCompanyDefaultsDto>;

public sealed class GetCargoCompanyDefaultsQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoCompanyDefaultsQuery, CargoCompanyDefaultsDto>
{
    public Task<CargoCompanyDefaultsDto> Handle(GetCargoCompanyDefaultsQuery request, CancellationToken ct)
        => repository.GetCompanyDefaultsAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetCargoChargeCategoriesQuery : IRequest<IReadOnlyList<CargoChargeCategoryDto>>;

public sealed class GetCargoChargeCategoriesQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoChargeCategoriesQuery, IReadOnlyList<CargoChargeCategoryDto>>
{
    public Task<IReadOnlyList<CargoChargeCategoryDto>> Handle(GetCargoChargeCategoriesQuery request, CancellationToken ct)
        => repository.GetChargeCategoriesAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetCargoShipmentRegisterReportQuery(
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    string? Status = null,
    string? TransportMode = null) : IRequest<IReadOnlyList<CargoShipmentReportRowDto>>;

public sealed class GetCargoShipmentRegisterReportQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser)
    : IRequestHandler<GetCargoShipmentRegisterReportQuery, IReadOnlyList<CargoShipmentReportRowDto>>
{
    public Task<IReadOnlyList<CargoShipmentReportRowDto>> Handle(GetCargoShipmentRegisterReportQuery request, CancellationToken ct)
    {
        var includeFinancials = currentUser.HasPermission(CargoClearancePermissions.FinanceView);
        return repository.GetShipmentRegisterReportAsync(
            tenantContext.GetRequiredTenantId(),
            request.FromDate,
            request.ToDate,
            request.Status,
            request.TransportMode,
            includeFinancials,
            ct);
    }
}

public sealed record GetCargoOutstandingReportQuery : IRequest<IReadOnlyList<CargoOutstandingImporterDto>>;

public sealed class GetCargoOutstandingReportQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext)
    : IRequestHandler<GetCargoOutstandingReportQuery, IReadOnlyList<CargoOutstandingImporterDto>>
{
    public Task<IReadOnlyList<CargoOutstandingImporterDto>> Handle(GetCargoOutstandingReportQuery request, CancellationToken ct)
        => repository.GetOutstandingImportersReportAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetCargoRevenueSummaryReportQuery(DateTime? FromDate = null, DateTime? ToDate = null)
    : IRequest<CargoRevenueSummaryDto>;

public sealed class GetCargoRevenueSummaryReportQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoRevenueSummaryReportQuery, CargoRevenueSummaryDto>
{
    public Task<CargoRevenueSummaryDto> Handle(GetCargoRevenueSummaryReportQuery request, CancellationToken ct)
        => repository.GetRevenueSummaryReportAsync(tenantContext.GetRequiredTenantId(), request.FromDate, request.ToDate, ct);
}

public sealed record GetCargoBranchPerformanceQuery : IRequest<IReadOnlyList<CargoBranchPerformanceDto>>;

public sealed class GetCargoBranchPerformanceQueryHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoBranchPerformanceQuery, IReadOnlyList<CargoBranchPerformanceDto>>
{
    public Task<IReadOnlyList<CargoBranchPerformanceDto>> Handle(GetCargoBranchPerformanceQuery request, CancellationToken ct)
        => repository.GetBranchPerformanceAsync(tenantContext.GetRequiredTenantId(), ct);
}
