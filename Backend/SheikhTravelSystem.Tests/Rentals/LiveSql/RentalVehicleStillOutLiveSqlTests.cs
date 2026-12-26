using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Rentals.LiveSql;

/// <summary>
/// QA H-X2 on a real SQL Server: a vehicle that is picked up, past its end time and not returned is not
/// available now, cannot be handed over again, and is free again once the return is recorded. Bookings are test
/// data made by the test itself. Skipped without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class RentalVehicleStillOutLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static int _vehicleSeed = 930_000;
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

    private Task<bool> PickUpAsync(int bookingId, int tenantId)
        => Repository().MarkPickedUpAsync(bookingId, tenantId, DateTime.UtcNow, null, null, null, RentalDepositStatuses.Pending, 0m);

    [TravelLiveSqlFact]
    public async Task An_overdue_unreturned_rental_keeps_the_vehicle_occupied_now_and_frees_it_on_return()
    {
        var tenant = fixture.A.TenantId;
        var vehicle = NewVehicle();
        var now = DateTime.UtcNow;
        // Picked up three days ago, due back yesterday, still out.
        var overdue = await AddBookingAsync(tenant, vehicle, now.AddDays(-3), now.AddDays(-1), RentalBookingStatuses.PickedUp);

        // A period that includes the present moment is not available, and the overdue rental is the reason.
        var today = await Repository().CheckAvailabilityAsync(tenant, vehicle, now.AddHours(-1), now.AddDays(1));
        today.IsAvailable.Should().BeFalse();
        today.Conflicts.Should().ContainSingle().Which.RentalBookingId.Should().Be(overdue);
        (await Repository().HasOverlappingBookingAsync(tenant, vehicle, now.AddHours(-1), now.AddDays(1), null)).Should().BeTrue();

        var walkIn = await AddBookingAsync(tenant, vehicle, now.AddMinutes(-5), now.AddDays(1), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(walkIn, tenant)).Should().Be(RentalWriteOutcome.VehicleUnavailable);

        // A later period stays bookable (the hirer may only be late) …
        (await Repository().CheckAvailabilityAsync(tenant, vehicle, now.AddDays(7), now.AddDays(8))).IsAvailable.Should().BeTrue();
        var nextWeek = await AddBookingAsync(tenant, vehicle, now.AddDays(7), now.AddDays(8), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(nextWeek, tenant)).Should().Be(RentalWriteOutcome.Done);

        // … but the vehicle is not handed over again while it is out, and the desk is told which rental has it.
        (await PickUpAsync(nextWeek, tenant)).Should().BeFalse();
        (await Repository().FindUnreturnedRentalNumberAsync(tenant, vehicle, nextWeek)).Should().NotBeNull();
        (await Repository().FindUnreturnedRentalNumberAsync(fixture.B.TenantId, vehicle, nextWeek)).Should().BeNull();

        // Once the return is recorded the vehicle is free again.
        (await Repository().MarkReturnedAsync(overdue, tenant, DateTime.UtcNow, null, null, null, 0m, null, 0m, RentalDepositStatuses.Pending))
            .Should().BeTrue();
        (await Repository().CheckAvailabilityAsync(tenant, vehicle, now.AddHours(-1), now.AddDays(1))).IsAvailable.Should().BeTrue();
        (await Repository().ConfirmBookingAsync(walkIn, tenant)).Should().Be(RentalWriteOutcome.Done);
        (await PickUpAsync(walkIn, tenant)).Should().BeTrue();
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_unreturned_rental_never_blocks_this_company()
    {
        var vehicle = NewVehicle();
        var now = DateTime.UtcNow;
        await AddBookingAsync(fixture.B.TenantId, vehicle, now.AddDays(-3), now.AddDays(-1), RentalBookingStatuses.PickedUp);

        (await Repository().CheckAvailabilityAsync(fixture.A.TenantId, vehicle, now.AddHours(-1), now.AddDays(1))).IsAvailable.Should().BeTrue();
        var booking = await AddBookingAsync(fixture.A.TenantId, vehicle, now.AddHours(-1), now.AddDays(1), RentalBookingStatuses.Draft);
        (await Repository().ConfirmBookingAsync(booking, fixture.A.TenantId)).Should().Be(RentalWriteOutcome.Done);
        (await PickUpAsync(booking, fixture.A.TenantId)).Should().BeTrue();
    }
}
