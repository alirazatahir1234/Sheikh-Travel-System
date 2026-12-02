using Dapper;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Queries;

public record GetFuelConfigQuery : IRequest<ApiResponse<FuelConfigDto>>;

public class GetFuelConfigQueryHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<GetFuelConfigQuery, ApiResponse<FuelConfigDto>>
{
    public async Task<ApiResponse<FuelConfigDto>> Handle(GetFuelConfigQuery query, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var config = await connection.QueryFirstOrDefaultAsync<FuelConfigDto>(new CommandDefinition(
            "SELECT * FROM FuelConfigurations WHERE TenantId = @TenantId",
            new { TenantId = tenantId },
            cancellationToken: ct));

        // Return defaults if no config exists yet.
        config ??= new FuelConfigDto(
            Id: 0,
            TenantId: tenantId,
            RefillThresholdLiters: 5.0m,
            RefillStabilitySeconds: 300,
            TheftDropThresholdLiters: 5.0m,
            TheftIgnitionOffOnly: false,
            SensorNoiseToleranceLiters: 2.0m,
            ReadingRetentionDays: 90,
            SmoothingWindowSize: 3,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: null);

        return ApiResponse<FuelConfigDto>.SuccessResponse(config);
    }
}
