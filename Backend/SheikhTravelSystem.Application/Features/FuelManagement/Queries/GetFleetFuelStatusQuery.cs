using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

/// <summary>Live fuel status for all vehicles in the fleet — powers the dashboard monitoring table.</summary>
public record GetFleetFuelStatusQuery : IRequest<ApiResponse<IReadOnlyList<VehicleFuelStatusDto>>>;

public class GetFleetFuelStatusQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFleetFuelStatusQuery, ApiResponse<IReadOnlyList<VehicleFuelStatusDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<VehicleFuelStatusDto>>> Handle(
        GetFleetFuelStatusQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var vehicles = await connection.QueryAsync<VehicleFuelStatusDto>(new CommandDefinition("""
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
            WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
            ORDER BY
                CASE WHEN vcl.FuelPercentage < 15 THEN 0 ELSE 1 END, -- Low fuel first
                v.Name
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return ApiResponse<IReadOnlyList<VehicleFuelStatusDto>>.SuccessResponse(vehicles.AsList());
    }
}
