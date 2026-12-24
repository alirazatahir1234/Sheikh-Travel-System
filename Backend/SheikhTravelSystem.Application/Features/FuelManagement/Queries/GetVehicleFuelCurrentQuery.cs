using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetVehicleFuelCurrentQuery(int VehicleId) : IRequest<ApiResponse<VehicleFuelStatusDto>>;

public class GetVehicleFuelCurrentQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetVehicleFuelCurrentQuery, ApiResponse<VehicleFuelStatusDto>>
{
    public async Task<ApiResponse<VehicleFuelStatusDto>> Handle(GetVehicleFuelCurrentQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var result = await connection.QueryFirstOrDefaultAsync<VehicleFuelStatusDto>(new CommandDefinition("""
            SELECT
                v.Id AS VehicleId,
                COALESCE(v.Name, v.RegistrationNumber) AS VehicleName,
                v.RegistrationNumber AS VehicleRegistration,
                d.Id AS DriverId,
                d.FullName AS DriverName,
                vcl.CalibratedFuelLiters AS CurrentFuelLiters,
                vcl.FuelPercentage,
                ISNULL(fs.TankCapacityLiters, ISNULL(v.TankCapacityLiters, 0)) AS TankCapacityLiters,
                CAST(NULL AS DECIMAL(10,2)) AS EstimatedRangeKm,
                vcl.LastFuelReadingAt AS LastFuelUpdate,
                vcl.Latitude,
                vcl.Longitude,
                vcl.Ignition AS IgnitionStatus,
                CASE
                    WHEN fs.Id IS NULL THEN N'NoSensor'
                    WHEN vcl.CalibratedFuelLiters IS NULL THEN N'NoData'
                    WHEN vcl.FuelPercentage < 15 THEN N'LowFuel'
                    ELSE N'Normal'
                END AS Status
            FROM Vehicles v
            LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            LEFT JOIN FuelSensors fs ON fs.VehicleId = v.Id AND fs.TenantId = v.TenantId AND fs.IsActive = 1 AND fs.IsDeleted = 0
            LEFT JOIN Drivers d ON d.Id = vcl.DriverId AND d.TenantId = v.TenantId
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """, new { query.VehicleId, TenantId = tenantId }, cancellationToken: ct));

        if (result is null)
            return ApiResponse<VehicleFuelStatusDto>.FailResponse("Vehicle not found.");

        return ApiResponse<VehicleFuelStatusDto>.SuccessResponse(result);
    }
}
