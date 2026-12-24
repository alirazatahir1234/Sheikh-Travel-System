using FluentAssertions;
using MediatR;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.CustomerPortal;
using SheikhTravelSystem.Application.Features.CustomerPortal.DTOs;
using SheikhTravelSystem.Application.Features.CustomerPortal.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.CustomerPortal;

/// <summary>A portal customer sees the vehicle live only around their own pickup, or while their trip runs.</summary>
public class PortalTrackingWindowTests
{
    private static readonly DateTime Pickup = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(BookingStatus.Confirmed, -121, false)] // too early
    [InlineData(BookingStatus.Confirmed, -120, true)]
    [InlineData(BookingStatus.Confirmed, 0, true)]
    [InlineData(BookingStatus.Confirmed, 180, true)]   // driver is late
    [InlineData(BookingStatus.Confirmed, 181, false)]  // never started
    [InlineData(BookingStatus.Started, -600, true)]    // set off early
    [InlineData(BookingStatus.Started, 6000, true)]    // long trip
    [InlineData(BookingStatus.Pending, 0, false)]
    [InlineData(BookingStatus.Completed, 0, false)]
    [InlineData(BookingStatus.Cancelled, 0, false)]
    public void Opens_two_hours_before_pickup_and_stays_open_while_the_trip_runs(
        BookingStatus status, int minutesFromPickup, bool open)
        => PortalTrackingWindow.IsOpen(status, Pickup, Pickup.AddMinutes(minutesFromPickup)).Should().Be(open);

    [Fact]
    public async Task A_confirmed_booking_for_next_week_gets_no_position()
    {
        var (result, sender) = await TrackAsync(BookingStatus.Confirmed, DateTime.UtcNow.AddDays(7));

        result.Success.Should().BeTrue();
        result.Data!.TrackingAvailable.Should().BeFalse();
        result.Data.DriverLatitude.Should().BeNull();
        result.Data.DriverLongitude.Should().BeNull();
        result.Data.LastUpdatedUtc.Should().BeNull();
        sender.Verify(s => s.Send(It.IsAny<GetGpsEtaQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_confirmed_booking_with_pickup_in_an_hour_gets_the_position()
    {
        var (result, _) = await TrackAsync(BookingStatus.Confirmed, DateTime.UtcNow.AddHours(1));

        result.Data!.TrackingAvailable.Should().BeTrue();
        result.Data.DriverLatitude.Should().Be(31.50);
    }

    private static async Task<(ApiResponse<PortalBookingTrackingDto> Result, Mock<ISender> Sender)>
        TrackAsync(BookingStatus status, DateTime pickup)
    {
        var repo = new Mock<ICustomerPortalRepository>();
        var tenant = new Mock<ITenantContext>();
        var sender = new Mock<ISender>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(3);
        repo.Setup(r => r.CustomerOwnsBookingAsync(3, 5, "03000000001", null, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        repo.Setup(r => r.GetBookingStatusVehicleAsync(3, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(((int)status, (int?)10, pickup));
        sender.Setup(s => s.Send(It.IsAny<GetGpsEtaQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<GpsEtaDto>.SuccessResponse(
                new GpsEtaDto(5, 10, "Sample van", 3.2, 5, 31.50, 74.35, 31.52, 74.36)));

        var result = await new GetPortalBookingTrackingQueryHandler(repo.Object, tenant.Object, sender.Object)
            .Handle(new GetPortalBookingTrackingQuery(5, "03000000001"), CancellationToken.None);
        return (result, sender);
    }
}
