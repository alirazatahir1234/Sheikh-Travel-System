using Dapper;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Commands;

public record UpdateFuelConfigCommand(UpdateFuelConfigRequest Request)
    : IRequest<ApiResponse<FuelConfigDto>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "FuelConfiguration";
    public int? AuditEntityId => null;
}

public class UpdateFuelConfigCommandValidator : AbstractValidator<UpdateFuelConfigCommand>
{
    public UpdateFuelConfigCommandValidator()
    {
        RuleFor(x => x.Request.RefillThresholdLiters)
            .GreaterThan(0).When(x => x.Request.RefillThresholdLiters.HasValue);
        RuleFor(x => x.Request.RefillStabilitySeconds)
            .InclusiveBetween(60, 1800).When(x => x.Request.RefillStabilitySeconds.HasValue);
        RuleFor(x => x.Request.TheftDropThresholdLiters)
            .GreaterThan(0).When(x => x.Request.TheftDropThresholdLiters.HasValue);
        RuleFor(x => x.Request.SensorNoiseToleranceLiters)
            .GreaterThanOrEqualTo(0).When(x => x.Request.SensorNoiseToleranceLiters.HasValue);
        RuleFor(x => x.Request.ReadingRetentionDays)
            .InclusiveBetween(7, 365).When(x => x.Request.ReadingRetentionDays.HasValue);
        RuleFor(x => x.Request.SmoothingWindowSize)
            .InclusiveBetween(1, 10).When(x => x.Request.SmoothingWindowSize.HasValue);
    }
}

public class UpdateFuelConfigCommandHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<UpdateFuelConfigCommand, ApiResponse<FuelConfigDto>>
{
    public async Task<ApiResponse<FuelConfigDto>> Handle(UpdateFuelConfigCommand command, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var req = command.Request;

        using var connection = dbFactory.CreateConnection();

        // Upsert: insert with defaults if no config exists, then update.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM FuelConfigurations WHERE TenantId = @TenantId)
                INSERT INTO FuelConfigurations (TenantId) VALUES (@TenantId);
            """, new { TenantId = tenantId }, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE FuelConfigurations SET
                RefillThresholdLiters      = COALESCE(@RefillThresholdLiters,      RefillThresholdLiters),
                RefillStabilitySeconds     = COALESCE(@RefillStabilitySeconds,     RefillStabilitySeconds),
                TheftDropThresholdLiters    = COALESCE(@TheftDropThresholdLiters,    TheftDropThresholdLiters),
                TheftIgnitionOffOnly       = COALESCE(@TheftIgnitionOffOnly,       TheftIgnitionOffOnly),
                SensorNoiseToleranceLiters = COALESCE(@SensorNoiseToleranceLiters, SensorNoiseToleranceLiters),
                ReadingRetentionDays       = COALESCE(@ReadingRetentionDays,       ReadingRetentionDays),
                SmoothingWindowSize        = COALESCE(@SmoothingWindowSize,        SmoothingWindowSize),
                UpdatedAt                  = GETUTCDATE()
            WHERE TenantId = @TenantId
            """,
            new
            {
                TenantId = tenantId,
                req.RefillThresholdLiters,
                req.RefillStabilitySeconds,
                req.TheftDropThresholdLiters,
                req.TheftIgnitionOffOnly,
                req.SensorNoiseToleranceLiters,
                req.ReadingRetentionDays,
                req.SmoothingWindowSize
            },
            cancellationToken: ct));

        var config = await connection.QueryFirstAsync<FuelConfigDto>(new CommandDefinition(
            "SELECT * FROM FuelConfigurations WHERE TenantId = @TenantId",
            new { TenantId = tenantId },
            cancellationToken: ct));

        return ApiResponse<FuelConfigDto>.SuccessResponse(config, "Fuel configuration updated.");
    }
}
