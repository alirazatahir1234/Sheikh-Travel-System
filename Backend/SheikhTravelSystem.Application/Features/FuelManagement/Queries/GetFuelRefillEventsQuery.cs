using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetFuelRefillEventsQuery(
    int? VehicleId = null,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    int Page = 1,
    int PageSize = 50) : IRequest<ApiResponse<IReadOnlyList<FuelRefillEventDto>>>;

public class GetFuelRefillEventsQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFuelRefillEventsQuery, ApiResponse<IReadOnlyList<FuelRefillEventDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<FuelRefillEventDto>>> Handle(
        GetFuelRefillEventsQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var from = query.FromDate ?? DateTime.UtcNow.AddDays(-30);
        var to = query.ToDate ?? DateTime.UtcNow;
        var offset = (query.Page - 1) * query.PageSize;

        using var connection = dbFactory.CreateConnection();

        var sql = """
            SELECT
                re.Id, re.TenantId, re.VehicleId,
                COALESCE(v.Name, v.RegistrationNumber) AS VehicleName,
                v.RegistrationNumber AS VehicleRegistration,
                re.DriverId, d.FullName AS DriverName,
                re.PreviousLevelLiters, re.NewLevelLiters, re.FuelAddedLiters,
                re.Latitude, re.Longitude, re.LocationAddress,
                re.DetectionMethod, re.SensorReadingId, re.FuelTransactionId,
                re.VerificationStatus, re.EventTime, re.CreatedAt
            FROM FuelRefillEvents re
            INNER JOIN Vehicles v ON v.Id = re.VehicleId AND v.TenantId = re.TenantId
            LEFT JOIN Drivers d ON d.Id = re.DriverId AND d.TenantId = re.TenantId
            WHERE re.TenantId = @TenantId AND re.IsDeleted = 0
              AND re.EventTime BETWEEN @From AND @To
            """;

        if (query.VehicleId.HasValue)
            sql += " AND re.VehicleId = @VehicleId";

        sql += " ORDER BY re.EventTime DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";

        var events = await connection.QueryAsync<FuelRefillEventDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, From = from, To = to, query.VehicleId, Offset = offset, query.PageSize },
            cancellationToken: ct));

        return ApiResponse<IReadOnlyList<FuelRefillEventDto>>.SuccessResponse(events.AsList());
    }
}
