using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Rentals.LiveSql;

/// <summary>
/// QA H5-OVERLAP-RACE on a real SQL Server: of two confirms for the same vehicle and overlapping periods sent
/// at the same moment, exactly one may succeed. Bookings are test data made by the test itself (RentalBookings
/// has no foreign key to Vehicles or Customers). Skipped without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class RentalDoubleBookingLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly DateTime Day = new(2027, 3, 1, 9, 0, 0, DateTimeKind.Utc);
    private static int _vehicleSeed = 920_000;

    /// <summary>A vehicle id no other test uses, so tests in this class cannot block each other.</summary>
    private static int NewVehicle() => Interlocked.Increment(ref _vehicleSeed);

    private RentalRepository Repository() => new(fixture.Factory);

    private async Task<int> AddBookingAsync(int tenantId, int vehicleId, DateTime start, DateTime end, string status)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>("""
            INSERT INTO RentalBookings
                (TenantId, RentalNumber, CustomerId, VehicleId, RateType, StartAt, EndAt, TotalAmount, Status, DepositStatus)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @Number, 1, @VehicleId, N'Daily', @Start, @End, 1000, @Status, N'Pending');
            """,
            new
            {
                TenantId = tenantId,
                Number = $"T-{Guid.NewGuid():N}"[..24],
                VehicleId = vehicleId,
                Start = start,
                End = end,
                Status = status
            });
    }

    private async Task<string> StatusOfAsync(int bookingId)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<string>("SELECT Status FROM RentalBookings WHERE Id = @Id", new { Id = bookingId }) ?? "";
    }

    [TravelLiveSqlFact]
    public async Task Two_confirms_at_the_same_moment_for_overlapping_periods_never_both_succeed()
    {
        var tenant = fixture.A.TenantId;

        // Several rounds, each on its own vehicle, so the two requests really do meet at least once.
        for (var round = 0; round < 10; round++)
        {
            var vehicle = NewVehicle();
            var first = await AddBookingAsync(tenant, vehicle, Day, Day.AddDays(3), RentalBookingStatuses.Draft);
            var second = await AddBookingAsync(tenant, vehicle, Day.AddDays(1), Day.AddDays(4), RentalBookingStatuses.Draft);

            var outcomes = await Task.WhenAll(
                Task.Run(() => Repository().ConfirmBookingAsync(first, tenant)),
                Task.Run(() => Repository().ConfirmBookingAsync(second, tenant)));

            outcomes.Should().BeEquivalentTo([RentalWriteOutcome.Done, RentalWriteOutcome.VehicleUnavailable]);
            var statuses = new[] { await StatusOfAsync(first), await StatusOfAsync(second) };
            statuses.Should().BeEquivalentTo([RentalBookingStatuses.Confirmed, RentalBookingStatuses.Draft]);
        }
    }

    [TravelLiveSqlFact]
    public async Task Only_confirmed_and_picked_up_bookings_of_the_same_company_block_and_back_to_back_is_allowed()
    {
        var tenant = fixture.A.TenantId;
        var vehicle = NewVehicle();

        // None of these occupies the vehicle for company A in [Day, Day+2).
        await AddBookingAsync(tenant, vehicle, Day, Day.AddDays(2), RentalBookingStatuses.Cancelled);
        await AddBookingAsync(tenant, vehicle, Day, Day.AddDays(2), RentalBookingStatuses.Draft);
        await AddBookingAsync(tenant, vehicle, Day, Day.AddDays(2), RentalBookingStatuses.Returned);
        await AddBookingAsync(fixture.B.TenantId, vehicle, Day, Day.AddDays(2), RentalBookingStatuses.Confirmed);

        var booking = await AddBookingAsync(tenant, vehicle, Day, Day.AddDays(2), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(booking, tenant)).Should().Be(RentalWriteOutcome.Done);

        // The next booking may start the minute this one ends …
        var next = await AddBookingAsync(tenant, vehicle, Day.AddDays(2), Day.AddDays(3), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(next, tenant)).Should().Be(RentalWriteOutcome.Done);

        // … but not a minute earlier, and not while the vehicle is picked up either.
        var early = await AddBookingAsync(tenant, vehicle, Day.AddDays(3).AddMinutes(-1), Day.AddDays(5), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(early, tenant)).Should().Be(RentalWriteOutcome.VehicleUnavailable);
        (await StatusOfAsync(early)).Should().Be(RentalBookingStatuses.Draft);

        var otherVehicle = NewVehicle();
        await AddBookingAsync(tenant, otherVehicle, Day, Day.AddDays(2), RentalBookingStatuses.PickedUp);
        var duringPickup = await AddBookingAsync(tenant, otherVehicle, Day.AddDays(1), Day.AddDays(3), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(duringPickup, tenant)).Should().Be(RentalWriteOutcome.VehicleUnavailable);
    }

    [TravelLiveSqlFact]
    public async Task A_booking_is_confirmed_once_and_never_through_another_company()
    {
        var tenant = fixture.A.TenantId;
        var booking = await AddBookingAsync(tenant, NewVehicle(), Day, Day.AddDays(1), RentalBookingStatuses.Draft);

        (await Repository().ConfirmBookingAsync(booking, fixture.B.TenantId)).Should().Be(RentalWriteOutcome.WrongStatus);
        (await StatusOfAsync(booking)).Should().Be(RentalBookingStatuses.Draft);

        (await Repository().ConfirmBookingAsync(booking, tenant)).Should().Be(RentalWriteOutcome.Done);
        (await Repository().ConfirmBookingAsync(booking, tenant)).Should().Be(RentalWriteOutcome.WrongStatus);
    }

    [TravelLiveSqlFact]
    public async Task A_confirmed_booking_cannot_be_moved_onto_another_one_and_a_picked_up_one_cannot_be_cancelled()
    {
        var tenant = fixture.A.TenantId;
        var vehicle = NewVehicle();
        var staying = await AddBookingAsync(tenant, vehicle, Day, Day.AddDays(2), RentalBookingStatuses.Confirmed);
        var moving = await AddBookingAsync(tenant, vehicle, Day.AddDays(5), Day.AddDays(6), RentalBookingStatuses.Confirmed);

        (await Repository().UpdateBookingScheduleAsync(moving, tenant, Day.AddDays(1), Day.AddDays(3), null, null, null))
            .Should().Be(RentalWriteOutcome.VehicleUnavailable);
        (await Repository().UpdateBookingScheduleAsync(moving, tenant, Day.AddDays(2), Day.AddDays(3), "Depot", null, null))
            .Should().Be(RentalWriteOutcome.Done);

        await using (var db = fixture.OpenDb())
        {
            (await db.ExecuteScalarAsync<DateTime>("SELECT StartAt FROM RentalBookings WHERE Id = @Id", new { Id = moving }))
                .Should().Be(Day.AddDays(2));
            await db.ExecuteAsync("UPDATE RentalBookings SET Status = N'PickedUp' WHERE Id = @Id", new { Id = staying });
        }

        (await Repository().CancelBookingAsync(staying, tenant)).Should().BeFalse();
        (await StatusOfAsync(staying)).Should().Be(RentalBookingStatuses.PickedUp);
        (await Repository().CancelBookingAsync(moving, fixture.B.TenantId)).Should().BeFalse();
        (await Repository().CancelBookingAsync(moving, tenant)).Should().BeTrue();
    }
}
