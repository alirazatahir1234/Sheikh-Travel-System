using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.CustomerPortal;

/// <summary>
/// When a portal customer may see the vehicle of their booking live. Outside this window the vehicle may be
/// serving other customers, so its position is not theirs to see.
/// </summary>
public static class PortalTrackingWindow
{
    public static readonly TimeSpan BeforePickup = TimeSpan.FromHours(2);

    /// <summary>For a late driver. Closes the window on a confirmed booking that nobody ever started.</summary>
    public static readonly TimeSpan AfterPickup = TimeSpan.FromHours(3);

    public static bool IsOpen(BookingStatus status, DateTime pickupUtc, DateTime utcNow) => status switch
    {
        BookingStatus.Started => true,
        BookingStatus.Confirmed => utcNow >= pickupUtc - BeforePickup && utcNow <= pickupUtc + AfterPickup,
        _ => false
    };
}
