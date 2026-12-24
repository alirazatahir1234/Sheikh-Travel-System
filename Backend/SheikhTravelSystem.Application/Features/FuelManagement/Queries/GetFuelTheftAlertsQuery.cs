using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetFuelTheftAlertsQuery(
    int? VehicleId = null,
    string? Status = null,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    int Page = 1,
    int PageSize = 50) : IRequest<ApiResponse<IReadOnlyList<FuelTheftAlertDto>>>;

public class GetFuelTheftAlertsQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFuelTheftAlertsQuery, ApiResponse<IReadOnlyList<FuelTheftAlertDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<FuelTheftAlertDto>>> Handle(
        GetFuelTheftAlertsQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var from = query.FromDate ?? DateTime.UtcNow.AddDays(-30);
        var to = query.ToDate ?? DateTime.UtcNow;
        var offset = (query.Page - 1) * query.PageSize;

        using var connection = dbFactory.CreateConnection();

        var sql = """
            SELECT
                ta.Id, ta.TenantId, ta.VehicleId,
                COALESCE(v.Name, v.RegistrationNumber) AS VehicleName,
                v.RegistrationNumber AS VehicleRegistration,
                ta.PreviousLevelLiters, ta.CurrentLevelLiters, ta.FuelLostLiters,
                ta.Latitude, ta.Longitude, ta.IgnitionAtEvent, ta.VehicleMoving,
                ta.Severity, ta.AlertStatus, ta.GpsAlertEventId,
                ta.EventTime, ta.ResolvedAt, ta.ResolvedBy, ta.Notes, ta.CreatedAt
            FROM FuelTheftAlerts ta
            INNER JOIN Vehicles v ON v.Id = ta.VehicleId AND v.TenantId = ta.TenantId
            WHERE ta.TenantId = @TenantId AND ta.IsDeleted = 0
              AND ta.EventTime BETWEEN @From AND @To
            """;

        if (query.VehicleId.HasValue)
            sql += " AND ta.VehicleId = @VehicleId";
        if (!string.IsNullOrEmpty(query.Status))
            sql += " AND ta.AlertStatus = @Status";

        sql += " ORDER BY ta.EventTime DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";

        var alerts = await connection.QueryAsync<FuelTheftAlertDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, From = from, To = to, query.VehicleId, query.Status, Offset = offset, query.PageSize },
            cancellationToken: ct));

        return ApiResponse<IReadOnlyList<FuelTheftAlertDto>>.SuccessResponse(alerts.AsList());
    }
}
