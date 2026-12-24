using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetVehicleFuelHistoryQuery(
    int VehicleId,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    int Page = 1,
    int PageSize = 100) : IRequest<ApiResponse<IReadOnlyList<FuelReadingDto>>>;

public class GetVehicleFuelHistoryQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetVehicleFuelHistoryQuery, ApiResponse<IReadOnlyList<FuelReadingDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<FuelReadingDto>>> Handle(
        GetVehicleFuelHistoryQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var fromDate = query.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = query.ToDate ?? DateTime.UtcNow;
        var offset = (query.Page - 1) * query.PageSize;

        using var connection = dbFactory.CreateConnection();

        var readings = await connection.QueryAsync<FuelReadingDto>(new CommandDefinition("""
            SELECT
                fr.Id,
                fr.VehicleId,
                COALESCE(v.Name, v.RegistrationNumber) AS VehicleName,
                fr.RawValue,
                fr.CalibratedLiters,
                fr.FuelPercentage,
                fr.Latitude,
                fr.Longitude,
                fr.IgnitionStatus,
                fr.ReadingSource,
                fr.DeviceTimestamp
            FROM FuelReadings fr
            INNER JOIN Vehicles v ON v.Id = fr.VehicleId AND v.TenantId = fr.TenantId
            WHERE fr.TenantId = @TenantId
              AND fr.VehicleId = @VehicleId
              AND fr.IsDeleted = 0
              AND fr.DeviceTimestamp BETWEEN @FromDate AND @ToDate
            ORDER BY fr.DeviceTimestamp DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            new { TenantId = tenantId, query.VehicleId, FromDate = fromDate, ToDate = toDate, Offset = offset, query.PageSize },
            cancellationToken: ct));

        return ApiResponse<IReadOnlyList<FuelReadingDto>>.SuccessResponse(readings.AsList());
    }
}
