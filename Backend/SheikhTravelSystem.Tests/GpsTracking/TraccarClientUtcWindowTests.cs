using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Traccar;
using Xunit;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Replay on a PKT API host loaded the wrong minutes of the day: a Kind=Local
/// trip time was formatted with a literal "Z". Every report window must be UTC.
/// </summary>
public class TraccarClientUtcWindowTests
{
    [Fact]
    public void Local_time_is_converted_to_utc()
    {
        var utc = new DateTime(2026, 12, 12, 7, 21, 0, DateTimeKind.Utc);
        var local = utc.ToLocalTime(); // whatever zone the test host runs in

        TraccarClient.ToTraccarUtc(local).Should().Be("2026-12-12T07%3A21%3A00Z");
    }

    [Fact]
    public void Utc_and_unspecified_pass_through_unchanged()
    {
        var utc = new DateTime(2026, 12, 12, 7, 21, 0, DateTimeKind.Utc);
        var unspecified = new DateTime(2026, 12, 12, 7, 21, 0, DateTimeKind.Unspecified);

        TraccarClient.ToTraccarUtc(utc).Should().Be("2026-12-12T07%3A21%3A00Z");
        TraccarClient.ToTraccarUtc(unspecified).Should().Be("2026-12-12T07%3A21%3A00Z");
    }
}
