using FluentAssertions;
using FluentValidation.Results;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Application.Features.Rentals.Queries;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H-X6: text longer than its column, page 0 and page size 0 reached SQL Server and came back as HTTP 500,
/// and the page size had no ceiling. Each is now refused by a validator with a field message. The limits are
/// the column sizes of VehicleRentalModuleMigration, so a value at the limit — which a stored row may hold —
/// stays valid.
/// </summary>
public class RentalInputLimitValidatorTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = Start.AddDays(1);

    private static string Text(int length) => new('x', length);

    private static void ShouldRefuse(ValidationResult result, string message)
        => result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(message);

    [Fact]
    public void The_limits_are_the_column_sizes()
    {
        // VehicleRentalModuleMigration: a change here without the column (or the reverse) brings the 500 back.
        RentalFieldLimits.Location.Should().Be(200);
        RentalFieldLimits.BookingNotes.Should().Be(1000);
        RentalFieldLimits.FuelLevel.Should().Be(40);
        RentalFieldLimits.PaymentReference.Should().Be(200);
        RentalFieldLimits.PaymentNotes.Should().Be(500);
        RentalFieldLimits.Currency.Should().Be(10);
        RentalFieldLimits.RateNotes.Should().Be(500);
    }

    [Fact]
    public void Create_booking_text_must_fit_its_columns()
    {
        var validator = new CreateRentalBookingCommandValidator();
        CreateRentalBookingCommand With(string? pickup = null, string? ret = null, string? notes = null)
            => new(new CreateRentalBookingDto(3, 42, null, RentalRateTypes.Daily, Start, End, pickup, ret, Notes: notes));

        validator.Validate(With(Text(200), Text(200), Text(1000))).IsValid.Should().BeTrue();
        ShouldRefuse(validator.Validate(With(pickup: Text(201))), "Pickup location must be 200 characters or fewer.");
        ShouldRefuse(validator.Validate(With(ret: Text(201))), "Return location must be 200 characters or fewer.");
        ShouldRefuse(validator.Validate(With(notes: Text(1001))), "Notes must be 1000 characters or fewer.");
    }

    [Fact]
    public void Reschedule_text_must_fit_its_columns()
    {
        var validator = new UpdateRentalBookingCommandValidator();
        UpdateRentalBookingCommand With(string? pickup = null, string? ret = null, string? notes = null)
            => new(5, new UpdateRentalBookingDto(Start, End, pickup, ret, notes));

        validator.Validate(With(Text(200), Text(200), Text(1000))).IsValid.Should().BeTrue();
        ShouldRefuse(validator.Validate(With(pickup: Text(201))), "Pickup location must be 200 characters or fewer.");
        ShouldRefuse(validator.Validate(With(ret: Text(201))), "Return location must be 200 characters or fewer.");
        ShouldRefuse(validator.Validate(With(notes: Text(1001))), "Notes must be 1000 characters or fewer.");
    }

    [Fact]
    public void Pickup_text_must_fit_its_columns()
    {
        var validator = new PickupRentalCommandValidator();
        PickupRentalCommand With(string? fuel = null, string? notes = null) => new(5, new PickupRentalDto(12000, fuel, notes));

        validator.Validate(With()).IsValid.Should().BeTrue();
        validator.Validate(With(Text(40), Text(1000))).IsValid.Should().BeTrue();
        ShouldRefuse(validator.Validate(With(fuel: Text(41))), "Fuel level must be 40 characters or fewer.");
        ShouldRefuse(validator.Validate(With(notes: Text(1001))), "Notes must be 1000 characters or fewer.");
    }

    [Fact]
    public void Return_text_must_fit_its_columns()
    {
        var validator = new ReturnRentalCommandValidator();
        ReturnRentalCommand With(string? fuel = null, string? notes = null, string? damageNotes = null)
            => new(5, new ReturnRentalDto(12500, fuel, notes, 0m, damageNotes));

        validator.Validate(With(Text(40), Text(1000), Text(1000))).IsValid.Should().BeTrue();
        ShouldRefuse(validator.Validate(With(fuel: Text(41))), "Fuel level must be 40 characters or fewer.");
        ShouldRefuse(validator.Validate(With(notes: Text(1001))), "Notes must be 1000 characters or fewer.");
        ShouldRefuse(validator.Validate(With(damageNotes: Text(1001))), "Damage notes must be 1000 characters or fewer.");
    }

    [Fact]
    public void Payment_text_must_fit_its_columns()
    {
        var validator = new RecordRentalPaymentCommandValidator();
        RecordRentalPaymentCommand With(string? reference = null, string? notes = null)
            => new(5, new RecordRentalPaymentDto(1500m, "Cash", reference, notes));

        validator.Validate(With(Text(200), Text(500))).IsValid.Should().BeTrue();
        ShouldRefuse(validator.Validate(With(reference: Text(201))), "Reference must be 200 characters or fewer.");
        ShouldRefuse(validator.Validate(With(notes: Text(501))), "Notes must be 500 characters or fewer.");
    }

    [Theory]
    [InlineData(1, 20, true)]
    [InlineData(1, 1, true)]
    [InlineData(1, 200, true)]
    [InlineData(1_000_000, 200, true)]
    [InlineData(0, 20, false)]
    [InlineData(-1, 20, false)]
    [InlineData(1_000_001, 20, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, -5, false)]
    [InlineData(1, 201, false)]
    [InlineData(1, 10_000, false)]
    public void Paging_of_both_rental_lists_is_bounded(int page, int pageSize, bool valid)
    {
        new GetRentalBookingsQueryValidator().Validate(new GetRentalBookingsQuery(page, pageSize)).IsValid.Should().Be(valid);
        new GetRentalRatesQueryValidator().Validate(new GetRentalRatesQuery(page, pageSize)).IsValid.Should().Be(valid);
    }

    [Fact]
    public void A_refused_page_request_says_what_is_allowed()
    {
        ShouldRefuse(new GetRentalBookingsQueryValidator().Validate(new GetRentalBookingsQuery(Page: 0)),
            "Page must be between 1 and 1000000.");
        ShouldRefuse(new GetRentalRatesQueryValidator().Validate(new GetRentalRatesQuery(PageSize: 0)),
            "Page size must be between 1 and 200.");
    }

    [Fact]
    public void The_largest_accepted_page_keeps_the_row_offset_inside_an_int()
        => ((long)(RentalFieldLimits.MaxPage - 1) * RentalFieldLimits.MaxPageSize).Should().BeLessThan(int.MaxValue);
}
