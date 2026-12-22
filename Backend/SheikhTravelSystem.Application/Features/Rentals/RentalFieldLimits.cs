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
}
