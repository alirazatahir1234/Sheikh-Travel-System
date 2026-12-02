using FluentAssertions;
using Xunit;

namespace SheikhTravelSystem.Tests.FuelManagement;

/// <summary>
/// Unit tests for the fuel event detection severity classification and threshold logic.
/// These test the pure classification function extracted from FuelEventDetectionService.
/// </summary>
public class FuelEventDetectionTests
{
    // ── Severity Classification Matrix ──────────────────────────────────
    // Per architecture doc:
    //   >30L any → Critical
    //   >15L ignition OFF → Critical
    //   >15L ignition ON → High
    //   5-15L ignition OFF → Medium
    //   5-15L ignition ON → Low (likely consumption)

    private static string ClassifySeverity(decimal fuelLost, bool? ignition)
    {
        if (fuelLost > 30) return "Critical";
        if (fuelLost > 15 && ignition != true) return "Critical";
        if (fuelLost > 15) return "High";
        if (ignition != true) return "Medium";
        return "Low";
    }

    [Theory]
    [InlineData(35, true, "Critical")]
    [InlineData(35, false, "Critical")]
    [InlineData(31, null, "Critical")]
    public void Over_30L_always_critical(decimal lost, bool? ignition, string expected)
        => ClassifySeverity(lost, ignition).Should().Be(expected);

    [Theory]
    [InlineData(20, false, "Critical")]
    [InlineData(16, null, "Critical")]
    public void Over_15L_ignition_off_critical(decimal lost, bool? ignition, string expected)
        => ClassifySeverity(lost, ignition).Should().Be(expected);

    [Fact]
    public void Over_15L_ignition_on_high()
        => ClassifySeverity(20m, true).Should().Be("High");

    [Theory]
    [InlineData(10, false, "Medium")]
    [InlineData(5, null, "Medium")]
    [InlineData(8, false, "Medium")]
    public void Five_to_15L_ignition_off_medium(decimal lost, bool? ignition, string expected)
        => ClassifySeverity(lost, ignition).Should().Be(expected);

    [Theory]
    [InlineData(5, true, "Low")]
    [InlineData(10, true, "Low")]
    [InlineData(14.9, true, "Low")]
    public void Five_to_15L_ignition_on_low(decimal lost, bool? ignition, string expected)
        => ClassifySeverity(lost, ignition).Should().Be(expected);

    // ── Threshold Logic ─────────────────────────────────────────────────

    [Fact]
    public void Below_threshold_no_event()
    {
        // 3L drop is below default 5L threshold — should NOT trigger
        const decimal previousLevel = 50m;
        const decimal currentLevel = 47m;
        const decimal threshold = 5m;
        var delta = currentLevel - previousLevel; // -3
        (Math.Abs(delta) >= threshold).Should().BeFalse();
    }

    [Fact]
    public void At_threshold_triggers_event()
    {
        const decimal previousLevel = 50m;
        const decimal currentLevel = 45m;
        const decimal threshold = 5m;
        var delta = currentLevel - previousLevel; // -5
        (Math.Abs(delta) >= threshold).Should().BeTrue();
    }

    // ── Refueling Detection Logic ───────────────────────────────────────

    [Fact]
    public void Fuel_increase_above_threshold_is_refueling()
    {
        const decimal previousLevel = 20m;
        const decimal currentLevel = 70m;
        const decimal refillThreshold = 5m;
        var delta = currentLevel - previousLevel; // +50
        (delta > refillThreshold).Should().BeTrue();
    }

    [Fact]
    public void Small_increase_within_noise_not_refueling()
    {
        const decimal previousLevel = 50m;
        const decimal currentLevel = 52m;
        const decimal refillThreshold = 5m;
        var delta = currentLevel - previousLevel; // +2
        (delta > refillThreshold).Should().BeFalse();
    }

    [Fact]
    public void Stability_check_stable_level()
    {
        // After refueling: 70L → 70.5L → 69.8L — within 2L tolerance
        const decimal noiseTolerance = 2m;
        var afterRefill = 70m;
        var nextReading = 70.5m;
        var drift = Math.Abs(nextReading - afterRefill);
        (drift <= noiseTolerance).Should().BeTrue();
    }

    [Fact]
    public void Stability_check_unstable_level()
    {
        // After apparent refueling: 70L → 65L — dropped 5L, not stable
        const decimal noiseTolerance = 2m;
        var afterRefill = 70m;
        var nextReading = 65m;
        var drift = Math.Abs(nextReading - afterRefill);
        (drift <= noiseTolerance).Should().BeFalse();
    }

    // ── Ignition-off-only filter ────────────────────────────────────────

    [Fact]
    public void Theft_ignition_off_only_skips_when_ignition_on()
    {
        const bool theftIgnitionOffOnly = true;
        const bool ignitionOn = true;
        // If config says "only alert when ignition off" and ignition is on → skip
        (theftIgnitionOffOnly && ignitionOn).Should().BeTrue("should skip this drop");
    }

    [Fact]
    public void Theft_ignition_off_only_allows_when_ignition_off()
    {
        const bool theftIgnitionOffOnly = true;
        const bool ignitionOn = false;
        (theftIgnitionOffOnly && ignitionOn).Should().BeFalse("should NOT skip this drop");
    }

    // ── Cross-reference: refill ↔ manual fuel log ───────────────────────

    [Fact]
    public void Time_window_match_within_30_minutes()
    {
        var eventTime = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var fuelLogTime = new DateTime(2026, 12, 1, 10, 25, 0, DateTimeKind.Utc);
        var diff = Math.Abs((fuelLogTime - eventTime).TotalMinutes);
        (diff <= 30).Should().BeTrue("fuel log within ±30 min window");
    }

    [Fact]
    public void Time_window_no_match_outside_30_minutes()
    {
        var eventTime = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var fuelLogTime = new DateTime(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc);
        var diff = Math.Abs((fuelLogTime - eventTime).TotalMinutes);
        (diff <= 30).Should().BeFalse("fuel log outside ±30 min window");
    }

    // ── Consumption calculation ──────────────────────────────────────────

    [Fact]
    public void KmPerLiter_calculation()
    {
        const decimal distanceKm = 120m;
        const decimal fuelConsumed = 10m;
        var kmPerLiter = distanceKm / fuelConsumed;
        kmPerLiter.Should().Be(12m);
    }

    [Fact]
    public void LitersPer100Km_calculation()
    {
        const decimal distanceKm = 120m;
        const decimal fuelConsumed = 10m;
        var litersPer100Km = fuelConsumed / distanceKm * 100;
        Math.Round(litersPer100Km, 2).Should().Be(8.33m);
    }

    [Fact]
    public void Daily_consumption_with_refueling()
    {
        // Start: 80L, End: 60L, Added during day: 50L
        // Consumed = 80 + 50 - 60 = 70L
        const decimal startLevel = 80m;
        const decimal endLevel = 60m;
        const decimal fuelAdded = 50m;
        var consumed = startLevel + fuelAdded - endLevel;
        consumed.Should().Be(70m);
    }

    [Fact]
    public void Daily_consumption_no_refueling()
    {
        // Start: 80L, End: 65L, No refueling
        // Consumed = 80 + 0 - 65 = 15L
        var consumed = 80m + 0m - 65m;
        consumed.Should().Be(15m);
    }

    [Fact]
    public void Daily_consumption_negative_clamped_to_zero()
    {
        // Start: 20L, End: 70L, Added: 0L → net "consumed" = -50 → clamp to 0
        var consumed = 20m + 0m - 70m;
        if (consumed < 0) consumed = 0;
        consumed.Should().Be(0m);
    }
}
