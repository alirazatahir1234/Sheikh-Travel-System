using System.Text.Json;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Converts raw ADC voltage to calibrated fuel level in liters.
/// Two modes: linear interpolation (min/max voltage) or lookup-table interpolation (calibration JSON).
/// </summary>
public sealed class FuelCalibrationService : IFuelCalibrationService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public decimal? VoltageToLiters(
        decimal rawVoltage,
        decimal? minVoltage,
        decimal? maxVoltage,
        decimal tankCapacityLiters,
        string? calibrationJson)
    {
        if (tankCapacityLiters <= 0)
            return null;

        // ── Lookup-table interpolation (preferred when calibration points exist) ──
        var points = ParseCalibration(calibrationJson);
        if (points.Count >= 2)
            return InterpolateLookupTable(rawVoltage, points);

        // ── Linear interpolation (fallback using min/max voltage) ──
        if (minVoltage.HasValue && maxVoltage.HasValue && maxVoltage.Value > minVoltage.Value)
            return InterpolateLinear(rawVoltage, minVoltage.Value, maxVoltage.Value, tankCapacityLiters);

        return null;
    }

    public IReadOnlyList<CalibrationPoint> ParseCalibration(string? calibrationJson)
    {
        if (string.IsNullOrWhiteSpace(calibrationJson))
            return Array.Empty<CalibrationPoint>();

        try
        {
            var points = JsonSerializer.Deserialize<List<CalibrationPoint>>(calibrationJson, JsonOpts);
            if (points is null || points.Count == 0)
                return Array.Empty<CalibrationPoint>();

            // Sort by voltage ascending for binary-search interpolation.
            points.Sort((a, b) => a.Voltage.CompareTo(b.Voltage));
            return points;
        }
        catch (JsonException)
        {
            return Array.Empty<CalibrationPoint>();
        }
    }

    /// <summary>
    /// Linear interpolation: maps voltage linearly between min (empty) and max (full).
    /// Clamps result to [0, tankCapacity].
    /// </summary>
    private static decimal? InterpolateLinear(
        decimal voltage, decimal minV, decimal maxV, decimal tankCapacity)
    {
        var fraction = (voltage - minV) / (maxV - minV);
        var liters = Math.Round(fraction * tankCapacity, 2);
        return Math.Clamp(liters, 0, tankCapacity);
    }

    /// <summary>
    /// Piecewise-linear interpolation between calibration points.
    /// Clamps to the range defined by the first and last points.
    /// </summary>
    private static decimal? InterpolateLookupTable(
        decimal voltage, IReadOnlyList<CalibrationPoint> points)
    {
        // Below the lowest calibration point.
        if (voltage <= points[0].Voltage)
            return Math.Max(0, points[0].Liters);

        // Above the highest calibration point.
        if (voltage >= points[^1].Voltage)
            return points[^1].Liters;

        // Find the two points that bracket the voltage.
        for (var i = 0; i < points.Count - 1; i++)
        {
            var lo = points[i];
            var hi = points[i + 1];

            if (voltage >= lo.Voltage && voltage <= hi.Voltage)
            {
                if (hi.Voltage == lo.Voltage)
                    return lo.Liters;

                var fraction = (voltage - lo.Voltage) / (hi.Voltage - lo.Voltage);
                var liters = lo.Liters + fraction * (hi.Liters - lo.Liters);
                return Math.Round(liters, 2);
            }
        }

        return null;
    }
}
