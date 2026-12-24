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
    // VEH-05: a modern VIN is 17 characters (ISO 3779). The ERP form enforces the full
    // alphabet rule on typed values; the backend keeps the column-mirror length check here.
    // The IsStored check in the validators lets a legacy >17-char VIN come back unchanged on edit.
    public const int Vin = 17;
    public const int Make = 100;
    public const int Model = 100;
    public const int Color = 40;
    public const int VehicleType = 60;
    public const int EngineNo = 80;
    public const int ChassisNo = 80;
    public const int PurchaseCurrencyCode = 10;

    /// <summary>CurrentMileage is DECIMAL(12,2): ten digits before the point.</summary>
    public const decimal MaxMileage = 9_999_999_999.99m;

    /// <summary>200 tonnes: above any road vehicle, below a slip of the finger.</summary>
    public const decimal MaxPayloadKg = 200_000m;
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

    /// <summary>
    /// An update sends back what is stored (Move to group re-sends every field of each vehicle), so the stored value,
    /// as it is or trimmed (the ERP form trims), is not a new value. Nothing can be added to it this way. Empty is null.
    /// </summary>
    internal static bool IsStored(string? value, string? stored)
    {
        var sent = value ?? string.Empty;
        var kept = stored ?? string.Empty;
        return string.Equals(sent, kept, StringComparison.Ordinal)
               || string.Equals(sent, kept.Trim(), StringComparison.Ordinal);
    }

    /// <summary>The plate as both are kept: the handler stores <see cref="PlateNumberNormalizer.Normalize"/>.</summary>
    internal static bool IsStoredPlate(string? value, string? stored)
        => IsStored(PlateNumberNormalizer.Normalize(value), PlateNumberNormalizer.Normalize(stored));

    internal static string PlainTextMessage(string label)
        => $"{label} cannot contain < or > or control characters.";

    internal static string LengthMessage(string label, int maxLength)
        => $"{label} must be {maxLength} characters or fewer.";

    internal static string IdentityNumberMessage(string label)
        => $"{label} can only contain letters, digits, spaces and - / .";

    internal const string MileageMessage = "Odometer must be between 0 and 9,999,999,999.99 km.";

    internal const string PayloadMessage = "Payload must be more than 0 and at most 200,000 kg.";

    /// <summary>Empty is allowed: it means "not known", and the first loading asks for it.</summary>
    internal static bool IsPayload(decimal? kg) => kg is null or (> 0m and <= VehicleFieldLimits.MaxPayloadKg);

    internal static IRuleBuilderOptions<T, string?> VehicleLength<T>(
        this IRuleBuilder<T, string?> rule, string label, int maxLength)
        => rule.MaximumLength(maxLength).WithMessage(LengthMessage(label, maxLength));

    internal static IRuleBuilderOptions<T, string?> VehicleText<T>(
        this IRuleBuilder<T, string?> rule, string label, int maxLength)
        => rule
            .VehicleLength(label, maxLength)
            .Must(IsPlainText).WithMessage(PlainTextMessage(label));

    internal static IRuleBuilderOptions<T, string?> VehicleIdentityNumber<T>(
        this IRuleBuilder<T, string?> rule, string label, int maxLength)
        => rule
            .VehicleLength(label, maxLength)
            .Must(IsIdentityNumber).WithMessage(IdentityNumberMessage(label));
}
