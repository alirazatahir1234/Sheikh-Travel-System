using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Application.Features.CargoTransport.Commands;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;

namespace SheikhTravelSystem.Tests.CargoClearance;

public sealed class CargoTransportRulesTests
{
    private static readonly DateTime Now = new(2027, 1, 5, 6, 2, 0, DateTimeKind.Utc);
    private static readonly BiltyInput Good = new(1, 2, "Sample goods", "Carton", 5, 100m, null, null, 0m, FreightTerm.Paid);

    private static CargoPositionDto At(double lat, double lng, int minutesOld = 1) => new() { Latitude = lat, Longitude = lng, FixAt = Now.AddMinutes(-minutesOld) };

    [Fact]
    public void Lahore_to_Karachi_takes_a_truck_about_a_day_not_three_hours()
    {
        var (km, at) = CargoArrival.Estimate(At(31.5204, 74.3587), 24.8607, 67.0011, null, hasLeft: true, Now);

        km.Should().BeInRange(1250, 1400);
        (at!.Value - Now).TotalHours.Should().BeInRange(24, 29);
        (at.Value.Minute % 5).Should().Be(0, "an estimate must not look like a timetable");
    }

    [Fact]
    public void A_known_road_replaces_the_guess_but_a_truck_is_never_faster_than_fifty()
    {
        var route = new CargoRoute(Now, Km: 1210, Minutes: 780, StraightKm: 1020);   // 93 km/h: a car's time
        var (km, at) = CargoArrival.Estimate(At(31.5204, 74.3587), 24.8607, 67.0011, route, hasLeft: true, Now);

        km.Should().BeInRange(1200, 1230);
        (at!.Value - Now).TotalHours.Should().BeInRange(24, 25);
    }

    [Fact]
    public void No_arrival_time_is_invented()
    {
        CargoArrival.Estimate(null, 24.8, 67.0, null, true, Now).Should().Be((null, null));
        CargoArrival.Estimate(At(31.5, 74.3), null, null, null, true, Now).Should().Be((null, null), "the place was typed, not chosen");
        CargoArrival.Estimate(At(31.5, 74.3), 24.8, 67.0, null, hasLeft: false, Now).ExpectedAt.Should().BeNull("it has not left yet");
        CargoArrival.Estimate(At(31.5, 74.3, minutesOld: 31), 24.8, 67.0, null, true, Now).ExpectedAt.Should().BeNull("the position is old");
    }

    [Fact]
    public void A_bilty_needs_two_different_people_goods_packages_and_weight()
    {
        var rules = new BiltyInputValidator();
        rules.Validate(Good).IsValid.Should().BeTrue();
        foreach (var bad in new[]
                 {
                     Good with { SenderId = 0 }, Good with { ReceiverId = 1 }, Good with { Goods = " " }, Good with { PackageCount = 0 },
                     Good with { PackageCount = 5001 }, Good with { WeightKg = 0 }, Good with { Freight = -1 }, Good with { CurrencyCode = "RUPEE" },
                     Good with { PaymentTerm = (FreightTerm)9 }
                 })
            rules.Validate(bad).IsValid.Should().BeFalse(bad.ToString());
    }

    [Fact]
    public void Delivered_needs_a_name_cancel_needs_a_reason_and_loading_needs_goods()
    {
        new DeliverBiltyCommandValidator().Validate(new DeliverBiltyCommand(1, " ", null, null)).IsValid.Should().BeFalse();
        new DeliverBiltyCommandValidator().Validate(new DeliverBiltyCommand(1, "Sample Receiver", null, null)).IsValid.Should().BeTrue();
        new CancelBiltyCommandValidator().Validate(new CancelBiltyCommand(1, "")).IsValid.Should().BeFalse();
        new CreateCargoLoadCommandValidator().Validate(new CreateCargoLoadCommand(Guid.NewGuid(), 1, [])).IsValid.Should().BeFalse();
        new CreateCargoLoadCommandValidator().Validate(new CreateCargoLoadCommand(Guid.NewGuid(), 1, [1], 0)).IsValid.Should().BeFalse();
        new CreateCargoPartyCommandValidator().Validate(new CreateCargoPartyCommand("Sample", null, "Lahore", null, null, 31.5, null)).IsValid.Should().BeFalse();
        new UnloadCargoCommandValidator().Validate(new UnloadCargoCommand(1, [1], "")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void A_vehicle_needs_a_number_a_type_and_a_weight_and_a_driver_needs_a_name()
    {
        var good = new CargoVehicleInput("own 7733", "Truck", 5_000m, new CargoDriver("Sample Driver", "0300 0000001"));
        var rules = new CreateCargoVehicleCommandValidator();
        rules.Validate(new CreateCargoVehicleCommand(good)).IsValid.Should().BeTrue();
        rules.Validate(new CreateCargoVehicleCommand(good with { Driver = null })).IsValid.Should().BeTrue();
        foreach (var bad in new[]
                 {
                     good with { Plate = "" }, good with { Plate = " - " }, good with { Plate = null! }, good with { Plate = new string('9', 21) }, good with { Plate = "<b>" },
                     good with { VehicleType = " " }, good with { PayloadKg = 0 }, good with { PayloadKg = 200_001 },
                     good with { Driver = new CargoDriver(" ", "0300 0000001") }, good with { Driver = new CargoDriver("Sample Driver", "call me") }
                 })
            rules.Validate(new CreateCargoVehicleCommand(bad)).IsValid.Should().BeFalse(bad.ToString());
        new CreateCargoLoadCommandValidator().Validate(new CreateCargoLoadCommand(Guid.NewGuid(), 1, [1], null, new CargoDriver("", null))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void A_dispatcher_gets_bilties_and_loading_but_no_customs_and_no_finance()
    {
        var grants = ModulePermissionGrants.GrantsFor([TenantModuleCatalog.CargoClearanceModuleCode]).ToDictionary(g => g.Role, g => g.Codes);

        grants["DISPATCHER"].Should().BeEquivalentTo(CargoTransportPermissions.All);
        grants["TENANT_ADMIN"].Should().Contain(CargoClearancePermissions.FinanceManage).And.Contain(CargoTransportPermissions.All);
        ModulePermissionGrants.GrantsFor([TenantModuleCatalog.RentalModuleCode]).Select(g => g.Role).Should().BeEquivalentTo(ModulePermissionGrants.Roles);
        ModulePermissionGrants.GrantsFor(["FLEET"]).Should().BeEmpty();
    }
}
