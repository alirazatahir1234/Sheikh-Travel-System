using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetFuelConsumptionReportQuery(
    int? VehicleId = null,
    int? DriverId = null,
    string PeriodType = "Daily",
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    int Page = 1,
    int PageSize = 50) : IRequest<ApiResponse<IReadOnlyList<FuelConsumptionRecordDto>>>;

public class GetFuelConsumptionReportQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFuelConsumptionReportQuery, ApiResponse<IReadOnlyList<FuelConsumptionRecordDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<FuelConsumptionRecordDto>>> Handle(
        GetFuelConsumptionReportQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var from = query.FromDate ?? DateTime.UtcNow.AddDays(-30);
        var to = query.ToDate ?? DateTime.UtcNow;
        var offset = (query.Page - 1) * query.PageSize;

        using var connection = dbFactory.CreateConnection();

        var sql = """
            SELECT
                cr.Id, cr.VehicleId,
                COALESCE(v.Name, v.RegistrationNumber) AS VehicleName,
                v.RegistrationNumber AS VehicleRegistration,
                cr.DriverId, d.FullName AS DriverName,
                cr.TripId, cr.PeriodType, cr.PeriodStart, cr.PeriodEnd,
                cr.StartLevelLiters, cr.EndLevelLiters, cr.FuelConsumedLiters,
                cr.DistanceKm, cr.KmPerLiter, cr.LitersPer100Km,
                cr.FuelAddedDuringPeriod, cr.CalculationMethod
            FROM FuelConsumptionRecords cr
            INNER JOIN Vehicles v ON v.Id = cr.VehicleId AND v.TenantId = cr.TenantId
            LEFT JOIN Drivers d ON d.Id = cr.DriverId AND d.TenantId = cr.TenantId
            WHERE cr.TenantId = @TenantId AND cr.IsDeleted = 0
              AND cr.PeriodType = @PeriodType
              AND cr.PeriodStart >= @From AND cr.PeriodEnd <= @To
            """;

        if (query.VehicleId.HasValue)
            sql += " AND cr.VehicleId = @VehicleId";
        if (query.DriverId.HasValue)
            sql += " AND cr.DriverId = @DriverId";

        sql += " ORDER BY cr.PeriodStart DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";

        var records = await connection.QueryAsync<FuelConsumptionRecordDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, query.PeriodType, From = from, To = to, query.VehicleId, query.DriverId, Offset = offset, query.PageSize },
            cancellationToken: ct));

        return ApiResponse<IReadOnlyList<FuelConsumptionRecordDto>>.SuccessResponse(records.AsList());
    }
}
