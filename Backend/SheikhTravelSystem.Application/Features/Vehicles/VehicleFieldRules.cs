using FluentValidation;

namespace SheikhTravelSystem.Application.Features.Vehicles;

/// <summary>
/// Longest value each vehicle text field may hold. Every limit is at or below its Vehicles column,
/// so a value that passes validation can never hit a SQL truncation error (which was an HTTP 500).
/// Name and RegistrationNumber keep the API's long-standing 100 / 20; their columns are 200 / 50.
/// The ERP form mirrors these (VEHICLE_LIMITS in vehicle-form-drawer.component.ts).
/// </summary>
public static class VehicleFieldLimits
{
    public const int Name = 100;
    public const int RegistrationNumber = 20;
    public const int VehicleCode = 40;
    public const int Vin = 64;
    public const int Make = 100;
    public const int Model = 100;
    public const int Color = 40;
    public const int VehicleType = 60;
    public const int EngineNo = 80;
    public const int ChassisNo = 80;
    public const int PurchaseCurrencyCode = 10;

    /// <summary>CurrentMileage is DECIMAL(12,2): ten digits before the point.</summary>
    public const decimal MaxMileage = 9_999_999_999.99m;
}

/// <summary>
/// What vehicle text may contain. These are data-quality rules, not the XSS defence: every screen
/// still encodes on output. No field is rewritten here — a bad value is refused with a field message.
/// </summary>
internal static class VehicleFieldRules
{
    /// <summary>Free text: anything but &lt; and &gt; and control characters (tab, line break, NUL …).</summary>
    internal static bool IsPlainText(string? value)
        => value is null || !value.Any(c => c is '<' or '>' || char.IsControl(c));

    /// <summary>
    /// VIN / chassis / engine number: letters, digits, space, dash, slash and dot. No fixed length and no
    /// strict 17-character VIN — older and locally registered vehicles do not follow ISO 3779.
    /// </summary>
    internal static bool IsIdentityNumber(string? value)
        => string.IsNullOrEmpty(value) || value.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '/' or '.');

    /// <summary>The plate is checked as it will be stored: pasted spaces and line breaks become one hyphen first.</summary>
    internal static bool IsPlainPlate(string? value)
        => IsPlainText(PlateNumberNormalizer.Normalize(value));

    internal static string PlainTextMessage(string label)
        => $"{label} cannot contain < or > or control characters.";

    internal const string MileageMessage = "Odometer must be between 0 and 9,999,999,999.99 km.";

    internal static IRuleBuilderOptions<T, string?> VehicleText<T>(
        this IRuleBuilder<T, string?> rule, string label, int maxLength)
        => rule
            .MaximumLength(maxLength).WithMessage($"{label} must be {maxLength} characters or fewer.")
            .Must(IsPlainText).WithMessage(PlainTextMessage(label));

    internal static IRuleBuilderOptions<T, string?> VehicleIdentityNumber<T>(
        this IRuleBuilder<T, string?> rule, string label, int maxLength)
        => rule
            .MaximumLength(maxLength).WithMessage($"{label} must be {maxLength} characters or fewer.")
            .Must(IsIdentityNumber).WithMessage($"{label} can only contain letters, digits, spaces and - / .");
}
