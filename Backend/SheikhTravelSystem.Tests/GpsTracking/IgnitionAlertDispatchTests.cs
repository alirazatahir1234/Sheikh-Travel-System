using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Infrastructure.Services.Gps;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class IgnitionAlertDispatchTests
{
    [Theory]
    [InlineData("ignitionOn", "ignition_on")]
    [InlineData("ignitionOff", "ignition_off")]
    public void Traccar_ignition_events_map_to_types_the_dispatcher_handles(string traccarType, string expected)
    {
        var mapped = TraccarAlertEventMapper.MapEventType(traccarType, alarm: null);

        mapped.Should().Be(expected);
        GpsIgnitionAlertDispatch.IsIgnitionEvent(mapped).Should().BeTrue();
    }

    [Theory]
    [InlineData("harsh_braking")]
    [InlineData("geofence_enter")]
    [InlineData(null)]
    public void Other_events_are_not_treated_as_ignition(string? eventType)
        => GpsIgnitionAlertDispatch.IsIgnitionEvent(eventType).Should().BeFalse();

    [Fact]
    public void A_just_received_event_is_notified()
    {
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        GpsIgnitionAlertDispatch.IsFreshEnough(now.AddSeconds(-20), now).Should().BeTrue();
    }

    [Fact]
    public void Events_replayed_after_a_restart_are_not_pushed_as_new()
    {
        // Event sync looks back 30 minutes on a cold start.
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        GpsIgnitionAlertDispatch.IsFreshEnough(now.AddMinutes(-25), now).Should().BeFalse();
    }

    [Fact]
    public void Event_sync_runs_every_ten_seconds_by_default()
    {
        new SheikhTravelSystem.Application.Features.GpsTracking.Traccar.TraccarOptions()
            .EventSyncIntervalSeconds.Should().BeLessThanOrEqualTo(10);
    }

    [Fact]
    public void Traccar_event_sync_notifies_ignition_and_browser_alerts_are_published_once()
    {
        var root = FindBackendRoot();
        var orchestrator = File.ReadAllText(Path.Combine(root,
            "SheikhTravelSystem.Infrastructure", "Traccar", "TraccarSyncOrchestrator.cs"));
        orchestrator.Should().Contain("GpsIgnitionAlertDispatch.DispatchAsync(",
            "parked ACC edges reach us only as Traccar events; without this ignition ON never notified");

        // BrowserNotificationSender publishes the SignalR "browser" event itself.
        var service = File.ReadAllText(Path.Combine(root,
            "SheikhTravelSystem.Infrastructure", "Services", "NotificationService.cs"));
        service.Should().NotContain("kind = \"browser\"");
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(backend))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend root.");
    }
}
