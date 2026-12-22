namespace SheikhTravelSystem.Application.Features.Rentals;

/// <summary>
/// The answer of a rental write that checks the vehicle's availability and changes the booking in one
/// atomic step (confirm, reschedule).
/// </summary>
public enum RentalWriteOutcome
{
    /// <summary>The booking was changed.</summary>
    Done,

    /// <summary>The booking is missing or no longer in a status that allows the change.</summary>
    WrongStatus,

    /// <summary>Another confirmed or picked-up booking occupies the vehicle in that period.</summary>
    VehicleUnavailable
}
