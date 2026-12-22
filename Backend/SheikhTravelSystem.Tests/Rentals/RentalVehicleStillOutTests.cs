using System.Data;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H-X2: a vehicle that was picked up, is past its end time and has not been returned was reported as
/// available and could be booked, confirmed and handed over again. A picked-up booking now occupies the vehicle
/// up to the present moment until its return is recorded, and a vehicle is not handed over twice. These tests
/// pin the statements and the messages; the behaviour on SQL Server is in RentalVehicleStillOutLiveSqlTests.
/// </summary>
public class RentalVehicleStillOutTests
{
    private const int Tenant = 7;
    private const int BookingId = 5;
    private const int Vehicle = 42;
    private static readonly DateTime From = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private static string Flat(string sql) => string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The conflict rule every availability decision shares, for booking alias <paramref name="alias"/>.</summary>
    private static string StillOutRule(string alias, string start, string end)
        => $"{alias}.Status IN (@Blocking1,@Blocking2) AND {alias}.StartAt < {end} " +
           $"AND CASE WHEN {alias}.Status = N'PickedUp' AND {alias}.EndAt < SYSUTCDATETIME() " +
           $"THEN SYSUTCDATETIME() ELSE {alias}.EndAt END > {start}";

    private static ScriptedRentalDb Db(int rowsUpdated = 1)
        => new(sql =>
        {
            if (sql.Contains("sp_getapplock")) return ScriptedRentalDb.Scalar(0);
            if (sql.Contains("UPDATE")) return ScriptedRentalDb.Affected(rowsUpdated);
            if (sql.Contains("SELECT VehicleId")) return ScriptedRentalDb.Scalar(Vehicle);
            if (sql.Contains("SELECT CASE WHEN EXISTS")) return ScriptedRentalDb.Scalar(1);
            return null;
        });

    [Fact]
    public async Task The_draft_check_counts_an_overdue_picked_up_rental_as_still_occupying_the_vehicle()
    {
        var db = Db();

        (await new RentalRepository(db).HasOverlappingBookingAsync(Tenant, Vehicle, From, From.AddDays(1), null)).Should().BeTrue();

        var sql = Flat(db.Executed.Single().Sql);
        sql.Should().Contain("o.TenantId = @TenantId AND o.VehicleId = @VehicleId AND o.IsDeleted = 0");
        sql.Should().Contain(StillOutRule("o", "@StartAt", "@EndAt"));
        db.Executed.Single().Parameters.Values.Should().Contain(["Confirmed", "PickedUp"]);
    }

    [Fact]
    public async Task The_availability_check_uses_the_same_rule_and_stays_inside_the_company()
    {
        var db = Db();

        await new RentalRepository(db).CheckAvailabilityAsync(Tenant, Vehicle, From, From.AddDays(1));

        var conflicts = db.Executed.Single(e => e.Sql.Contains("FROM RentalBookings b"));
        Flat(conflicts.Sql).Should().Contain("b.TenantId = @TenantId AND b.VehicleId = @VehicleId AND b.IsDeleted = 0");
        Flat(conflicts.Sql).Should().Contain(StillOutRule("b", "@From", "@To"));
        conflicts.Parameters["TenantId"].Should().Be(Tenant);
    }

    [Fact]
    public async Task Confirm_and_reschedule_use_the_same_rule_inside_their_guarded_write()
    {
        var confirm = Db();
        await new RentalRepository(confirm).ConfirmBookingAsync(BookingId, Tenant);
        Flat(confirm.Executed.Single(e => e.Sql.Contains("UPDATE")).Sql).Should().Contain(StillOutRule("o", "b.StartAt", "b.EndAt"));

        var reschedule = Db();
        await new RentalRepository(reschedule).UpdateBookingScheduleAsync(BookingId, Tenant, From, From.AddDays(1), null, null, null);
        Flat(reschedule.Executed.Single(e => e.Sql.Contains("UPDATE")).Sql).Should().Contain(StillOutRule("o", "@StartAt", "@EndAt"));
    }

    [Fact]
    public async Task Pickup_locks_the_vehicle_and_hands_it_over_only_if_no_other_rental_still_has_it()
    {
        var db = Db();

        (await new RentalRepository(db).MarkPickedUpAsync(
            BookingId, Tenant, From, 12000, "3/4", null, RentalDepositStatuses.Held, 500m)).Should().BeTrue();

        db.InTransaction.Should().OnlyContain(inTransaction => inTransaction);
        db.Commits.Should().Be(1);
        db.Executed[1].Parameters["Resource"].Should().Be("rental-vehicle:7:42");
        var update = Flat(db.Executed[2].Sql);
        update.Should().Contain("b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0 AND b.Status = N'Confirmed'");
        update.Should().Contain(
            "AND NOT EXISTS ( SELECT 1 FROM RentalBookings o WHERE o.TenantId = b.TenantId AND o.VehicleId = b.VehicleId " +
            "AND o.IsDeleted = 0 AND o.Id <> b.Id AND o.Status = @Status)");
        db.Executed[2].Parameters["Status"].Should().Be("PickedUp");
    }

    [Fact]
    public async Task Pickup_is_refused_when_the_guarded_write_changes_nothing()
        => (await new RentalRepository(Db(rowsUpdated: 0)).MarkPickedUpAsync(
            BookingId, Tenant, From, null, null, null, RentalDepositStatuses.Pending, 0m)).Should().BeFalse();

    [Fact]
    public async Task The_unreturned_rental_lookup_is_scoped_to_the_company_and_the_vehicle()
    {
        var db = new ScriptedRentalDb(_ => ScriptedRentalDb.Scalar("RNT-7-00003"));

        (await new RentalRepository(db).FindUnreturnedRentalNumberAsync(Tenant, Vehicle, BookingId)).Should().Be("RNT-7-00003");

        var (sql, parameters) = db.Executed.Single();
        Flat(sql).Should().Contain(
            "WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0 AND Status = @PickedUp AND Id <> @ExceptId");
        parameters["TenantId"].Should().Be(Tenant);
        parameters["VehicleId"].Should().Be(Vehicle);
        parameters["PickedUp"].Should().Be("PickedUp");
        parameters["ExceptId"].Should().Be(BookingId);
    }

    // ── Handler: what the desk is told ──────────────────────────────────────

    private static RentalBookingDetailDto Confirmed() => new(
        BookingId, "RNT-7-00005", 3, "Test Customer", null, Vehicle, "Corolla", "ABC-123", null, 11,
        RentalRateTypes.Daily, 1000m, From, From.AddDays(2), null, null, 0m, 2000m, 500m, 0m, 0m, 0m, null,
        RentalBookingStatuses.Confirmed, RentalDepositStatuses.Pending, "Unpaid", 0m, null, null, null, null, null,
        null, null, null, null, null, null, null, null, null, null, DateTime.UtcNow);

    private static async Task<(SheikhTravelSystem.Application.Common.ApiResponse<bool> Result, Mock<IRentalRepository> Repository)> PickupAsync(
        bool handedOver, string? stillOutOn)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(Tenant);
        var repository = new Mock<IRentalRepository>();
        repository.Setup(r => r.GetBookingByIdAsync(BookingId, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Confirmed());
        repository.Setup(r => r.MarkPickedUpAsync(
                BookingId, Tenant, It.IsAny<DateTime>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(handedOver);
        repository.Setup(r => r.FindUnreturnedRentalNumberAsync(Tenant, Vehicle, BookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stillOutOn);

        var result = await new PickupRentalCommandHandler(repository.Object, tenant.Object)
            .Handle(new PickupRentalCommand(BookingId, new PickupRentalDto(12000)), CancellationToken.None);
        return (result, repository);
    }

    [Fact]
    public async Task A_refused_pickup_names_the_rental_that_still_has_the_vehicle()
    {
        var (result, _) = await PickupAsync(handedOver: false, stillOutOn: "RNT-7-00003");

        result.Success.Should().BeFalse();
        result.Message.Should().Be("This vehicle has not been returned from rental RNT-7-00003. Record that return first.");
    }

    [Fact]
    public async Task A_pickup_refused_for_another_reason_keeps_the_general_message()
    {
        var (result, _) = await PickupAsync(handedOver: false, stillOutOn: null);

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Pickup failed.");
    }

    [Fact]
    public async Task A_normal_pickup_succeeds_without_the_extra_lookup()
    {
        var (result, repository) = await PickupAsync(handedOver: true, stillOutOn: null);

        result.Success.Should().BeTrue();
        repository.Verify(r => r.FindUnreturnedRentalNumberAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
