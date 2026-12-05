using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Queries;

public sealed record GetCargoDashboardSummaryQuery : IRequest<CargoDashboardSummaryDto>;

public sealed class GetCargoDashboardSummaryQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoDashboardSummaryQuery, CargoDashboardSummaryDto>
{
    public Task<CargoDashboardSummaryDto> Handle(GetCargoDashboardSummaryQuery request, CancellationToken ct)
        => repository.GetDashboardSummaryAsync(tenantContext.GetRequiredTenantId(), ct);
}

public sealed record GetCargoImportersQuery(string? Search = null, bool? IsActive = null)
    : IRequest<IReadOnlyList<CargoImporterDto>>;

public sealed class GetCargoImportersQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : IRequestHandler<GetCargoImportersQuery, IReadOnlyList<CargoImporterDto>>
{
    public async Task<IReadOnlyList<CargoImporterDto>> Handle(GetCargoImportersQuery request, CancellationToken ct)
    {
        var importers = await repository.GetImportersAsync(
            tenantContext.GetRequiredTenantId(), request.Search, request.IsActive, ct);
        return currentUser.HasPermission(CargoClearancePermissions.FinanceView)
            ? importers
            : importers.Select(importer => importer with { CreditLimit = null }).ToList();
    }
}

public sealed record GetCargoImporterByIdQuery(int Id) : IRequest<CargoImporterDto?>;

public sealed class GetCargoImporterByIdQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : IRequestHandler<GetCargoImporterByIdQuery, CargoImporterDto?>
{
    public async Task<CargoImporterDto?> Handle(GetCargoImporterByIdQuery request, CancellationToken ct)
    {
        var includeUnmasked = currentUser.HasPermission(CargoClearancePermissions.PiiView);
        var importer = await repository.GetImporterByIdAsync(
            tenantContext.GetRequiredTenantId(), request.Id, includeUnmasked, ct);
        return importer is null || currentUser.HasPermission(CargoClearancePermissions.FinanceView)
            ? importer
            : importer with { CreditLimit = null };
    }
}

public sealed record GetCargoPswAuthorizationsQuery(int? ImporterId = null)
    : IRequest<IReadOnlyList<CargoPswAuthorizationDto>>;

public sealed class GetCargoPswAuthorizationsQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoPswAuthorizationsQuery, IReadOnlyList<CargoPswAuthorizationDto>>
{
    public Task<IReadOnlyList<CargoPswAuthorizationDto>> Handle(GetCargoPswAuthorizationsQuery request, CancellationToken ct)
        => repository.GetPswAuthorizationsAsync(tenantContext.GetRequiredTenantId(), request.ImporterId, ct);
}

public sealed record GetCargoShipmentsQuery(
    string? Status = null,
    string? TransportMode = null,
    int? ImporterId = null,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    string? Search = null) : IRequest<IReadOnlyList<CargoShipmentListDto>>;

public sealed class GetCargoShipmentsQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoShipmentsQuery, IReadOnlyList<CargoShipmentListDto>>
{
    public Task<IReadOnlyList<CargoShipmentListDto>> Handle(GetCargoShipmentsQuery request, CancellationToken ct)
        => repository.GetShipmentsAsync(
            tenantContext.GetRequiredTenantId(),
            request.Status,
            request.TransportMode,
            request.ImporterId,
            request.FromDate,
            request.ToDate,
            request.Search,
            ct);
}

public sealed record GetCargoShipmentByIdQuery(int Id) : IRequest<CargoShipmentDetailDto?>;

public sealed class GetCargoShipmentByIdQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoShipmentByIdQuery, CargoShipmentDetailDto?>
{
    public Task<CargoShipmentDetailDto?> Handle(GetCargoShipmentByIdQuery request, CancellationToken ct)
        => repository.GetShipmentByIdAsync(tenantContext.GetRequiredTenantId(), request.Id, ct);
}

public sealed record TrackCargoShipmentByNumberQuery(string ShipmentNo) : IRequest<CargoPortalTrackingDto?>;

public sealed class TrackCargoShipmentByNumberQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<TrackCargoShipmentByNumberQuery, CargoPortalTrackingDto?>
{
    public Task<CargoPortalTrackingDto?> Handle(TrackCargoShipmentByNumberQuery request, CancellationToken ct)
        => repository.TrackShipmentByNumberAsync(tenantContext.GetRequiredTenantId(), request.ShipmentNo.Trim(), ct);
}

public sealed record GetCargoFollowUpTasksQuery(int? ShipmentId = null, string? Status = null)
    : IRequest<IReadOnlyList<CargoFollowUpTaskDto>>;

public sealed class GetCargoFollowUpTasksQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoFollowUpTasksQuery, IReadOnlyList<CargoFollowUpTaskDto>>
{
    public Task<IReadOnlyList<CargoFollowUpTaskDto>> Handle(GetCargoFollowUpTasksQuery request, CancellationToken ct)
        => repository.GetFollowUpTasksAsync(tenantContext.GetRequiredTenantId(), request.ShipmentId, request.Status, ct);
}

public sealed record GetCargoDemurrageRecordsQuery(string? Status = null)
    : IRequest<IReadOnlyList<CargoDemurrageRecordDto>>;

public sealed class GetCargoDemurrageRecordsQueryHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoDemurrageRecordsQuery, IReadOnlyList<CargoDemurrageRecordDto>>
{
    public Task<IReadOnlyList<CargoDemurrageRecordDto>> Handle(GetCargoDemurrageRecordsQuery request, CancellationToken ct)
        => repository.GetDemurrageRecordsAsync(tenantContext.GetRequiredTenantId(), request.Status, ct);
}
