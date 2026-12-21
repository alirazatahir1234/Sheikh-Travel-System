using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.Gps;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// The server cannot see the carrier's split, but it can tell the operator roughly how
/// many parts a message will burn. GSM-7 (ASCII/Latin) is 160/part; UCS-2 (anything
/// non-ASCII, e.g. Urdu) is 70/part.
/// </summary>
public class SimAlertSmsPartsTests
{
    [Fact]
    public void Null_or_empty_body_is_zero_parts()
    {
        GpsSimAlertService.EstimateSmsParts(null).Should().Be(0);
        GpsSimAlertService.EstimateSmsParts(string.Empty).Should().Be(0);
    }

    [Fact]
    public void Ascii_body_is_billed_at_160_chars_per_part()
    {
        GpsSimAlertService.EstimateSmsParts(new string('a', 1)).Should().Be(1);
        GpsSimAlertService.EstimateSmsParts(new string('a', 160)).Should().Be(1);
        GpsSimAlertService.EstimateSmsParts(new string('a', 161)).Should().Be(2);
        GpsSimAlertService.EstimateSmsParts(new string('a', 320)).Should().Be(2);
        GpsSimAlertService.EstimateSmsParts(new string('a', 321)).Should().Be(3);
    }

    [Fact]
    public void Unicode_body_is_billed_at_70_chars_per_part()
    {
        // Urdu "alert" string triggers UCS-2 encoding at the carrier.
        var urdu = new string('ن', 70);
        GpsSimAlertService.EstimateSmsParts(urdu).Should().Be(1);

        var urdu2 = new string('ن', 71);
        GpsSimAlertService.EstimateSmsParts(urdu2).Should().Be(2);

        var urdu3 = new string('ن', 140);
        GpsSimAlertService.EstimateSmsParts(urdu3).Should().Be(2);
    }
}
