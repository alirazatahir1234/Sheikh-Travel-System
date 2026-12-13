using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Pins down the quiet-hours window arithmetic. Same-day and wraparound both have to
/// work because 22:00 → 06:00 is the common "no SMS at night" case.
/// </summary>
public class ResolvedNotificationPreferenceTests
{
    [Fact]
    public void SystemDefault_has_everything_on_and_no_quiet_hours()
    {
        var d = ResolvedNotificationPreference.SystemDefault;

        d.SmsEnabled.Should().BeTrue();
        d.PushEnabled.Should().BeTrue();
        d.WebEnabled.Should().BeTrue();
        d.QuietHoursStartHour.Should().BeNull();
        d.QuietHoursEndHour.Should().BeNull();
        d.CriticalOverride.Should().BeTrue();
        d.IsInQuietHours(0).Should().BeFalse();
        d.IsInQuietHours(12).Should().BeFalse();
        d.IsInQuietHours(23).Should().BeFalse();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(9, null)]
    [InlineData(null, 17)]
    public void IsInQuietHours_false_when_bounds_not_fully_set(int? start, int? end)
    {
        var p = WithQuiet(start, end);
        for (var h = 0; h < 24; h++)
            p.IsInQuietHours(h).Should().BeFalse($"hour {h} must not be quiet");
    }

    [Fact]
    public void IsInQuietHours_same_day_window_9_to_17()
    {
        var p = WithQuiet(9, 17);
        // In: 9..16, Out: 0..8, 17..23
        for (var h = 0; h < 24; h++)
            p.IsInQuietHours(h).Should().Be(h is >= 9 and < 17, $"hour {h}");
    }

    [Fact]
    public void IsInQuietHours_wraparound_window_22_to_6()
    {
        var p = WithQuiet(22, 6);
        // In: 22, 23, 0..5. Out: 6..21.
        for (var h = 0; h < 24; h++)
            p.IsInQuietHours(h).Should().Be(h >= 22 || h < 6, $"hour {h}");
    }

    [Fact]
    public void IsInQuietHours_start_equals_end_is_treated_as_disabled_not_24h()
    {
        var p = WithQuiet(10, 10);
        for (var h = 0; h < 24; h++)
            p.IsInQuietHours(h).Should().BeFalse($"hour {h} — degenerate range must not silence 24h");
    }

    private static ResolvedNotificationPreference WithQuiet(int? start, int? end) =>
        new(true, true, true, start, end, true);
}
