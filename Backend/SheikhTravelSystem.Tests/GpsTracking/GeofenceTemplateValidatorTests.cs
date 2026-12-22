using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Geofences;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>A template must hold only settings a geofence could be saved with.</summary>
public class GeofenceTemplateValidatorTests
{
    private static readonly GeofenceTemplateSettingsDto Valid = new()
    {
        Type = "Warehouse", Color = "#0f766e", AlertOnEnter = true, SpeedLimitKmh = 30, IdleMinutes = 10,
        NotifyChannels = ["InApp", "Push"]
    };

    private static bool IsValid(string name, GeofenceTemplateSettingsDto settings) =>
        new CreateGeofenceTemplateCommandValidator()
            .Validate(new CreateGeofenceTemplateCommand(new SaveGeofenceTemplateDto(name, settings))).IsValid;

    [Fact]
    public void Accepts_settings_a_geofence_accepts() => IsValid("Lahore yard", Valid).Should().BeTrue();

    [Fact]
    public void Refuses_what_a_geofence_refuses()
    {
        IsValid(" ", Valid).Should().BeFalse();
        IsValid("T", null!).Should().BeFalse();
        IsValid("T", Valid with { SpeedLimitKmh = 0 }).Should().BeFalse();
        IsValid("T", Valid with { CooldownMinutes = 0 }).Should().BeFalse();
        IsValid("T", Valid with { Color = "red" }).Should().BeFalse();
        IsValid("T", Valid with { NotifyChannels = ["Fax"] }).Should().BeFalse();
        IsValid("T", Valid with { AfterHoursExitCritical = true }).Should().BeFalse("it needs a schedule");
    }
}
