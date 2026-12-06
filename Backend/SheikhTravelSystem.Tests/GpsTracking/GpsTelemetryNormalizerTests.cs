using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class GpsTelemetryNormalizerTests
{
    [Fact]
    public void Acc_on_at_rest_stays_on_even_when_motion_false()
    {
        // Idle with key ON: ACC true must not be cleared by motion=false.
        var ignition = GpsTelemetryNormalizer.ResolveIgnition(
            ignition: true,
            motion: false,
            speedKmh: 0);

        Assert.True(ignition);
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(true, false, 0));
    }

    [Fact]
    public void Acc_off_stays_off()
    {
        Assert.False(GpsTelemetryNormalizer.ResolveIgnition(false, false, 0));
        Assert.False(GpsTelemetryNormalizer.ResolveIgnition(false, true, 5));
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(false, false, 0));
    }

    [Fact]
    public void Acc_omitted_with_motion_false_at_rest_is_unknown_not_off()
    {
        // Do not invent Ignition OFF when ACC wire / attribute is missing.
        var ignition = GpsTelemetryNormalizer.ResolveIgnition(
            ignition: null,
            motion: false,
            speedKmh: 0);

        Assert.Null(ignition);
    }

    [Fact]
    public void Info_packet_without_acc_at_rest_keeps_last_reported_acc()
    {
        // Jimi VG03: ACC OFF heartbeat, then an alarm-status packet with no ACC
        // at the same fix time. The stored OFF must survive (was wiped to NULL).
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(null, false, 0));
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(null, false, 5));
    }

    [Fact]
    public void Acc_omitted_without_motion_stays_unknown()
    {
        Assert.Null(GpsTelemetryNormalizer.ResolveIgnition(null, null, 0));
        Assert.Null(GpsTelemetryNormalizer.ResolveIgnition(null, true, 0));
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(null, null, 0));
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(null, true, 0));
    }

    [Fact]
    public void Acc_on_while_moving_stays_on()
    {
        Assert.True(GpsTelemetryNormalizer.ResolveIgnition(true, true, 40));
        Assert.True(GpsTelemetryNormalizer.ResolveIgnition(true, false, 40));
    }

    [Fact]
    public void Acc_omitted_while_moving_clears_stale_off()
    {
        Assert.Null(GpsTelemetryNormalizer.ResolveIgnition(null, true, 40));
        Assert.True(GpsTelemetryNormalizer.ShouldClearStickyIgnition(null, true, 40));
        Assert.True(GpsTelemetryNormalizer.ShouldClearStickyIgnition(null, null, 40));
    }

    [Fact]
    public void Acc_present_while_moving_never_clears()
    {
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(true, true, 40));
        Assert.False(GpsTelemetryNormalizer.ShouldClearStickyIgnition(false, true, 40));
    }
}
