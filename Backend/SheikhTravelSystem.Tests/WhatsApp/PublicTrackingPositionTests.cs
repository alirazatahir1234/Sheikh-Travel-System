using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.WhatsApp.Automation;
using SheikhTravelSystem.Application.Features.WhatsApp.DTOs;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.WhatsApp;

/// <summary>
/// What a customer's tracking link returns: the vehicle's last known position with its real age while the
/// trip is under way, nothing before or after it, and never another company's vehicle.
/// </summary>
public class PublicTrackingPositionTests
{
    private const int MyTenant = 1;
    private const int OtherTenant = 2;
    private const string Token = "sample-token-0123456789";

    // The position cache is shared by the whole process, so every test uses its own vehicle.
    private static int _nextVehicleId = 910_000;
    private readonly int _vehicleId = Interlocked.Increment(ref _nextVehicleId);

    private readonly Mock<IWhatsAppAutomationRepository> _repository = new();
    private readonly Mock<IGoogleRoutesService> _routes = new();

    private static TrackingPositionDto Position(double lat, DateTime fixTime) => new(lat, 74.35, 90, 40, fixTime);

    private async Task<TrackingViewDto> OpenLinkAsync(TripStatus status)
    {
        var hash = TrackingToken.Hash(Token);
        _repository.Setup(r => r.GetTrackingLinkByHashAsync(
                It.Is<byte[]>(h => h.SequenceEqual(hash)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TripTrackingLinkRow(
                5, MyTenant, 77, null, hash, "protected", DateTime.UtcNow.AddHours(4), null, 0));
        _repository.Setup(r => r.GetTripSnapshotAsync(MyTenant, 77, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AutomationTripSnapshot(
                77, "TRP-77", (int)status, null, 3, "Sample", _vehicleId, "Sample van", "TEST-001",
                31.52, 74.36, "Pickup street", 31.60, 74.40, "Drop street", null, 12, 0m, "PKR", 2));

        var protector = new Mock<ITrackingTokenProtector>();
        protector.Setup(p => p.Unprotect("protected")).Returns(Token);

        var result = await new GetPublicTrackingQueryHandler(_repository.Object, protector.Object, _routes.Object)
            .Handle(new GetPublicTrackingQuery(Token), CancellationToken.None);

        result.Success.Should().BeTrue();
        return result.Data!;
    }

    private void Stored(int tenantId, TrackingPositionDto position)
        => _repository.Setup(r => r.GetLastVehiclePositionAsync(tenantId, _vehicleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(position);

    [Theory]
    [InlineData(TripStatus.Started, "EnRoute")]
    [InlineData(TripStatus.AtPickup, "Arrived")]
    [InlineData(TripStatus.Enroute, "InProgress")]
    [InlineData(TripStatus.Delayed, "InProgress")]
    public async Task With_nothing_in_the_cache_the_stored_position_is_returned_with_its_real_fix_time(
        TripStatus status, string state)
    {
        var fixTime = DateTime.UtcNow.AddMinutes(-42);
        Stored(MyTenant, Position(31.50, fixTime));

        var view = await OpenLinkAsync(status);

        view.State.Should().Be(state);
        view.Position.Should().Be(Position(31.50, fixTime), "an older position is shown with its age, not hidden");
        view.EtaMinutes.Should().NotBeNull();
    }

    [Fact]
    public async Task A_position_still_in_the_cache_is_used_as_it_is()
    {
        var fixTime = DateTime.UtcNow;
        TrackingPositionCache.Set(MyTenant, _vehicleId, Position(31.51, fixTime));
        Stored(MyTenant, Position(31.40, fixTime.AddMinutes(-5)));

        (await OpenLinkAsync(TripStatus.Started)).Position.Should().Be(Position(31.51, fixTime));
    }

    [Fact]
    public async Task Another_companys_vehicle_returns_no_position()
    {
        // The vehicle reports for the other company: both the live and the stored position are there.
        TrackingPositionCache.Set(OtherTenant, _vehicleId, Position(31.51, DateTime.UtcNow));
        Stored(OtherTenant, Position(31.51, DateTime.UtcNow));

        var view = await OpenLinkAsync(TripStatus.Started);

        view.Position.Should().BeNull();
        view.EtaMinutes.Should().BeNull();
        _repository.Verify(r => r.GetLastVehiclePositionAsync(
            It.Is<int>(t => t != MyTenant), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(TripStatus.Completed, "Completed")]
    [InlineData(TripStatus.Cancelled, "Cancelled")]
    [InlineData(TripStatus.Failed, "Cancelled")]
    [InlineData(TripStatus.DriverAssigned, "Assigned")]
    [InlineData(TripStatus.Scheduled, "Assigned")]
    public async Task A_trip_that_is_not_under_way_returns_no_position(TripStatus status, string state)
    {
        TrackingPositionCache.Set(MyTenant, _vehicleId, Position(31.51, DateTime.UtcNow));
        Stored(MyTenant, Position(31.50, DateTime.UtcNow));

        var view = await OpenLinkAsync(status);

        view.State.Should().Be(state);
        view.Position.Should().BeNull();
        view.EtaMinutes.Should().BeNull();
    }

    [Fact]
    public async Task The_customer_sees_the_companys_own_name_and_phone()
    {
        _repository.Setup(r => r.GetTrackingBrandAsync(MyTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrackingBrandDto("Sample Transport", "0420000001"));

        (await OpenLinkAsync(TripStatus.Started)).Brand
            .Should().Be(new TrackingBrandDto("Sample Transport", "0420000001"));
    }

    [Fact]
    public async Task No_phone_is_made_up_for_a_company_that_saved_none()
    {
        _repository.Setup(r => r.GetTrackingBrandAsync(MyTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrackingBrandDto("Sample Transport", null));

        (await OpenLinkAsync(TripStatus.Started)).Brand.SupportPhone.Should().BeNull();
    }

    /// <summary>
    /// The trip behind the link has a main and a reduced query; both may only name the company's own
    /// vehicle and driver. The main one also runs in <see cref="PublicTrackingPositionLiveSqlTests"/>.
    /// </summary>
    [Fact]
    public void Every_trip_query_takes_the_vehicle_and_driver_from_the_trips_own_company()
    {
        var joins = File.ReadLines(RepositorySource())
            .Select(line => line.Trim())
            .Where(line => line.Contains("JOIN Vehicles v ON v.Id = t.VehicleId") || line.Contains("JOIN Drivers d ON d.Id = t.DriverId"))
            .ToList();

        joins.Should().HaveCount(4, "the main and reduced trip query, and the link list");
        joins.Should().OnlyContain(line => line.Contains(".TenantId = t.TenantId") || line.Contains(".TenantId = l.TenantId"));
    }

    private static string RepositorySource()
    {
        const string file = "SheikhTravelSystem.Infrastructure/Persistence/Repositories/WhatsAppAutomationRepository.cs";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, file);
            if (File.Exists(path)) return path;
        }
        throw new InvalidOperationException($"Could not locate {file}.");
    }
}
