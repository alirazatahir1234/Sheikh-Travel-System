using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.Fuel;
using Xunit;

namespace SheikhTravelSystem.Tests.FuelManagement;

public class FuelCalibrationServiceTests
{
    private readonly FuelCalibrationService _sut = new();

    // ── Linear Interpolation ────────────────────────────────────────────

    [Fact]
    public void Linear_full_tank_returns_capacity()
    {
        var result = _sut.VoltageToLiters(4.5m, 0.5m, 4.5m, 100m, null);
        result.Should().Be(100m);
    }

    [Fact]
    public void Linear_empty_tank_returns_zero()
    {
        var result = _sut.VoltageToLiters(0.5m, 0.5m, 4.5m, 100m, null);
        result.Should().Be(0m);
    }

    [Fact]
    public void Linear_midpoint_returns_half_capacity()
    {
        var result = _sut.VoltageToLiters(2.5m, 0.5m, 4.5m, 100m, null);
        result.Should().Be(50m);
    }

    [Fact]
    public void Linear_quarter_tank()
    {
        var result = _sut.VoltageToLiters(1.5m, 0.5m, 4.5m, 100m, null);
        result.Should().Be(25m);
    }

    [Fact]
    public void Linear_clamps_above_max_to_capacity()
    {
        var result = _sut.VoltageToLiters(5.0m, 0.5m, 4.5m, 100m, null);
        result.Should().Be(100m);
    }

    [Fact]
    public void Linear_clamps_below_min_to_zero()
    {
        var result = _sut.VoltageToLiters(0.1m, 0.5m, 4.5m, 100m, null);
        result.Should().Be(0m);
    }

    [Fact]
    public void Linear_returns_null_when_no_voltage_range()
    {
        var result = _sut.VoltageToLiters(2.5m, null, null, 100m, null);
        result.Should().BeNull();
    }

    [Fact]
    public void Linear_returns_null_when_tank_capacity_zero()
    {
        var result = _sut.VoltageToLiters(2.5m, 0.5m, 4.5m, 0m, null);
        result.Should().BeNull();
    }

    // ── Lookup Table Interpolation ──────────────────────────────────────

    private const string FivePointCalibration = """
        [
            {"voltage": 0.5, "liters": 0},
            {"voltage": 1.5, "liters": 20},
            {"voltage": 2.5, "liters": 45},
            {"voltage": 3.5, "liters": 75},
            {"voltage": 4.5, "liters": 100}
        ]
        """;

    [Fact]
    public void Lookup_exact_point_returns_exact_value()
    {
        var result = _sut.VoltageToLiters(2.5m, null, null, 100m, FivePointCalibration);
        result.Should().Be(45m);
    }

    [Fact]
    public void Lookup_interpolates_between_points()
    {
        // Between (1.5, 20) and (2.5, 45) at voltage 2.0
        // Expected: 20 + (2.0-1.5)/(2.5-1.5) * (45-20) = 20 + 0.5 * 25 = 32.5
        var result = _sut.VoltageToLiters(2.0m, null, null, 100m, FivePointCalibration);
        result.Should().Be(32.5m);
    }

    [Fact]
    public void Lookup_below_min_returns_first_liters()
    {
        var result = _sut.VoltageToLiters(0.1m, null, null, 100m, FivePointCalibration);
        result.Should().Be(0m);
    }

    [Fact]
    public void Lookup_above_max_returns_last_liters()
    {
        var result = _sut.VoltageToLiters(5.0m, null, null, 100m, FivePointCalibration);
        result.Should().Be(100m);
    }

    [Fact]
    public void Lookup_takes_precedence_over_linear()
    {
        // Even with min/max voltage provided, lookup table should be used when it has ≥2 points.
        var result = _sut.VoltageToLiters(2.0m, 0.5m, 4.5m, 100m, FivePointCalibration);
        result.Should().Be(32.5m); // Lookup result, not linear (37.5)
    }

    [Fact]
    public void Lookup_handles_unsorted_json()
    {
        const string unsorted = """
            [{"voltage": 4.5, "liters": 100}, {"voltage": 0.5, "liters": 0}, {"voltage": 2.5, "liters": 50}]
            """;
        var result = _sut.VoltageToLiters(1.5m, null, null, 100m, unsorted);
        // Should sort: (0.5,0), (2.5,50), (4.5,100). At 1.5: 0 + (1.5-0.5)/(2.5-0.5)*50 = 25
        result.Should().Be(25m);
    }

    [Fact]
    public void Lookup_returns_null_for_invalid_json()
    {
        var result = _sut.VoltageToLiters(2.5m, null, null, 100m, "not json");
        result.Should().BeNull();
    }

    [Fact]
    public void Lookup_returns_null_for_empty_array()
    {
        var result = _sut.VoltageToLiters(2.5m, null, null, 100m, "[]");
        result.Should().BeNull();
    }

    [Fact]
    public void Lookup_single_point_falls_back_to_linear()
    {
        // Only 1 point: not enough for lookup; falls back to linear if min/max provided
        const string onePoint = """[{"voltage": 2.5, "liters": 50}]""";
        var result = _sut.VoltageToLiters(2.5m, 0.5m, 4.5m, 100m, onePoint);
        result.Should().Be(50m); // Linear: (2.5-0.5)/(4.5-0.5)*100 = 50
    }

    // ── ParseCalibration ────────────────────────────────────────────────

    [Fact]
    public void ParseCalibration_returns_sorted_points()
    {
        var points = _sut.ParseCalibration(FivePointCalibration);
        points.Should().HaveCount(5);
        points[0].Voltage.Should().Be(0.5m);
        points[4].Voltage.Should().Be(4.5m);
    }

    [Fact]
    public void ParseCalibration_returns_empty_for_null()
    {
        _sut.ParseCalibration(null).Should().BeEmpty();
    }

    // ── Real-world scenario: cylindrical tank (non-linear) ──────────────

    [Fact]
    public void Cylindrical_tank_non_linear_calibration()
    {
        // Cylindrical tank: volume is non-linear with depth
        const string cylindrical = """
            [
                {"voltage": 0.3, "liters": 0},
                {"voltage": 1.0, "liters": 8},
                {"voltage": 2.0, "liters": 25},
                {"voltage": 3.0, "liters": 50},
                {"voltage": 4.0, "liters": 75},
                {"voltage": 4.5, "liters": 92},
                {"voltage": 4.8, "liters": 100}
            ]
            """;
        // At 1.5V: between (1.0, 8) and (2.0, 25) → 8 + 0.5 * 17 = 16.5
        var result = _sut.VoltageToLiters(1.5m, null, null, 100m, cylindrical);
        result.Should().Be(16.5m);

        // At 4.6V: between (4.5, 92) and (4.8, 100) → 92 + (0.1/0.3) * 8 = 94.67
        result = _sut.VoltageToLiters(4.6m, null, null, 100m, cylindrical);
        result.Should().BeApproximately(94.67m, 0.01m);
    }
}
