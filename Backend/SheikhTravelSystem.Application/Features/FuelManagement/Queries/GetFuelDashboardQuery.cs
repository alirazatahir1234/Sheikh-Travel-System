using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetFuelDashboardQuery : IRequest<ApiResponse<FuelDashboardDto>>;

public class GetFuelDashboardQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFuelDashboardQuery, ApiResponse<FuelDashboardDto>>
{
    public async Task<ApiResponse<FuelDashboardDto>> Handle(GetFuelDashboardQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var dashboard = await connection.QueryFirstAsync<FuelDashboardDto>(new CommandDefinition("""
            DECLARE @Today DATE = CAST(GETUTCDATE() AS DATE);
            DECLARE @WeekAgo DATETIME2 = DATEADD(DAY, -7, GETUTCDATE());

            SELECT
                -- Total fuel available across fleet (from latest calibrated readings)
                ISNULL((
                    SELECT SUM(vcl.CalibratedFuelLiters)
                    FROM VehicleCurrentLocation vcl
                    INNER JOIN Vehicles v ON v.Id = vcl.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE vcl.CalibratedFuelLiters IS NOT NULL
                ), 0) AS TotalFuelAvailableLiters,

                -- Today's consumption (from manual fuel logs as a proxy until sensor consumption is in Phase 4)
                ISNULL((
                    SELECT SUM(fl.Liters)
                    FROM FuelLogs fl
                    WHERE fl.TenantId = @TenantId AND fl.IsDeleted = 0
                      AND CAST(fl.FuelDate AS DATE) = @Today
                ), 0) AS TodayConsumptionLiters,

                -- Today's fuel expenses
                ISNULL((
                    SELECT SUM(fl.TotalCost)
                    FROM FuelLogs fl
                    WHERE fl.TenantId = @TenantId AND fl.IsDeleted = 0
                      AND CAST(fl.FuelDate AS DATE) = @Today
                ), 0) AS TodayFuelExpensesPkr,

                -- Refueling events in the last 7 days
                (SELECT COUNT(*)
                 FROM FuelRefillEvents re
                 INNER JOIN Vehicles v ON v.Id = re.VehicleId AND v.TenantId = re.TenantId
                 WHERE re.TenantId = @TenantId AND re.IsDeleted = 0 AND re.EventTime >= @WeekAgo
                ) AS RefuelingEventsThisWeek,

                -- Theft alerts nobody has closed yet
                (SELECT COUNT(*)
                 FROM FuelTheftAlerts ta
                 INNER JOIN Vehicles v ON v.Id = ta.VehicleId AND v.TenantId = ta.TenantId
                 WHERE ta.TenantId = @TenantId AND ta.IsDeleted = 0 AND ta.AlertStatus IN (N'Open', N'Investigating')
                ) AS OpenTheftAlerts,

                -- Average KM/Litre (from fuel logs + trip data)
                CAST(NULL AS DECIMAL(10,2)) AS AverageKmPerLiter,

                -- Vehicles with active sensors
                (SELECT COUNT(DISTINCT fs.VehicleId)
                 FROM FuelSensors fs
                 INNER JOIN Vehicles v ON v.Id = fs.VehicleId AND v.TenantId = fs.TenantId AND v.IsDeleted = 0
                 WHERE fs.TenantId = @TenantId AND fs.IsActive = 1 AND fs.IsDeleted = 0
                ) AS VehiclesWithSensors,

                -- Total vehicles
                (SELECT COUNT(*)
                 FROM Vehicles v
                 WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
                ) AS TotalVehicles
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return ApiResponse<FuelDashboardDto>.SuccessResponse(dashboard);
    }
}
