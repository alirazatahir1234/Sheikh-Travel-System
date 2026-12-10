using FluentAssertions;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianAnomalyDetectorTests
{
    private readonly GuardianAnomalyDetector _detector = new();

    [Fact]
    public void EvaluateTelemetry_NormalCityDrive_ReturnsNoAnomaly()
    {
        var t0 = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
        var result = _detector.EvaluateTelemetry(new GpsAnomalyCheckRequest(
            VehicleId: 1,
            PreviousLatitude: 31.5204,
            PreviousLongitude: 74.3587,
            PreviousTimestampUtc: t0,
            CurrentLatitude: 31.5404,
            CurrentLongitude: 74.3587,
            CurrentTimestampUtc: t0.AddMinutes(5)));

        result.IsAnomaly.Should().BeFalse();
        result.AnomalyType.Should().Be("Normal");
    }

    [Fact]
    public void EvaluateTelemetry_TeleportJump_FlagsSpoofingAnomaly()
    {
        var t0 = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
        // Lahore -> Islamabad (~270 km) in 2 minutes
        var result = _detector.EvaluateTelemetry(new GpsAnomalyCheckRequest(
            VehicleId: 1,
            PreviousLatitude: 31.5204,
            PreviousLongitude: 74.3587,
            PreviousTimestampUtc: t0,
            CurrentLatitude: 33.6844,
            CurrentLongitude: 73.0479,
            CurrentTimestampUtc: t0.AddMinutes(2)));

        result.IsAnomaly.Should().BeTrue();
        result.AnomalyType.Should().Be("TeleportJump");
        result.RiskScore.Should().BeGreaterThanOrEqualTo(80);
    }

    [Fact]
    public void EvaluateTelemetry_ProlongedInvalidGps_FlagsSignalLoss()
    {
        var t0 = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
        var result = _detector.EvaluateTelemetry(new GpsAnomalyCheckRequest(
            VehicleId: 1,
            PreviousLatitude: 31.5204,
            PreviousLongitude: 74.3587,
            PreviousTimestampUtc: t0,
            CurrentLatitude: 31.5204,
            CurrentLongitude: 74.3587,
            CurrentTimestampUtc: t0.AddMinutes(15),
            IsGpsValid: false));

        result.IsAnomaly.Should().BeTrue();
        result.AnomalyType.Should().Be("ProlongedSignalLoss");
    }

    [Theory]
    [InlineData(false, 80, 20, false, "PowerLoss")]
    [InlineData(true, 80, 20, true, "PowerLoss")]
    [InlineData(null, 10, 15, false, "PowerLoss")]
    [InlineData(true, 90, 1, false, "CellularLoss")]
    [InlineData(true, 90, 20, false, "Normal")]
    public void ClassifyDisconnect_DistinguishesPowerLossFromCellularLoss(
        bool? extPower, int? battery, int? gsm, bool recentPowerCut, string expected)
    {
        _detector.ClassifyDisconnect(extPower, battery, gsm, recentPowerCut).Should().Be(expected);
    }
}
