using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetFuelSensorsQuery(int? VehicleId = null, bool? ActiveOnly = true)
    : IRequest<ApiResponse<IReadOnlyList<FuelSensorDto>>>;

public class GetFuelSensorsQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFuelSensorsQuery, ApiResponse<IReadOnlyList<FuelSensorDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<FuelSensorDto>>> Handle(GetFuelSensorsQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var sql = """
            SELECT
                fs.Id, fs.TenantId, fs.VehicleId,
                v.Name AS VehicleName, v.RegistrationNumber AS VehicleRegistration,
                fs.SensorType, fs.SensorModel, fs.TankCapacityLiters,
                fs.CalibrationJson, fs.MinVoltage, fs.MaxVoltage,
                fs.IsActive, fs.InstalledAt, fs.CreatedAt, fs.UpdatedAt,
                lr.CalibratedLiters AS LatestFuelLiters,
                lr.FuelPercentage   AS LatestFuelPercentage,
                lr.DeviceTimestamp  AS LatestReadingAt
            FROM FuelSensors fs
            INNER JOIN Vehicles v ON v.Id = fs.VehicleId AND v.TenantId = fs.TenantId
            LEFT JOIN (
                SELECT VehicleId, CalibratedLiters, FuelPercentage, DeviceTimestamp,
                       ROW_NUMBER() OVER (PARTITION BY VehicleId ORDER BY DeviceTimestamp DESC) AS rn
                FROM FuelReadings WHERE TenantId = @TenantId AND IsDeleted = 0
            ) lr ON lr.VehicleId = fs.VehicleId AND lr.rn = 1
            WHERE fs.TenantId = @TenantId AND fs.IsDeleted = 0
            """;

        if (query.VehicleId.HasValue)
            sql += " AND fs.VehicleId = @VehicleId";
        if (query.ActiveOnly == true)
            sql += " AND fs.IsActive = 1";

        sql += " ORDER BY v.Name";

        var sensors = await connection.QueryAsync<FuelSensorDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, query.VehicleId },
            cancellationToken: ct));

        return ApiResponse<IReadOnlyList<FuelSensorDto>>.SuccessResponse(sensors.AsList());
    }
}
