using FluentAssertions;
using FluentValidation;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Application.Features.Rentals.Queries;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H2: a discount larger than the rental charge was accepted — the total was silently cut to 0 and the
/// oversized discount stored. It is now refused on create and in the quote; a 100% discount stays allowed.
/// </summary>
public class RentalDiscountRuleTests
{
    private const int Tenant = 7;
    private const int Customer = 3;
    private const int Vehicle = 42;
    private const string Refusal = "Discount cannot be more than the rental charge.";

    // Daily rate 1,000 for two days: a rental charge of 2,000.
    private static readonly DateTime Start = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = Start.AddDays(2);

    private readonly Mock<IRentalRepository> _repository = new();
    private readonly Mock<ITenantContext> _tenant = new();

    public RentalDiscountRuleTests()
    {
        _tenant.Setup(t => t.GetRequiredTenantId()).Returns(Tenant);
        _repository.Setup(r => r.CustomerExistsAsync(Customer, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.VehicleExistsAsync(Vehicle, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.FindBestRateAsync(Tenant, Vehicle, RentalRateTypes.Daily, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RentalRateDto(11, null, null, null, RentalRateTypes.Daily, 1000m, 500m, "PKR", true, null));
        _repository.Setup(r => r.GetVehicleSnapshotAsync(Vehicle, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(("Corolla", "ABC-123", "Sedan"));
        _repository.Setup(r => r.GetCustomerNameAsync(Customer, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync("Test Customer");
        _repository.Setup(r => r.NextRentalNumberAsync(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync("RNT-7-00001");
        _repository.Setup(r => r.CreateBookingAsync(
                Tenant, It.IsAny<CreateRentalBookingDto>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(99);
    }

    private CreateRentalBookingCommandHandler CreateHandler()
        => new(_repository.Object, _tenant.Object, Mock.Of<ICurrentUserService>());

    private static CreateRentalBookingCommand Booking(
        decimal? discount = null, decimal? total = null, decimal? deposit = null)
        => new(new CreateRentalBookingDto(
            Customer, Vehicle, null, RentalRateTypes.Daily, Start, End,
            DiscountAmount: discount, TotalAmount: total, DepositAmount: deposit));

    private void VerifyCreatedWithTotal(decimal total)
        => _repository.Verify(r => r.CreateBookingAsync(
            Tenant, It.IsAny<CreateRentalBookingDto>(), "RNT-7-00001", total, It.IsAny<decimal>(),
            1000m, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);

    private void VerifyNothingCreated()
        => _repository.Verify(r => r.CreateBookingAsync(
            It.IsAny<int>(), It.IsAny<CreateRentalBookingDto>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
            It.IsAny<decimal>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);

    // ── Create ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_discount_above_the_rental_charge_is_refused_and_no_booking_is_written()
    {
        var act = () => CreateHandler().Handle(Booking(discount: 2000.01m), CancellationToken.None);

        var refused = await act.Should().ThrowAsync<ValidationException>();
        refused.Which.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(Refusal);
        refused.Which.Errors.Single().PropertyName.Should().Be("DiscountAmount");
        VerifyNothingCreated();
    }

    [Fact]
    public async Task A_full_discount_is_allowed_and_the_total_is_zero()
    {
        var result = await CreateHandler().Handle(Booking(discount: 2000m), CancellationToken.None);

        result.Success.Should().BeTrue();
        VerifyCreatedWithTotal(0m);
    }

    [Fact]
    public async Task A_partial_discount_is_taken_off_the_charge()
    {
        var result = await CreateHandler().Handle(Booking(discount: 500m), CancellationToken.None);

        result.Success.Should().BeTrue();
        VerifyCreatedWithTotal(1500m);
    }

    [Fact]
    public async Task The_rule_also_holds_against_a_total_sent_by_the_caller()
    {
        var act = () => CreateHandler().Handle(Booking(discount: 1300m, total: 1200m), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(Refusal);
        VerifyNothingCreated();
    }

    // ── Quote: the preview refuses what the save would refuse ───────────────

    private QuoteRentalQueryHandler QuoteHandler() => new(_repository.Object, _tenant.Object);

    [Fact]
    public async Task The_quote_refuses_a_discount_above_the_charge_with_the_same_message()
    {
        var act = () => QuoteHandler().Handle(
            new QuoteRentalQuery(Vehicle, RentalRateTypes.Daily, Start, End, DiscountAmount: 2001m), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(Refusal);
    }

    [Fact]
    public async Task The_quote_allows_a_full_discount()
    {
        var result = await QuoteHandler().Handle(
            new QuoteRentalQuery(Vehicle, RentalRateTypes.Daily, Start, End, DiscountAmount: 2000m), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data!.BaseCharge.Should().Be(2000m);
        result.Data.DiscountAmount.Should().Be(2000m);
        result.Data.EstimatedTotal.Should().Be(0m);
    }

    // ── Validators: the amounts a caller may send ───────────────────────────

    [Fact]
    public void Negative_discount_total_and_deposit_are_refused_with_field_messages()
    {
        var validator = new CreateRentalBookingCommandValidator();

        validator.Validate(Booking(discount: -1m)).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Discount cannot be negative.");
        validator.Validate(Booking(total: -0.01m)).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Total amount cannot be negative.");
        validator.Validate(Booking(deposit: -500m)).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Deposit cannot be negative.");
        new QuoteRentalQueryValidator()
            .Validate(new QuoteRentalQuery(Vehicle, RentalRateTypes.Daily, Start, End, DiscountAmount: -1m))
            .Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Discount cannot be negative.");
    }

    [Fact]
    public void Zero_and_omitted_amounts_stay_valid()
    {
        var validator = new CreateRentalBookingCommandValidator();

        validator.Validate(Booking()).IsValid.Should().BeTrue();
        validator.Validate(Booking(discount: 0m, total: 0m, deposit: 0m)).IsValid.Should().BeTrue();
    }
}
