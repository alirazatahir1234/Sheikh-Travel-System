using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.FuelLogs.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelLogs.Queries;

public record GetFuelLogByIdQuery(int Id) : IRequest<ApiResponse<FuelLogDto>>;

public class GetFuelLogByIdQueryHandler(
    IFuelLogRepository fuelLogRepository,
    ITenantContext tenantContext,
    IFileStorageService fileStorage)
    : IRequestHandler<GetFuelLogByIdQuery, ApiResponse<FuelLogDto>>
{
    public async Task<ApiResponse<FuelLogDto>> Handle(GetFuelLogByIdQuery request, CancellationToken cancellationToken)
    {
        var fuelLog = await fuelLogRepository.GetByIdAsync(request.Id, tenantContext.GetRequiredTenantId(), cancellationToken);

        if (fuelLog == null)
            throw new NotFoundException("FuelLog", request.Id);

        if (!string.IsNullOrWhiteSpace(fuelLog.ReceiptUrl))
            fuelLog = fuelLog with { ReceiptUrl = fileStorage.ResolveReadUrl(fuelLog.ReceiptUrl) };

        return ApiResponse<FuelLogDto>.SuccessResponse(fuelLog);
    }
}
