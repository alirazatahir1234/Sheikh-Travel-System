using FluentAssertions;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;
using static SheikhTravelSystem.Application.Features.CargoClearance.DTOs.CargoShipmentStatus;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoShipmentStatusRulesTests
{
    public static TheoryData<CargoShipmentStatus> Every()
    {
        var data = new TheoryData<CargoShipmentStatus>();
        foreach (var s in Enum.GetValues<CargoShipmentStatus>()) data.Add(s);
        return data;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void Nothing_leaves_delivered_or_cancelled(CargoShipmentStatus to)
    {
        CargoShipmentStatusRules.CanMove(Delivered, to).Should().BeFalse();
        CargoShipmentStatusRules.CanMove(Cancelled, to).Should().BeFalse();
    }

    [Theory]
    [InlineData(BookingConfirmed, InTransit)]
    [InlineData(InTransit, DocumentsPending)]      // papers are often completed on the way
    [InlineData(DutyPending, Examination)]
    [InlineData(BookingConfirmed, CargoReleased)]  // goods that need no customs
    [InlineData(CargoReleased, OutForDelivery)]
    [InlineData(CargoReleased, Delivered)]         // collected at the warehouse
    [InlineData(OutForDelivery, DeliveryPending)]  // nobody at the address
    [InlineData(OutForDelivery, Delivered)]
    [InlineData(InTransit, InTransit)]             // a new location, same status
    [InlineData(Arrived, OnHold)]
    [InlineData(OutForDelivery, Cancelled)]
    public void Everyday_moves_are_allowed(CargoShipmentStatus from, CargoShipmentStatus to)
        => CargoShipmentStatusRules.CanMove(from, to).Should().BeTrue();

    [Theory]
    [InlineData(BookingConfirmed, Delivered)]
    [InlineData(DutyPending, OutForDelivery)]
    [InlineData(CustomsApproved, Delivered)]
    [InlineData(OutForDelivery, UnderAssessment)]
    [InlineData(CargoReleased, DutyPending)]
    [InlineData(OnHold, Delivered)]
    [InlineData(OnHold, CargoReleased)]
    public void Steps_cannot_be_skipped_or_undone_across_the_release(CargoShipmentStatus from, CargoShipmentStatus to)
        => CargoShipmentStatusRules.CanMove(from, to).Should().BeFalse();

    [Fact]
    public void Release_is_needed_from_released_to_delivered_and_for_nothing_earlier()
        => Enum.GetValues<CargoShipmentStatus>().Where(CargoShipmentStatusRules.NeedsRelease)
            .Should().BeEquivalentTo([CargoReleased, DeliveryPending, OutForDelivery, Delivered]);
}
