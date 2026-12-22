using System.Data;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H5-OVERLAP-RACE: double-booking prevention was "check, then write" on separate connections, so two
/// confirms at the same moment could both pass. The check and the write are now one statement inside one
/// transaction that holds a lock on the vehicle's bookings. These tests pin that shape and how each answer
/// reaches the user; the race itself is exercised against SQL Server in RentalDoubleBookingLiveSqlTests.
/// </summary>
public class RentalDoubleBookingGuardTests
{
    private const int Tenant = 7;
    private const int BookingId = 5;
    private const int Vehicle = 42;

    private static string Flat(string sql) => string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Answers the statements of a guarded write: vehicle lookup, lock, the UPDATE, the status re-read.</summary>
    private static ScriptedRentalDb Db(int? vehicleId = Vehicle, int lockResult = 0, int rowsUpdated = 1, string? statusAfter = null)
        => new(sql =>
        {
            if (sql.Contains("sp_getapplock")) return ScriptedRentalDb.Scalar(lockResult);
            if (sql.Contains("UPDATE")) return ScriptedRentalDb.Affected(rowsUpdated);
            if (sql.Contains("SELECT VehicleId")) return vehicleId is int v ? ScriptedRentalDb.Scalar(v) : null;
            if (sql.Contains("SELECT Status")) return statusAfter is null ? null : ScriptedRentalDb.Scalar(statusAfter);
            return null;
        });

    // ── Repository: one transaction, lock first, conditional write ──────────

    [Fact]
    public async Task Confirm_locks_the_vehicle_then_checks_and_writes_in_one_statement_of_the_same_transaction()
    {
        var db = Db();

        var outcome = await new RentalRepository(db).ConfirmBookingAsync(BookingId, Tenant);

        outcome.Should().Be(RentalWriteOutcome.Done);
        db.TransactionsBegun.Should().Be(1);
        db.Commits.Should().Be(1);
        db.InTransaction.Should().OnlyContain(inTransaction => inTransaction);

        var statements = db.Executed.Select(e => Flat(e.Sql)).ToList();
        statements.Should().HaveCount(3);
        statements[0].Should().StartWith("SELECT VehicleId FROM RentalBookings WHERE Id = @Id AND TenantId = @TenantId");
        statements[1].Should().Contain("sp_getapplock").And.Contain("@LockMode = N'Exclusive'").And.Contain("@LockOwner = N'Transaction'");
        db.Executed[1].Parameters["Resource"].Should().Be("rental-vehicle:7:42");

        // The decision and the write are the same statement: still a draft, and nothing blocking overlaps.
        statements[2].Should().StartWith("UPDATE b SET b.Status = @Confirmed");
        statements[2].Should().Contain("b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0 AND b.Status = @Draft");
        statements[2].Should().Contain("AND NOT EXISTS ( SELECT 1 FROM RentalBookings o WHERE o.TenantId = b.TenantId AND o.VehicleId = b.VehicleId");
        statements[2].Should().Contain("o.Id <> b.Id");
        statements[2].Should().Contain("o.StartAt < b.EndAt AND CASE WHEN").And.Contain("END > b.StartAt");
        db.Executed[2].Parameters["TenantId"].Should().Be(Tenant);
        db.Executed[2].Parameters["Draft"].Should().Be("Draft");
        db.Executed[2].Parameters["Confirmed"].Should().Be("Confirmed");
        db.Executed[2].Parameters.Values.Should().Contain("PickedUp", "a picked-up booking blocks as well as a confirmed one");
    }

    [Fact]
    public async Task Confirm_reports_the_vehicle_as_taken_when_the_draft_is_untouched_by_the_guarded_write()
    {
        var db = Db(rowsUpdated: 0, statusAfter: RentalBookingStatuses.Draft);

        (await new RentalRepository(db).ConfirmBookingAsync(BookingId, Tenant))
            .Should().Be(RentalWriteOutcome.VehicleUnavailable);
        db.Commits.Should().Be(1);
    }

    [Theory]
    [InlineData(RentalBookingStatuses.Cancelled)]
    [InlineData(RentalBookingStatuses.Confirmed)]
    public async Task Confirm_reports_a_wrong_status_when_the_booking_is_no_longer_a_draft(string statusNow)
    {
        var db = Db(rowsUpdated: 0, statusAfter: statusNow);

        (await new RentalRepository(db).ConfirmBookingAsync(BookingId, Tenant))
            .Should().Be(RentalWriteOutcome.WrongStatus);
    }

    [Fact]
    public async Task A_booking_of_another_company_is_not_locked_and_not_written()
    {
        var db = Db(vehicleId: null);

        (await new RentalRepository(db).ConfirmBookingAsync(BookingId, Tenant)).Should().Be(RentalWriteOutcome.WrongStatus);
        db.Executed.Should().ContainSingle().Which.Parameters["TenantId"].Should().Be(Tenant);
        db.Commits.Should().Be(0);
    }

    [Fact]
    public async Task A_lock_that_cannot_be_taken_in_time_is_a_conflict_and_nothing_is_written()
    {
        var db = Db(lockResult: -1);

        var act = () => new RentalRepository(db).ConfirmBookingAsync(BookingId, Tenant);

        await act.Should().ThrowAsync<ConflictException>();
        db.Executed.Should().NotContain(e => e.Sql.Contains("UPDATE"));
        db.Commits.Should().Be(0);
    }

    [Fact]
    public async Task Reschedule_checks_the_new_period_and_writes_in_one_statement_under_the_same_lock()
    {
        var db = Db();
        var start = new DateTime(2026, 2, 1, 9, 0, 0, DateTimeKind.Utc);

        var outcome = await new RentalRepository(db).UpdateBookingScheduleAsync(
            BookingId, Tenant, start, start.AddDays(2), null, null, null);

        outcome.Should().Be(RentalWriteOutcome.Done);
        db.InTransaction.Should().OnlyContain(inTransaction => inTransaction);
        db.Executed[1].Parameters["Resource"].Should().Be("rental-vehicle:7:42");
        var update = Flat(db.Executed[2].Sql);
        update.Should().Contain("b.Status IN (N'Draft', N'Confirmed')");
        update.Should().Contain("AND NOT EXISTS ( SELECT 1 FROM RentalBookings o WHERE o.TenantId = b.TenantId AND o.VehicleId = b.VehicleId");
        update.Should().Contain("o.Id <> b.Id");
        update.Should().Contain("o.StartAt < @EndAt AND CASE WHEN").And.Contain("END > @StartAt");
        db.Commits.Should().Be(1);
    }

    [Fact]
    public async Task Reschedule_into_a_taken_period_changes_nothing_and_says_so()
    {
        var db = Db(rowsUpdated: 0, statusAfter: RentalBookingStatuses.Confirmed);

        (await new RentalRepository(db).UpdateBookingScheduleAsync(
            BookingId, Tenant, DateTime.UtcNow, DateTime.UtcNow.AddDays(1), null, null, null))
            .Should().Be(RentalWriteOutcome.VehicleUnavailable);
    }

    [Fact]
    public async Task Cancel_writes_only_over_a_draft_or_confirmed_booking_of_this_company()
    {
        var db = Db(rowsUpdated: 0);

        (await new RentalRepository(db).CancelBookingAsync(BookingId, Tenant)).Should().BeFalse();

        var (sql, parameters) = db.Executed.Should().ContainSingle().Subject;
        Flat(sql).Should().Contain("WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND Status IN (N'Draft', N'Confirmed')");
        parameters["TenantId"].Should().Be(Tenant);
        parameters["Cancelled"].Should().Be("Cancelled");
    }

    // ── Handlers: what the user is told ─────────────────────────────────────

    private static RentalBookingDetailDto Booking(string status) => new(
        BookingId, "RNT-7-00005", 3, "Test Customer", null, Vehicle, "Corolla", "ABC-123", null, 11,
        RentalRateTypes.Daily, 1000m, new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc),
        new DateTime(2026, 1, 3, 10, 0, 0, DateTimeKind.Utc), null, null, 0m, 2000m, 0m, 0m, 0m, 0m, null,
        status, RentalDepositStatuses.Pending, "Unpaid", 0m, null, null, null, null, null, null, null, null, null,
        null, null, null, null, null, null, DateTime.UtcNow);

    private static (Mock<IRentalRepository> Repository, ITenantContext Tenant) Handlers(string status)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(Tenant);
        var repository = new Mock<IRentalRepository>();
        repository.Setup(r => r.GetBookingByIdAsync(BookingId, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Booking(status));
        return (repository, tenant.Object);
    }

    [Theory]
    [InlineData(RentalWriteOutcome.Done, true, "Rental confirmed.")]
    [InlineData(RentalWriteOutcome.VehicleUnavailable, false, "Vehicle is no longer available for this period.")]
    [InlineData(RentalWriteOutcome.WrongStatus, false, "Only draft rentals can be confirmed.")]
    public async Task Confirm_tells_the_user_what_the_atomic_write_decided(RentalWriteOutcome outcome, bool success, string message)
    {
        var (repository, tenant) = Handlers(RentalBookingStatuses.Draft);
        repository.Setup(r => r.ConfirmBookingAsync(BookingId, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(outcome);

        var result = await new ConfirmRentalBookingCommandHandler(repository.Object, tenant)
            .Handle(new ConfirmRentalBookingCommand(BookingId), CancellationToken.None);

        result.Success.Should().Be(success);
        result.Message.Should().Be(message);
        // No separate availability read ahead of the write: that gap was the race.
        repository.Verify(r => r.HasOverlappingBookingAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(RentalWriteOutcome.Done, true)]
    [InlineData(RentalWriteOutcome.VehicleUnavailable, false)]
    [InlineData(RentalWriteOutcome.WrongStatus, false)]
    public async Task Reschedule_succeeds_only_when_the_atomic_write_did(RentalWriteOutcome outcome, bool success)
    {
        var (repository, tenant) = Handlers(RentalBookingStatuses.Confirmed);
        var start = new DateTime(2026, 2, 1, 9, 0, 0, DateTimeKind.Utc);
        repository.Setup(r => r.UpdateBookingScheduleAsync(
                BookingId, Tenant, start, start.AddDays(1), null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);

        var result = await new UpdateRentalBookingCommandHandler(repository.Object, tenant)
            .Handle(new UpdateRentalBookingCommand(BookingId, new UpdateRentalBookingDto(start, start.AddDays(1))), CancellationToken.None);

        result.Success.Should().Be(success);
        if (outcome == RentalWriteOutcome.VehicleUnavailable)
            result.Message.Should().Be("Vehicle is not available for the selected period.");
    }

    [Fact]
    public async Task Cancel_fails_when_the_booking_was_picked_up_between_the_read_and_the_write()
    {
        var (repository, tenant) = Handlers(RentalBookingStatuses.Confirmed);
        repository.Setup(r => r.CancelBookingAsync(BookingId, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await new CancelRentalBookingCommandHandler(repository.Object, tenant)
            .Handle(new CancelRentalBookingCommand(BookingId), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Message.Should().Be("This rental cannot be cancelled.");
    }
}
