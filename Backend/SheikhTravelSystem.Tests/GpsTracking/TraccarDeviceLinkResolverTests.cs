using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class TraccarDeviceLinkResolverTests
{
    [Fact]
    public void PreferCanonical_duplicate_traccar_id_prefers_vehicle_linked()
    {
        var rows = new[]
        {
            new TraccarDeviceLinkResolver.DeviceLink(19, GpsDeviceId: 2003, VehicleId: null, LastSeenAt: DateTime.UtcNow),
            new TraccarDeviceLinkResolver.DeviceLink(19, GpsDeviceId: 1, VehicleId: 2, LastSeenAt: DateTime.UtcNow.AddHours(-1)),
        };

        var map = TraccarDeviceLinkResolver.PreferCanonical(rows);

        map.Should().HaveCount(1);
        map[19].GpsDeviceId.Should().Be(1);
        map[19].VehicleId.Should().Be(2);
    }

    [Fact]
    public void PreferCanonical_duplicate_without_vehicle_prefers_freshest_last_seen()
    {
        var newer = DateTime.UtcNow;
        var older = newer.AddHours(-2);
        var rows = new[]
        {
            new TraccarDeviceLinkResolver.DeviceLink(19, GpsDeviceId: 10, VehicleId: null, LastSeenAt: older),
            new TraccarDeviceLinkResolver.DeviceLink(19, GpsDeviceId: 11, VehicleId: null, LastSeenAt: newer),
        };

        var map = TraccarDeviceLinkResolver.PreferCanonical(rows);

        map[19].GpsDeviceId.Should().Be(11);
    }

    [Fact]
    public void PreferCanonical_does_not_throw_on_duplicates()
    {
        var act = () => TraccarDeviceLinkResolver.PreferCanonical(
        [
            new TraccarDeviceLinkResolver.DeviceLink(19, 1, 2, DateTime.UtcNow),
            new TraccarDeviceLinkResolver.DeviceLink(19, 2003, null, DateTime.UtcNow),
            new TraccarDeviceLinkResolver.DeviceLink(23, 2002, 2005, DateTime.UtcNow),
        ]);

        act.Should().NotThrow();
        var map = act();
        map.Should().HaveCount(2);
        map.Keys.Should().BeEquivalentTo([19, 23]);
    }
}

public class TraccarDeviceLinkResolverImeiTests
{
    // Live case 2026-12-14: IMEI 862292058375882 active on GpsDevices 2034 (company 1, Traccar id 29,
    // which Traccar no longer has) and 2039 (company 6, Traccar id 35, vehicle linked). The device
    // sync read a single row, threw "Sequence contains more than one element" and aborted every run.

    [Fact]
    public void PreferForImei_prefers_row_already_linked_to_this_traccar_id()
    {
        var rows = new[]
        {
            new TraccarDeviceLinkResolver.ImeiRow(GpsDeviceId: 2034, TraccarDeviceId: 29, VehicleId: 7, LastSeenAt: DateTime.UtcNow),
            new TraccarDeviceLinkResolver.ImeiRow(GpsDeviceId: 2039, TraccarDeviceId: 35, VehicleId: null, LastSeenAt: DateTime.UtcNow.AddDays(-2)),
        };

        var pick = TraccarDeviceLinkResolver.PreferForImei(35, rows);

        pick.Should().NotBeNull();
        pick!.Value.GpsDeviceId.Should().Be(2039);
    }

    [Fact]
    public void PreferForImei_without_a_linked_row_prefers_vehicle_linked_then_freshest()
    {
        var rows = new[]
        {
            new TraccarDeviceLinkResolver.ImeiRow(2034, TraccarDeviceId: 29, VehicleId: null, LastSeenAt: DateTime.UtcNow),
            new TraccarDeviceLinkResolver.ImeiRow(2039, TraccarDeviceId: null, VehicleId: 12, LastSeenAt: DateTime.UtcNow.AddDays(-2)),
        };

        TraccarDeviceLinkResolver.PreferForImei(35, rows)!.Value.GpsDeviceId.Should().Be(2039);

        var noVehicle = new[]
        {
            new TraccarDeviceLinkResolver.ImeiRow(10, null, null, DateTime.UtcNow.AddHours(-3)),
            new TraccarDeviceLinkResolver.ImeiRow(11, null, null, DateTime.UtcNow),
        };

        TraccarDeviceLinkResolver.PreferForImei(35, noVehicle)!.Value.GpsDeviceId.Should().Be(11);
    }

    [Fact]
    public void PreferForImei_returns_null_when_no_row_and_does_not_throw_on_duplicates()
    {
        TraccarDeviceLinkResolver.PreferForImei(35, []).Should().BeNull();

        var act = () => TraccarDeviceLinkResolver.PreferForImei(35,
        [
            new TraccarDeviceLinkResolver.ImeiRow(1, 35, null, null),
            new TraccarDeviceLinkResolver.ImeiRow(2, 35, null, null),
            new TraccarDeviceLinkResolver.ImeiRow(3, null, null, null),
        ]);

        act.Should().NotThrow();
        act()!.Value.GpsDeviceId.Should().Be(1);
    }
}
