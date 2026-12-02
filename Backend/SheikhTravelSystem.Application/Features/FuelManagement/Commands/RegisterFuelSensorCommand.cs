using Dapper;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Commands;

public record RegisterFuelSensorCommand(RegisterFuelSensorRequest Request)
    : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "FuelSensor";
    public int? AuditEntityId => null;
}

public class RegisterFuelSensorCommandValidator : AbstractValidator<RegisterFuelSensorCommand>
{
    public RegisterFuelSensorCommandValidator()
    {
        RuleFor(x => x.Request.VehicleId).GreaterThan(0);
        RuleFor(x => x.Request.TankCapacityLiters).GreaterThan(0).LessThanOrEqualTo(10000);
        RuleFor(x => x.Request.SensorType).IsInEnum();
        RuleFor(x => x.Request.MinVoltage)
            .GreaterThanOrEqualTo(0).When(x => x.Request.MinVoltage.HasValue);
        RuleFor(x => x.Request.MaxVoltage)
            .GreaterThan(x => x.Request.MinVoltage ?? 0).When(x => x.Request.MaxVoltage.HasValue);
    }
}

public class RegisterFuelSensorCommandHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext) : IRequestHandler<RegisterFuelSensorCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(RegisterFuelSensorCommand command, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var req = command.Request;

        using var connection = dbFactory.CreateConnection();

        // Verify vehicle belongs to this tenant.
        var vehicleExists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0",
            new { req.VehicleId, TenantId = tenantId },
            cancellationToken: ct));

        if (vehicleExists == 0)
            return ApiResponse<int>.FailResponse("Vehicle not found or does not belong to this tenant.");

        // Deactivate any existing active sensor on the same vehicle.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE FuelSensors SET IsActive = 0, UpdatedAt = GETUTCDATE()
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsActive = 1 AND IsDeleted = 0
            """, new { req.VehicleId, TenantId = tenantId }, cancellationToken: ct));

        // Insert the new sensor.
        var sensorId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO FuelSensors
                (TenantId, VehicleId, SensorType, SensorModel, TankCapacityLiters,
                 CalibrationJson, MinVoltage, MaxVoltage, IsActive, InstalledAt, CreatedAt)
            VALUES
                (@TenantId, @VehicleId, @SensorType, @SensorModel, @TankCapacityLiters,
                 @CalibrationJson, @MinVoltage, @MaxVoltage, 1, @InstalledAt, GETUTCDATE());
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """,
            new
            {
                TenantId = tenantId,
                req.VehicleId,
                SensorType = req.SensorType.ToString(),
                req.SensorModel,
                req.TankCapacityLiters,
                req.CalibrationJson,
                req.MinVoltage,
                req.MaxVoltage,
                InstalledAt = req.InstalledAt ?? DateTime.UtcNow
            },
            cancellationToken: ct));

        // Update the vehicle's FuelSensorId and TankCapacityLiters.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Vehicles SET FuelSensorId = @SensorId, TankCapacityLiters = @TankCapacity, UpdatedAt = GETUTCDATE()
            WHERE Id = @VehicleId AND TenantId = @TenantId
            """,
            new { SensorId = sensorId, TankCapacity = req.TankCapacityLiters, req.VehicleId, TenantId = tenantId },
            cancellationToken: ct));

        return ApiResponse<int>.SuccessResponse(sensorId, "Fuel sensor registered successfully.");
    }
}
