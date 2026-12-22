namespace SheikhTravelSystem.Application.Features.Rentals;

/// <summary>
/// Sizes of the rental text columns, as created by VehicleRentalModuleMigration. The validators reject longer
/// input with a field message; without a rule SQL Server refuses the write and the caller sees HTTP 500.
/// Change a number here only together with the column.
/// </summary>
public static class RentalFieldLimits
{
    /// <summary>RentalRates.Currency NVARCHAR(10).</summary>
    public const int Currency = 10;

    /// <summary>RentalRates.Notes NVARCHAR(500).</summary>
    public const int RateNotes = 500;

    /// <summary>RentalBookings.PickupLocation / ReturnLocation NVARCHAR(200).</summary>
    public const int Location = 200;

    /// <summary>RentalBookings.Notes / PickupNotes / ReturnNotes / DamageNotes NVARCHAR(1000).</summary>
    public const int BookingNotes = 1000;

    /// <summary>RentalBookings.PickupFuelLevel / ReturnFuelLevel NVARCHAR(40).</summary>
    public const int FuelLevel = 40;

    /// <summary>
    /// RentalPayments.TransactionReference NVARCHAR(200); the latest one is copied to
    /// RentalBookings.PaymentReference, also NVARCHAR(200).
    /// </summary>
    public const int PaymentReference = 200;

    /// <summary>RentalPayments.Notes NVARCHAR(500).</summary>
    public const int PaymentNotes = 500;

    /// <summary>Largest page size a rental list may be asked for (the ERP uses 20 and 50).</summary>
    public const int MaxPageSize = 200;

    /// <summary>Highest page number accepted, so the row offset (page × page size) always fits an INT.</summary>
    public const int MaxPage = 1_000_000;

    public static string TooLong(string label, int max) => $"{label} must be {max} characters or fewer.";

    public static readonly string PageMessage = $"Page must be between 1 and {MaxPage}.";
    public static readonly string PageSizeMessage = $"Page size must be between 1 and {MaxPageSize}.";
}
