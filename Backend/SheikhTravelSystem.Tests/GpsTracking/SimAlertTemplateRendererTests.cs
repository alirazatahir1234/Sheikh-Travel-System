using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Pins the template-placeholder contract: <c>{{var}}</c> only. Every seed template
/// (SMS and voice) and every tenant-supplied template goes through
/// <see cref="SimAlertEventCatalog.RenderTemplate"/>, which recognises the
/// double-brace form. Single-brace tokens (<c>{var}</c>) are left intact so an
/// accidental typo surfaces in the live SMS instead of being silently blanked.
/// </summary>
public class SimAlertTemplateRendererTests
{
    private static readonly Dictionary<string, string> Vars = new(StringComparer.Ordinal)
    {
        ["plateNumber"] = "BWY-217",
        ["vehicleName"] = "Hino 300",
        ["geofenceName"] = "Lahore Yard",
    };

    [Fact]
    public void Double_brace_placeholder_is_replaced()
    {
        SimAlertEventCatalog.RenderTemplate(
            "Vehicle {{plateNumber}} left {{geofenceName}}.", Vars)
            .Should().Be("Vehicle BWY-217 left Lahore Yard.");
    }

    [Fact]
    public void Single_brace_placeholder_is_not_replaced()
    {
        // So an operator who typed {plateNumber} instead of {{plateNumber}} sees the
        // mistake in the preview rather than getting a silent blank at send time.
        SimAlertEventCatalog.RenderTemplate("Vehicle {plateNumber} moved.", Vars)
            .Should().Be("Vehicle {plateNumber} moved.");
    }

    [Fact]
    public void Unknown_placeholder_resolves_to_empty_string()
    {
        SimAlertEventCatalog.RenderTemplate("Hello {{missing}}!", Vars)
            .Should().Be("Hello !");
    }

    [Fact]
    public void Empty_template_returns_empty_string()
    {
        SimAlertEventCatalog.RenderTemplate(string.Empty, Vars).Should().BeEmpty();
    }
}
