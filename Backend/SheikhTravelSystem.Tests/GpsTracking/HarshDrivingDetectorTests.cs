using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using Xunit;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class HarshDrivingDetectorTests
{
    private static readonly DateTime T0 = new(2026, 12, 11, 7, 3, 0, DateTimeKind.Utc);

    private static TripReplayPositionDto P(double sec, decimal speed, double? heading = 0) =>
        new(T0.AddSeconds(sec), 32.26, 74.66, speed, heading, true, null, null, null, null);

    [Fact]
    public void Flags_braking_over_threshold_on_close_fixes()
    {
        var events = HarshDrivingDetector.Detect([P(0, 50), P(2, 22)]);

        events.Should().ContainSingle()
            .Which.Type.Should().Be(HarshDrivingDetector.HarshBraking);
    }

    [Fact]
    public void Flags_acceleration()
    {
        var events = HarshDrivingDetector.Detect([P(0, 10), P(2, 34)]);

        events.Should().ContainSingle()
            .Which.Type.Should().Be(HarshDrivingDetector.HarshAcceleration);
    }

    [Fact]
    public void Flags_sharp_cornering_at_speed()
    {
        var events = HarshDrivingDetector.Detect([P(0, 40, 0), P(2, 40, 80)]);

        events.Should().ContainSingle()
            .Which.Type.Should().Be(HarshDrivingDetector.HarshCornering);
    }

    [Fact]
    public void Ignores_wide_report_intervals()
    {
        // 50 → 0 over 30 s is ordinary braking, and the gap is too wide to judge.
        HarshDrivingDetector.Detect([P(0, 50), P(30, 0)]).Should().BeEmpty();
    }

    [Fact]
    public void Ignores_gentle_changes()
    {
        HarshDrivingDetector.Detect([P(0, 40), P(2, 30), P(4, 22)]).Should().BeEmpty();
    }

    [Fact]
    public void Does_not_duplicate_a_tracker_reported_alarm()
    {
        var tracker = new TripEventDto(T0.AddSeconds(3), "alarm", 32.26, 74.66, null, 20m, Label: "Harsh braking");

        HarshDrivingDetector.Detect([P(0, 50), P(2, 22)], [tracker]).Should().BeEmpty();
    }

    [Fact]
    public void One_event_per_brake_spanning_several_fixes()
    {
        var events = HarshDrivingDetector.Detect([P(0, 70), P(2, 45), P(4, 20)]);

        events.Should().ContainSingle();
    }
}
