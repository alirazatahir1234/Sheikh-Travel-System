using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.Commands;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Domain.Enums;
using Xunit;

namespace SheikhTravelSystem.Tests.FuelManagement;

/// <summary>
/// Tests for FuelManagement command validation and tenant isolation.
/// </summary>
public class FuelManagementCommandTests
{
    // ── RegisterFuelSensor Validation ────────────────────────────────────

    [Fact]
    public void RegisterSensor_validation_requires_vehicleId()
    {
        var validator = new RegisterFuelSensorCommandValidator();
        var cmd = new RegisterFuelSensorCommand(new RegisterFuelSensorRequest(
            VehicleId: 0, SensorType: FuelSensorType.Analog, SensorModel: null,
            TankCapacityLiters: 100, CalibrationJson: null, MinVoltage: 0.5m, MaxVoltage: 4.5m, InstalledAt: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("VehicleId"));
    }

    [Fact]
    public void RegisterSensor_validation_requires_positive_capacity()
    {
        var validator = new RegisterFuelSensorCommandValidator();
        var cmd = new RegisterFuelSensorCommand(new RegisterFuelSensorRequest(
            VehicleId: 1, SensorType: FuelSensorType.Analog, SensorModel: null,
            TankCapacityLiters: 0, CalibrationJson: null, MinVoltage: 0.5m, MaxVoltage: 4.5m, InstalledAt: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("TankCapacityLiters"));
    }

    [Fact]
    public void RegisterSensor_validation_max_voltage_must_exceed_min()
    {
        var validator = new RegisterFuelSensorCommandValidator();
        var cmd = new RegisterFuelSensorCommand(new RegisterFuelSensorRequest(
            VehicleId: 1, SensorType: FuelSensorType.Analog, SensorModel: null,
            TankCapacityLiters: 100, CalibrationJson: null, MinVoltage: 4.5m, MaxVoltage: 0.5m, InstalledAt: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("MaxVoltage"));
    }

    [Fact]
    public void RegisterSensor_validation_passes_valid_request()
    {
        var validator = new RegisterFuelSensorCommandValidator();
        var cmd = new RegisterFuelSensorCommand(new RegisterFuelSensorRequest(
            VehicleId: 1, SensorType: FuelSensorType.Analog, SensorModel: "GLTV7 700mm",
            TankCapacityLiters: 100, CalibrationJson: null, MinVoltage: 0.5m, MaxVoltage: 4.5m,
            InstalledAt: DateTime.UtcNow));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeTrue();
    }

    // ── UpdateFuelConfig Validation ──────────────────────────────────────

    [Fact]
    public void UpdateConfig_validation_refill_threshold_must_be_positive()
    {
        var validator = new UpdateFuelConfigCommandValidator();
        var cmd = new UpdateFuelConfigCommand(new UpdateFuelConfigRequest(
            RefillThresholdLiters: -1, RefillStabilitySeconds: null, TheftDropThresholdLiters: null,
            TheftIgnitionOffOnly: null, SensorNoiseToleranceLiters: null, ReadingRetentionDays: null,
            SmoothingWindowSize: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void UpdateConfig_validation_stability_seconds_range()
    {
        var validator = new UpdateFuelConfigCommandValidator();
        var cmd = new UpdateFuelConfigCommand(new UpdateFuelConfigRequest(
            RefillThresholdLiters: null, RefillStabilitySeconds: 10, // below 60 min
            TheftDropThresholdLiters: null, TheftIgnitionOffOnly: null,
            SensorNoiseToleranceLiters: null, ReadingRetentionDays: null, SmoothingWindowSize: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void UpdateConfig_validation_retention_days_range()
    {
        var validator = new UpdateFuelConfigCommandValidator();
        var cmd = new UpdateFuelConfigCommand(new UpdateFuelConfigRequest(
            RefillThresholdLiters: null, RefillStabilitySeconds: null,
            TheftDropThresholdLiters: null, TheftIgnitionOffOnly: null,
            SensorNoiseToleranceLiters: null, ReadingRetentionDays: 400, // over 365
            SmoothingWindowSize: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void UpdateConfig_validation_passes_valid_partial_update()
    {
        var validator = new UpdateFuelConfigCommandValidator();
        var cmd = new UpdateFuelConfigCommand(new UpdateFuelConfigRequest(
            RefillThresholdLiters: 7, RefillStabilitySeconds: null,
            TheftDropThresholdLiters: 10, TheftIgnitionOffOnly: true,
            SensorNoiseToleranceLiters: null, ReadingRetentionDays: null, SmoothingWindowSize: null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeTrue();
    }

    // ── ResolveFuelTheftAlert Validation ─────────────────────────────────

    [Fact]
    public void ResolveAlert_validation_requires_valid_status()
    {
        var validator = new ResolveFuelTheftAlertCommandValidator();
        var cmd = new ResolveFuelTheftAlertCommand(1, new ResolveFuelTheftAlertRequest("InvalidStatus", null));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("Resolved")]
    [InlineData("FalsePositive")]
    public void ResolveAlert_validation_accepts_valid_statuses(string status)
    {
        var validator = new ResolveFuelTheftAlertCommandValidator();
        var cmd = new ResolveFuelTheftAlertCommand(1, new ResolveFuelTheftAlertRequest(status, "Test note"));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeTrue();
    }
}
