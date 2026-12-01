using FluentAssertions;
using MediatR;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.DriverApp.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;

namespace SheikhTravelSystem.Tests.DriverApp;

/// <summary>
/// Mobile audit H3 / M016 / M017: phone GPS backlog uploaded after a trip ended
/// must land on the trip that was running when it was recorded, bad fix times
/// are refused instead of being stamped "now", and the batch reports refusals.
/// </summary>
public class DriverLocationIngestTests
{
    private const int DriverId = 7;
    private const int TenantId = 3;

    private readonly Mock<IDriverAppRepository> _repo = new();
    private readonly Mock<IMediator> _mediator = new();
    private IngestPositionCommand? _sent;

    private DriverPostLocationCommandHandler Handler()
    {
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(u => u.DriverId).Returns(DriverId);
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(TenantId);
        _mediator
            .Setup(m => m.Send(It.IsAny<IngestPositionCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ApiResponse<bool>>, CancellationToken>((c, _) => _sent = (IngestPositionCommand)c)
            .ReturnsAsync(ApiResponse<bool>.SuccessResponse(true));
        return new DriverPostLocationCommandHandler(_repo.Object, user.Object, tenant.Object, _mediator.Object);
    }

    private static DriverLocationDto Loc(DateTime? at) => new(0, 31.5, 74.3, 40m, null, at);

    [Fact]
    public async Task Backlog_is_linked_to_the_trip_running_at_fix_time()
    {
        var fix = DateTime.UtcNow.AddHours(-3);
        _repo.Setup(r => r.GetTripVehicleAtAsync(DriverId, TenantId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((11, 501));

        var result = await Handler().Handle(new DriverPostLocationCommand(Loc(fix)), default);

        result.Success.Should().BeTrue();
        _sent!.Position.VehicleId.Should().Be(11);
        _sent.Position.BookingId.Should().Be(501);
        _sent.Source!.FixTimeUtc.Should().Be(fix);
        _repo.Verify(r => r.GetActiveTripVehicleAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Live_point_uses_the_active_trip()
    {
        _repo.Setup(r => r.GetActiveTripVehicleAsync(DriverId, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((22, 900));

        var result = await Handler().Handle(new DriverPostLocationCommand(Loc(DateTime.UtcNow.AddSeconds(-5))), default);

        result.Success.Should().BeTrue();
        _sent!.Position.VehicleId.Should().Be(22);
    }

    [Fact]
    public async Task Backlog_with_no_trip_at_that_time_is_refused_with_a_code()
    {
        var result = await Handler().Handle(new DriverPostLocationCommand(Loc(DateTime.UtcNow.AddHours(-2))), default);

        result.Success.Should().BeFalse();
        result.Code.Should().Be(DriverLocationCodes.NoTrip);
        _sent.Should().BeNull();
    }

    [Fact]
    public async Task Backlog_older_than_a_day_keeps_its_real_time()
    {
        var fix = DateTime.UtcNow.AddDays(-3);
        _repo.Setup(r => r.GetTripVehicleAtAsync(DriverId, TenantId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((11, null));

        await Handler().Handle(new DriverPostLocationCommand(Loc(fix)), default);

        _sent!.Source!.FixTimeUtc.Should().Be(fix);
    }

    [Fact]
    public async Task Fix_time_out_of_range_is_refused_not_stamped_now()
    {
        var result = await Handler().Handle(new DriverPostLocationCommand(Loc(DateTime.UtcNow.AddDays(-10))), default);

        result.Success.Should().BeFalse();
        result.Code.Should().Be(DriverLocationCodes.FixTimeOutOfRange);
        _sent.Should().BeNull();
    }

    [Fact]
    public async Task Batch_reports_refused_points_by_index_and_ingests_oldest_first()
    {
        var order = new List<DateTime?>();
        var mediator = new Mock<IMediator>();
        mediator
            .Setup(m => m.Send(It.IsAny<DriverPostLocationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IRequest<ApiResponse<bool>> c, CancellationToken _) =>
            {
                var at = ((DriverPostLocationCommand)c).Location.RecordedAtUtc;
                order.Add(at);
                return at!.Value.Hour == 1
                    ? ApiResponse<bool>.FailResponse("No trip", code: DriverLocationCodes.NoTrip)
                    : ApiResponse<bool>.SuccessResponse(true);
            });
        var t1 = new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 12, 1, 2, 0, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);

        var result = await new DriverPostLocationBatchCommandHandler(mediator.Object)
            .Handle(new DriverPostLocationBatchCommand([Loc(t3), Loc(t1), Loc(t2)]), default);

        result.Success.Should().BeTrue();
        result.Data!.Accepted.Should().Be(2);
        result.Data.Rejected.Should().ContainSingle()
            .Which.Should().Be(new DriverLocationRejectionDto(1, DriverLocationCodes.NoTrip, "No trip"));
        order.Should().Equal(t1, t2, t3);
    }
}
