using FluentAssertions;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H1 (VR-005): a rate of zero could be saved and priced bookings at zero. The amount must be above zero
/// for a new rate and for an active one; a deposit of zero stays valid ("no deposit"); text must fit its column.
/// </summary>
public class RentalRateValidatorTests
{
    private static readonly CreateRentalRateCommandValidator Create = new();
    private static readonly UpdateRentalRateCommandValidator Update = new();

    private static CreateRentalRateCommand NewRate(
        decimal amount = 5000m, decimal deposit = 0m, string currency = "PKR", string? notes = null)
        => new(new CreateRentalRateDto(null, RentalRateTypes.Daily, amount, deposit, currency, notes));

    private static UpdateRentalRateCommand ExistingRate(
        decimal amount, bool isActive, decimal deposit = 0m, string currency = "PKR", string? notes = null)
        => new(11, new UpdateRentalRateDto(null, RentalRateTypes.Daily, amount, deposit, currency, isActive, notes));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_new_rate_of_zero_or_less_is_refused_with_a_clear_message(decimal amount)
    {
        var result = Create.Validate(NewRate(amount));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Rate amount must be greater than zero.");
    }

    [Fact]
    public void The_smallest_positive_amount_is_accepted()
        => Create.Validate(NewRate(0.01m)).IsValid.Should().BeTrue();

    [Fact]
    public void A_deposit_of_zero_means_no_deposit_and_is_accepted()
        => Create.Validate(NewRate(deposit: 0m)).IsValid.Should().BeTrue();

    [Fact]
    public void A_negative_deposit_is_refused()
    {
        Create.Validate(NewRate(deposit: -1m)).IsValid.Should().BeFalse();
        Update.Validate(ExistingRate(5000m, isActive: true, deposit: -1m)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void An_active_rate_cannot_be_updated_to_zero()
    {
        var result = Update.Validate(ExistingRate(0m, isActive: true));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Rate amount must be greater than zero.");
    }

    [Fact]
    public void A_zero_rate_saved_before_the_rule_can_still_be_deactivated()
        => Update.Validate(ExistingRate(0m, isActive: false)).IsValid.Should().BeTrue();

    [Fact]
    public void A_negative_amount_is_refused_even_while_deactivating()
        => Update.Validate(ExistingRate(-5m, isActive: false)).IsValid.Should().BeFalse();

    [Fact]
    public void Currency_and_notes_must_fit_their_columns()
    {
        var currencyAtLimit = new string('X', RentalFieldLimits.Currency);
        var notesAtLimit = new string('n', RentalFieldLimits.RateNotes);

        Create.Validate(NewRate(currency: currencyAtLimit, notes: notesAtLimit)).IsValid.Should().BeTrue();
        Update.Validate(ExistingRate(5000m, true, currency: currencyAtLimit, notes: notesAtLimit)).IsValid.Should().BeTrue();

        Create.Validate(NewRate(currency: currencyAtLimit + "X")).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Currency must be 10 characters or fewer.");
        Create.Validate(NewRate(notes: notesAtLimit + "n")).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Notes must be 500 characters or fewer.");
        Update.Validate(ExistingRate(5000m, true, currency: currencyAtLimit + "X")).IsValid.Should().BeFalse();
        Update.Validate(ExistingRate(5000m, true, notes: notesAtLimit + "n")).IsValid.Should().BeFalse();
    }
}
