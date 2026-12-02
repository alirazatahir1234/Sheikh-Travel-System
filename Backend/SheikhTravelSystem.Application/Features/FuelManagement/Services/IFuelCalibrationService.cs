using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Services;

/// <summary>
/// Converts raw ADC voltage readings to calibrated fuel level in liters.
/// </summary>
public interface IFuelCalibrationService
{
    /// <summary>
    /// Convert a raw voltage to liters using the sensor's calibration data.
    /// Returns null if the value cannot be calibrated (e.g., outside voltage range).
    /// </summary>
    decimal? VoltageToLiters(decimal rawVoltage, decimal? minVoltage, decimal? maxVoltage,
        decimal tankCapacityLiters, string? calibrationJson);

    /// <summary>
    /// Parse calibration JSON into sorted calibration points.
    /// </summary>
    IReadOnlyList<CalibrationPoint> ParseCalibration(string? calibrationJson);
}
