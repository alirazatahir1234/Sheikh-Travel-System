using System.Text.Json;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// The Devices page reads /gps/trackers. Its times are stored as UTC, but Dapper hands them back as
/// Unspecified, which serializes without "Z": in Pakistan (UTC+5) a tracker seen a minute ago
/// showed "Seen: 5h ago" (a SinoTrack ST-901, 18 Dec 2026).
/// </summary>
public class TrackerUtcTimesTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static readonly DateTime Seen = new(2026, 12, 18, 18, 44, 30, DateTimeKind.Unspecified);
    private static readonly DateTime Warranty = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    private static TrackerDetailDto RowAsDapperReadsIt() => new(
        Id: 22, VehicleId: 1, VehicleName: "Unit 1", PlateNumber: "TEST-001",
        DriverId: null, DriverName: null, UniqueId: "860000000000001", Name: "ST-901",
        Category: null, Phone: null, Contact: null, Disabled: false, Protocol: "gt06",
        TrackerModelKey: null, TrackerModelId: null, TrackerBrandId: null, TrackerBrandName: null,
        ModelName: null, Model: null, Vendor: null, SupportsEngineCutoff: false, SupportsRelay: false,
        RelayOutput: null, RelayPurpose: null, LastIgnition: true, LastSeenAt: Seen,
        IsActive: true, IsOnline: true, LastSpeed: 84m, LastBatteryLevel: 100m, LastRssi: null,
        TraccarDeviceId: 22, IsTraccarLinked: true, IsValidImei: true, SerialNumber: null,
        InstallationDate: Seen, InstalledBy: null, InstallationNotes: null, CountryCode: "PK",
        SIMProvider: null, SIMPackage: null, MonthlySIMCost: null,
        WarrantyStart: Warranty, WarrantyEnd: Warranty, PurchaseDate: Warranty, PurchasePrice: null,
        CurrentStatus: null, LastSyncAt: Seen,
        TrackerSubscriptionStartUtc: Seen, TrackerSubscriptionEndUtc: Seen);

    [Fact]
    public void Unspecified_last_seen_serializes_without_zone_which_is_the_bug()
    {
        var json = JsonSerializer.Serialize(RowAsDapperReadsIt(), WebJson);

        json.Should().Contain("\"lastSeenAt\":\"2026-12-18T18:44:30\"");
    }

    [Fact]
    public void Marked_timestamps_are_utc_and_serialize_with_z()
    {
        var row = GpsDeviceRepository.MarkTimesUtc(RowAsDapperReadsIt());

        row.LastSeenAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        row.LastSyncAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        row.InstallationDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        row.TrackerSubscriptionStartUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        row.TrackerSubscriptionEndUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        row.LastSeenAt.Should().Be(Seen, "the clock value must not move, only its zone is stated");

        JsonSerializer.Serialize(row, WebJson).Should().Contain("\"lastSeenAt\":\"2026-12-18T18:44:30Z\"");
    }

    [Fact]
    public void Calendar_dates_the_user_types_are_left_alone()
    {
        var row = GpsDeviceRepository.MarkTimesUtc(RowAsDapperReadsIt());

        row.WarrantyStart!.Value.Kind.Should().Be(DateTimeKind.Unspecified);
        row.WarrantyEnd!.Value.Kind.Should().Be(DateTimeKind.Unspecified);
        row.PurchaseDate!.Value.Kind.Should().Be(DateTimeKind.Unspecified);
    }

    [Fact]
    public void Missing_times_stay_null()
    {
        var row = GpsDeviceRepository.MarkTimesUtc(RowAsDapperReadsIt() with { LastSeenAt = null, LastSyncAt = null });

        row.LastSeenAt.Should().BeNull();
        row.LastSyncAt.Should().BeNull();
    }
}
