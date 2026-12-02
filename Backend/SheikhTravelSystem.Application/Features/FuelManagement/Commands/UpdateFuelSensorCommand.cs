using Dapper;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Commands;

public record UpdateFuelSensorCommand(int Id, UpdateFuelSensorRequest Request)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "FuelSensor";
    public int? AuditEntityId => Id;
}

public class UpdateFuelSensorCommandValidator : AbstractValidator<UpdateFuelSensorCommand>
{
    public UpdateFuelSensorCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Request.TankCapacityLiters)
            .GreaterThan(0).When(x => x.Request.TankCapacityLiters.HasValue);
        RuleFor(x => x.Request.MinVoltage)
            .GreaterThanOrEqualTo(0).When(x => x.Request.MinVoltage.HasValue);
    }
}

public class UpdateFuelSensorCommandHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<UpdateFuelSensorCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateFuelSensorCommand command, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var req = command.Request;

        using var connection = dbFactory.CreateConnection();

        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM FuelSensors WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { command.Id, TenantId = tenantId },
            cancellationToken: ct));

        if (exists == 0)
            return ApiResponse<bool>.FailResponse("Fuel sensor not found.");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE FuelSensors SET
                SensorType        = COALESCE(@SensorType,        SensorType),
                SensorModel       = COALESCE(@SensorModel,       SensorModel),
                TankCapacityLiters= COALESCE(@TankCapacityLiters,TankCapacityLiters),
                CalibrationJson   = COALESCE(@CalibrationJson,   CalibrationJson),
                MinVoltage        = COALESCE(@MinVoltage,        MinVoltage),
                MaxVoltage        = COALESCE(@MaxVoltage,        MaxVoltage),
                IsActive          = COALESCE(@IsActive,          IsActive),
                InstalledAt       = COALESCE(@InstalledAt,       InstalledAt),
                UpdatedAt         = GETUTCDATE()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """,
            new
            {
                command.Id,
                TenantId = tenantId,
                SensorType = req.SensorType?.ToString(),
                req.SensorModel,
                req.TankCapacityLiters,
                req.CalibrationJson,
                req.MinVoltage,
                req.MaxVoltage,
                req.IsActive,
                req.InstalledAt
            },
            cancellationToken: ct));

        // Sync TankCapacityLiters on the vehicle if changed.
        if (req.TankCapacityLiters.HasValue)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE v SET TankCapacityLiters = @TankCapacity, UpdatedAt = GETUTCDATE()
                FROM Vehicles v
                INNER JOIN FuelSensors fs ON fs.VehicleId = v.Id
                WHERE fs.Id = @SensorId AND v.TenantId = @TenantId
                """,
                new { TankCapacity = req.TankCapacityLiters.Value, SensorId = command.Id, TenantId = tenantId },
                cancellationToken: ct));
        }

        return ApiResponse<bool>.SuccessResponse(true, "Fuel sensor updated successfully.");
    }
}
