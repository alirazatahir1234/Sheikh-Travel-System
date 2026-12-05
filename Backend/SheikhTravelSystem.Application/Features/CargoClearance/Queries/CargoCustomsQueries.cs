using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Queries;

public sealed record GetCustomsDeclarationsByShipmentQuery(int ShipmentId)
    : IRequest<IReadOnlyList<CustomsDeclarationDetailDto>>;

public sealed class GetCustomsDeclarationsByShipmentQueryHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser)
    : IRequestHandler<GetCustomsDeclarationsByShipmentQuery, IReadOnlyList<CustomsDeclarationDetailDto>>
{
    public async Task<IReadOnlyList<CustomsDeclarationDetailDto>> Handle(
        GetCustomsDeclarationsByShipmentQuery request, CancellationToken ct)
    {
        var declarations = await repository.GetDeclarationsByShipmentAsync(
            tenantContext.GetRequiredTenantId(), request.ShipmentId, ct);
        return currentUser.HasPermission(CargoClearancePermissions.FinanceView)
            ? declarations
            : declarations.Select(declaration => declaration with { Assessments = [] }).ToList();
    }
}

public sealed record GetCargoDocumentOcrQuery(int DocumentId) : IRequest<CargoDocumentOcrResultDto?>;

public sealed class GetCargoDocumentOcrQueryHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext) : IRequestHandler<GetCargoDocumentOcrQuery, CargoDocumentOcrResultDto?>
{
    public Task<CargoDocumentOcrResultDto?> Handle(GetCargoDocumentOcrQuery request, CancellationToken ct)
        => repository.GetDocumentOcrAsync(tenantContext.GetRequiredTenantId(), request.DocumentId, ct);
}
