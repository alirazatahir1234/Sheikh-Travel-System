using System.Data;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H-X4: the rental number was read (highest booking id + 1) and the booking inserted later on another
/// connection, so two bookings created at the same moment in one company took the same number and the second
/// insert failed on the unique key (HTTP 500). Number and insert are now one transaction under a per-company
/// lock. The parallel case runs against SQL Server in RentalNumberAssignmentLiveSqlTests.
/// </summary>
public class RentalNumberAssignmentTests
{
    private const int Tenant = 7;
    private static readonly DateTime Start = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private static CreateRentalBookingDto Dto(string? agreement = null)
        => new(3, 42, 11, RentalRateTypes.Daily, Start, Start.AddDays(2), AgreementText: agreement);

    private static ScriptedRentalDb Db(int lockResult = 0, int highestBookingId = 10, int newId = 31)
        => new(sql =>
        {
            if (sql.Contains("sp_getapplock")) return ScriptedRentalDb.Scalar(lockResult);
            if (sql.Contains("MAX(Id)")) return ScriptedRentalDb.Scalar(highestBookingId + 1);
            if (sql.Contains("INSERT INTO RentalBookings")) return ScriptedRentalDb.Scalar(newId);
            return null;
        });

    [Fact]
    public async Task The_number_is_read_and_the_booking_inserted_in_one_transaction_under_the_companys_lock()
    {
        var db = Db();

        var id = await new RentalRepository(db).CreateBookingAsync(
            Tenant, Dto(), 2000m, 500m, 1000m, "Sedan", number => $"Agreement for {number}", createdBy: 9);

        id.Should().Be(31);
        db.TransactionsBegun.Should().Be(1);
        db.Commits.Should().Be(1);
        db.InTransaction.Should().OnlyContain(inTransaction => inTransaction);

        db.Executed.Should().HaveCount(3);
        db.Executed[0].Sql.Should().Contain("sp_getapplock").And.Contain("@LockOwner = N'Transaction'");
        db.Executed[0].Parameters["Resource"].Should().Be("rental-number:7");
        db.Executed[1].Sql.Should().Contain("FROM RentalBookings WHERE TenantId = @TenantId");
        db.Executed[1].Parameters["TenantId"].Should().Be(Tenant);

        var insert = db.Executed[2];
        insert.Sql.Should().Contain("INSERT INTO RentalBookings");
        insert.Parameters["TenantId"].Should().Be(Tenant);
        insert.Parameters["RentalNumber"].Should().Be("RNT-7-00011");
        // The stored agreement quotes the number the booking really got.
        insert.Parameters["AgreementText"].Should().Be("Agreement for RNT-7-00011");
        insert.Parameters["Status"].Should().Be("Draft");
        insert.Parameters["TotalAmount"].Should().Be(2000m);
    }

    [Fact]
    public async Task A_lock_that_cannot_be_taken_in_time_is_a_conflict_and_nothing_is_inserted()
    {
        var db = Db(lockResult: -1);

        var act = () => new RentalRepository(db).CreateBookingAsync(Tenant, Dto(), 2000m, 0m, 1000m, null, _ => null, null);

        await act.Should().ThrowAsync<ConflictException>();
        db.Executed.Should().ContainSingle();
        db.Commits.Should().Be(0);
    }

    // ── Handler: the agreement is written for the number the repository assigns ──

    private static async Task<Func<string, string?>> CapturedAgreementAsync(string? agreementSentByCaller)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(Tenant);
        var repository = new Mock<IRentalRepository>();
        repository.Setup(r => r.CustomerExistsAsync(3, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        repository.Setup(r => r.VehicleExistsAsync(42, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        repository.Setup(r => r.GetRateByIdAsync(11, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RentalRateDto(11, null, null, null, RentalRateTypes.Daily, 1000m, 0m, "PKR", true, null));
        repository.Setup(r => r.GetVehicleSnapshotAsync(42, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(("Corolla", "ABC-123", "Sedan"));
        repository.Setup(r => r.GetCustomerNameAsync(3, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync("Test Customer");
        Func<string, string?>? captured = null;
        repository.Setup(r => r.CreateBookingAsync(
                Tenant, It.IsAny<CreateRentalBookingDto>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<string?>(), It.IsAny<Func<string, string?>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Callback((int _, CreateRentalBookingDto _, decimal _, decimal _, decimal _, string? _, Func<string, string?> agreement, int? _, CancellationToken _)
                => captured = agreement)
            .ReturnsAsync(31);

        var result = await new CreateRentalBookingCommandHandler(repository.Object, tenant.Object, Mock.Of<ICurrentUserService>())
            .Handle(new CreateRentalBookingCommand(Dto(agreementSentByCaller)), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().Be(31);
        return captured!;
    }

    [Fact]
    public async Task The_default_agreement_quotes_whatever_number_the_repository_assigns()
    {
        var agreementFor = await CapturedAgreementAsync(agreementSentByCaller: null);

        agreementFor("RNT-7-00011").Should().Contain("Rental: RNT-7-00011").And.Contain("Hirer: Test Customer").And.Contain("Corolla (ABC-123)");
        agreementFor("RNT-7-00012").Should().Contain("Rental: RNT-7-00012");
    }

    [Fact]
    public async Task An_agreement_sent_by_the_caller_is_stored_as_sent()
    {
        var agreementFor = await CapturedAgreementAsync("Custom terms.");

        agreementFor("RNT-7-00011").Should().Be("Custom terms.");
    }
}
