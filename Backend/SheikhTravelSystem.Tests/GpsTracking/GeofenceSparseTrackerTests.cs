using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Trackers that report once a minute (or less often) must still produce Enter and Exit. Real case, 4 Dec 2026:
/// a vehicle drove through a 500 m zone with one fix 175 m inside (08:14:27) and its next fix 17 minutes later,
/// 13 km away. The old two-sample rule never committed the entry, so no alert was ever raised.
/// </summary>
public class GeofenceSparseTrackerTests
{
    private static readonly DateTime T0 = new(2026, 12, 4, 8, 6, 27, DateTimeKind.Utc);

    [Fact]
    public void Drive_through_with_a_single_fix_inside_raises_enter_then_exit()
    {
        var outside = new GeofenceZoneState(false, T0, LastEvaluatedUtc: T0);

        var enter = GeofenceStateEvaluator.Evaluate(outside, true, 175, T0.AddMinutes(8));
        enter.Transition.Should().Be(GeofenceTransition.Enter);

        var exit = GeofenceStateEvaluator.Evaluate(enter.State, false, 13_000, T0.AddMinutes(25));
        exit.Transition.Should().Be(GeofenceTransition.Exit);
    }

    [Fact]
    public void Fast_reporters_still_need_a_confirming_fix()
    {
        var outside = new GeofenceZoneState(false, T0, LastEvaluatedUtc: T0);

        var first = GeofenceStateEvaluator.Evaluate(outside, true, 100, T0.AddSeconds(5));
        first.Transition.Should().Be(GeofenceTransition.None, "a 5-second stream waits for one more fix");

        var second = GeofenceStateEvaluator.Evaluate(first.State, true, 100, T0.AddSeconds(10));
        second.Transition.Should().Be(GeofenceTransition.Enter);
        second.State.SinceUtc.Should().Be(T0.AddSeconds(5));
    }

    [Fact]
    public void A_single_fast_outlier_is_still_ignored()
    {
        var inside = new GeofenceZoneState(true, T0, LastEvaluatedUtc: T0);
        var spike = GeofenceStateEvaluator.Evaluate(inside, false, 300, T0.AddSeconds(5));
        var back = GeofenceStateEvaluator.Evaluate(spike.State, true, 300, T0.AddSeconds(10));

        spike.Transition.Should().Be(GeofenceTransition.None);
        back.Transition.Should().Be(GeofenceTransition.None);
        back.State.IsInside.Should().BeTrue();
    }

    [Fact]
    public void Old_or_repeated_fixes_change_nothing()
    {
        var outside = new GeofenceZoneState(false, T0, LastEvaluatedUtc: T0.AddMinutes(10));

        var late = GeofenceStateEvaluator.Evaluate(outside, true, 500, T0.AddMinutes(5));
        late.IsStale.Should().BeTrue();
        late.StateChanged.Should().BeFalse();
        late.Transition.Should().Be(GeofenceTransition.None);

        var repeated = GeofenceStateEvaluator.Evaluate(outside, true, 500, T0.AddMinutes(10));
        repeated.IsStale.Should().BeTrue();
    }

    [Fact]
    public void Committed_state_remembers_when_it_was_evaluated()
    {
        var outside = new GeofenceZoneState(false, T0, LastEvaluatedUtc: T0);
        var enter = GeofenceStateEvaluator.Evaluate(outside, true, 200, T0.AddMinutes(2));
        enter.State.LastEvaluatedUtc.Should().Be(T0.AddMinutes(2));
    }

    [Theory]
    [InlineData(25, "circle", 20, 0, 5)]        // 20 m circle: band shrinks to a quarter of the radius
    [InlineData(25, "circle", 500, 0, 25)]      // big circle keeps the configured band
    [InlineData(25, "corridor", 0, 30, 3.75)]   // 30 m corridor: quarter of the 15 m half-width
    [InlineData(25, "polygon", 0, 0, 25)]
    [InlineData(-5, "circle", 100, 0, 0)]
    public void Effective_buffer_never_swallows_a_small_zone(
        double buffer, string areaType, double radius, double corridor, double expected)
        => GeofenceStateEvaluator.EffectiveBufferMeters(buffer, areaType, radius, corridor).Should().Be(expected);

    [Fact]
    public void A_20_m_circle_can_be_entered_now()
    {
        var buffer = GeofenceStateEvaluator.EffectiveBufferMeters(25, "circle", 20, 0);
        var outside = new GeofenceZoneState(false, T0, LastEvaluatedUtc: T0);
        // 10 m inside a 20 m circle: inside the old 25 m band, outside the effective 5 m band.
        GeofenceStateEvaluator.Evaluate(outside, true, 10, T0.AddMinutes(1), buffer)
            .Transition.Should().Be(GeofenceTransition.Enter);
    }
}
