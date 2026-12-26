using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance;

/// <summary>
/// Which status a customs shipment may move to, in one place. Documents, transit and customs steps overlap in
/// practice (papers are often completed while the goods are in transit), so they may be set in any order. What is
/// fixed: goods leave customs only once, delivery follows release, and Delivered and Cancelled are final.
/// </summary>
public static class CargoShipmentStatusRules
{
    private static readonly CargoShipmentStatus[] BeforeRelease =
    [
        CargoShipmentStatus.BookingConfirmed,
        CargoShipmentStatus.DocumentsPending,
        CargoShipmentStatus.DocumentsVerified,
        CargoShipmentStatus.InTransit,
        CargoShipmentStatus.Arrived,
        CargoShipmentStatus.UnderAssessment,
        CargoShipmentStatus.DutyPending,
        CargoShipmentStatus.Examination,
        CargoShipmentStatus.CustomsApproved
    ];

    private static readonly CargoShipmentStatus[] AfterRelease =
    [
        CargoShipmentStatus.CargoReleased,
        CargoShipmentStatus.DeliveryPending,
        CargoShipmentStatus.OutForDelivery
    ];

    public static bool IsFinal(CargoShipmentStatus status)
        => status is CargoShipmentStatus.Delivered or CargoShipmentStatus.Cancelled;

    /// <summary>True for a status the goods can only have once customs has let them go.</summary>
    public static bool NeedsRelease(CargoShipmentStatus status)
        => AfterRelease.Contains(status) || status == CargoShipmentStatus.Delivered;

    /// <param name="from">The current status; for a shipment on hold, the status it had before the hold.</param>
    /// <param name="to">The status asked for.</param>
    public static bool CanMove(CargoShipmentStatus from, CargoShipmentStatus to)
    {
        if (IsFinal(from)) return false;
        // The same status again is a note or a new location, not a move.
        if (from == to) return true;
        if (to is CargoShipmentStatus.OnHold or CargoShipmentStatus.Cancelled) return true;
        // A hold with no recorded earlier status can only go back to the steps before release.
        if (from is CargoShipmentStatus.Draft or CargoShipmentStatus.OnHold) return BeforeRelease.Contains(to);
        if (BeforeRelease.Contains(from))
            return BeforeRelease.Contains(to) || to == CargoShipmentStatus.CargoReleased;
        return AfterRelease.Contains(to) || to == CargoShipmentStatus.Delivered;
    }
}
