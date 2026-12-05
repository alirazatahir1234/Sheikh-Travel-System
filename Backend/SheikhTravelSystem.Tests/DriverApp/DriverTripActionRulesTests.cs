using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.Trips.Commands;
using SheikhTravelSystem.Application.Features.Trips.SmartAssignment;
using SheikhTravelSystem.Application.Features.WhatsApp.Automation;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.DriverApp;

/// <summary>
/// Mobile audit M030 / M040 / M041 / M046: a Delayed trip in progress can't be
/// "rejected" (cancelled), trip and booking ids are no longer mixed, Complete
/// keeps the driver's remarks, and a driver can't accept a second trip while
/// one is in progress.
/// </summary>
public class DriverTripActionRulesTests
{
    private const int DriverId = 7;
    private const int TenantId = 3;

    private readonly Mock<IDriverAppRepository> _repo = new();
    private readonly Mock<IMediator> _mediator = new();
    private UpdateTripStatusCommand? _sent;

    private DriverAdvanceTripCommandHandler Handler()
    {
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(u => u.DriverId).Returns(DriverId);
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(TenantId);
        _mediator
            .Setup(m => m.Send(It.IsAny<UpdateTripStatusCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ApiResponse<bool>>, CancellationToken>((c, _) => _sent = (UpdateTripStatusCommand)c)
            .ReturnsAsync(ApiResponse<bool>.SuccessResponse(true));
        var bookings = new Mock<IBookingRepository>();
        bookings
            .Setup(b => b.UpdateStatusAsync(It.IsAny<int>(), It.IsAny<BookingStatus>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateBookingStatusResult.Ok(BookingStatus.Confirmed, "ok"));
        return new DriverAdvanceTripCommandHandler(
            _repo.Object,
            bookings.Object,
            user.Object,
            tenant.Object,
            Mock.Of<IWhatsAppAutomationHooks>(),
            Mock.Of<ITripSmartAssignmentService>(),
            _mediator.Object,
            NullLogger<DriverAdvanceTripCommandHandler>.Instance);
    }

    private void GivenTrip(int id, TripStatus status, DateTime? actualStart = null, int? bookingId = null)
    {
        var trip = new DriverTripRef { Id = id, Status = (int)status, BookingId = bookingId, ActualStart = actualStart };
        _repo.Setup(r => r.GetTripRefAsync(id, DriverId, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(trip);
        _repo.Setup(r => r.FindDriverTripAsync(id, DriverId, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(trip);
    }

    [Theory]
    [InlineData(TripStatus.Delayed, false, new[] { "Accept", "Reject" })]
    [InlineData(TripStatus.Delayed, true, new[] { "Arrived", "Onboard", "Complete" })]
    [InlineData(TripStatus.DriverAssigned, false, new[] { "Accept", "Reject" })]
    [InlineData(TripStatus.Started, true, new[] { "Arrived", "Onboard" })]
    public void Next_actions_follow_whether_the_trip_has_started(TripStatus status, bool started, string[] expected)
        => DriverTripLabels.NextActions(status, started).Should().Equal(expected);

    [Fact]
    public void Delayed_trip_under_way_cannot_be_rejected_or_accepted()
    {
        DriverAdvanceTripCommandHandler.MapAction(TripStatus.Delayed, DriverTripAction.Reject, started: true).Should().BeNull();
        DriverAdvanceTripCommandHandler.MapAction(TripStatus.Delayed, DriverTripAction.Accept, started: true).Should().BeNull();
        DriverAdvanceTripCommandHandler.MapAction(TripStatus.Delayed, DriverTripAction.Complete, started: true)
            .Should().Be(TripStatus.Completed);
    }

    [Fact]
    public void Delayed_trip_not_yet_accepted_can_only_be_accepted_or_rejected()
    {
        DriverAdvanceTripCommandHandler.MapAction(TripStatus.Delayed, DriverTripAction.Accept, started: false)
            .Should().Be(TripStatus.Started);
        DriverAdvanceTripCommandHandler.MapAction(TripStatus.Delayed, DriverTripAction.Reject, started: false)
            .Should().Be(TripStatus.Cancelled);
        DriverAdvanceTripCommandHandler.MapAction(TripStatus.Delayed, DriverTripAction.Complete, started: false).Should().BeNull();
    }

    [Theory]
    [InlineData(TripStatus.Started)]
    [InlineData(TripStatus.AtPickup)]
    [InlineData(TripStatus.Enroute)]
    public void Reject_is_refused_once_the_trip_is_under_way(TripStatus status)
        => DriverAdvanceTripCommandHandler.MapAction(status, DriverTripAction.Reject, started: true).Should().BeNull();

    [Fact]
    public async Task Accept_is_refused_while_another_trip_is_in_progress()
    {
        GivenTrip(20, TripStatus.DriverAssigned);
        _repo.Setup(r => r.FindOtherActiveTripAsync(DriverId, TenantId, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriverTripRef { Id = 19, Status = (int)TripStatus.Enroute });

        var result = await Handler().Handle(
            new DriverAdvanceTripCommand(20, DriverTripAction.Accept, IdKind: DriverTripIdKind.Trip), default);

        result.Success.Should().BeFalse();
        result.Code.Should().Be(DriverTripCodes.OnActiveTrip);
        _sent.Should().BeNull();
    }

    [Fact]
    public async Task Accept_goes_through_when_no_other_trip_is_in_progress()
    {
        GivenTrip(20, TripStatus.DriverAssigned);

        var result = await Handler().Handle(
            new DriverAdvanceTripCommand(20, DriverTripAction.Accept, IdKind: DriverTripIdKind.Trip), default);

        result.Success.Should().BeTrue();
        _sent!.Status.Should().Be(TripStatus.Started);
    }

    [Fact]
    public async Task Trip_id_kind_never_falls_back_to_a_booking_with_the_same_number()
    {
        var result = await Handler().Handle(
            new DriverAdvanceTripCommand(45, DriverTripAction.Accept, IdKind: DriverTripIdKind.Trip), default);

        result.Success.Should().BeFalse();
        _repo.Verify(r => r.FindDriverTripAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _repo.Verify(r => r.OwnsBookingForTenantAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Booking_id_kind_finds_the_trip_by_booking_not_by_trip_id()
    {
        // Trip 45 exists and belongs to the driver, but the id names booking 45, whose trip is 88.
        GivenTrip(45, TripStatus.Enroute);
        var bookingTrip = new DriverTripRef { Id = 88, Status = (int)TripStatus.DriverAssigned, BookingId = 45 };
        _repo.Setup(r => r.FindTripByBookingAsync(45, DriverId, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(bookingTrip);
        _repo.Setup(r => r.GetTripRefAsync(88, DriverId, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(bookingTrip);

        var result = await Handler().Handle(
            new DriverAdvanceTripCommand(45, DriverTripAction.Accept, IdKind: DriverTripIdKind.Booking), default);

        result.Success.Should().BeTrue();
        _sent!.Id.Should().Be(88);
    }

    [Fact]
    public async Task Complete_keeps_the_driver_remarks_in_the_status_note()
    {
        GivenTrip(30, TripStatus.Enroute, actualStart: DateTime.UtcNow.AddHours(-1));

        var result = await Handler().Handle(
            new DriverAdvanceTripCommand(30, DriverTripAction.Complete, "  Toll paid in cash ", DriverTripIdKind.Trip), default);

        result.Success.Should().BeTrue();
        _sent!.Status.Should().Be(TripStatus.Completed);
        _sent.Note.Should().Be("Driver:Complete — Toll paid in cash");
    }
}
