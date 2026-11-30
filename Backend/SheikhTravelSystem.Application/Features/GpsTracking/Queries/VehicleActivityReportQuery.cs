using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Queries;

/// <summary>The Vehicle Activity Report for one vehicle and one period.</summary>
/// <param name="IncludePositionLog">Adds the position log appendix; off unless asked for.</param>
public record GetVehicleActivityReportQuery(
    int? VehicleId,
    DateTime? FromDate,
    DateTime? ToDate,
    bool IncludePositionLog = false)
    : IRequest<ApiResponse<VehicleActivityReportDto>>;

public class GetVehicleActivityReportQueryHandler(IGpsTrackingRepository gpsTrackingRepository)
    : IRequestHandler<GetVehicleActivityReportQuery, ApiResponse<VehicleActivityReportDto>>
{
    public Task<ApiResponse<VehicleActivityReportDto>> Handle(
        GetVehicleActivityReportQuery request,
        CancellationToken cancellationToken)
        => gpsTrackingRepository.GetVehicleActivityReportAsync(request, cancellationToken);
}
