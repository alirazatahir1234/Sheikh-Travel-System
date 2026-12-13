namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Keeps one alert from reaching the same phone twice. Two accounts can share a number, and the
/// vehicle's "Owner Phone" is often the admin's own number written another way (0301… / +92301…),
/// so numbers are compared in their international form.
/// </summary>
public sealed class SmsNumberLedger(string defaultCountryCode = "92")
{
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    /// <summary>True when an SMS for this alert already went to this number. An unusable number is never "used".</summary>
    public bool Has(string? phone) =>
        PhoneNumberNormalizer.ToE164(phone, defaultCountryCode) is { } number && _used.Contains(number);

    public void Add(string? phone)
    {
        if (PhoneNumberNormalizer.ToE164(phone, defaultCountryCode) is { } number)
            _used.Add(number);
    }

    /// <summary>True when both are the same real number, however each was typed.</summary>
    public static bool Same(string? a, string? b, string defaultCountryCode = "92") =>
        PhoneNumberNormalizer.ToE164(a, defaultCountryCode) is { } left
        && string.Equals(left, PhoneNumberNormalizer.ToE164(b, defaultCountryCode), StringComparison.Ordinal);
}
