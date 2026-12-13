namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Turns a phone number as people type it (0301 2345678, 923012345678, +92 301 2345678)
/// into one international form, so the SMS gateway gets a number it accepts and the same
/// phone is recognised as the same recipient wherever it was entered.
/// </summary>
public static class PhoneNumberNormalizer
{
    public const string DefaultCountryCode = "92";

    /// <summary>
    /// Returns the number as +[country][number], or null when it cannot be a phone number.
    /// A number without a country code is read as a number of <paramref name="defaultCountryCode"/>.
    /// </summary>
    public static string? ToE164(string? raw, string? defaultCountryCode = DefaultCountryCode)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var country = DigitsOnly(defaultCountryCode);
        if (country.Length == 0)
            country = DefaultCountryCode;

        var text = raw.Trim();
        var international = text.StartsWith('+');

        // Anything other than digits and the usual separators means this is not a phone number.
        foreach (var c in international ? text[1..] : text)
        {
            if (!char.IsDigit(c) && c is not (' ' or '-' or '(' or ')' or '.'))
                return null;
        }

        var digits = DigitsOnly(text);
        if (digits.Length == 0)
            return null;

        if (!international && digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
            international = true;
        }

        if (!international)
        {
            if (digits.StartsWith('0'))
            {
                // National form with the trunk zero: 0301… → 92301…
                digits = country + digits.TrimStart('0');
            }
            else if (!(digits.StartsWith(country, StringComparison.Ordinal) && digits.Length >= country.Length + 9))
            {
                // No trunk zero and no country code: 3012345678 → 923012345678
                digits = country + digits;
            }
        }

        // E.164 allows up to 15 digits; shorter than 10 is not a mobile number anywhere we send to.
        if (digits.Length is < 10 or > 15 || digits.StartsWith('0'))
            return null;

        // Pakistan: a country code plus exactly 10 digits.
        if (digits.StartsWith("92", StringComparison.Ordinal) && digits.Length != 12)
            return null;

        return "+" + digits;
    }

    /// <summary>
    /// Writes an E.164 number the way the gateway wants it:
    /// E164 = +923012345678, Digits = 923012345678, Local = 03012345678 (own country only).
    /// </summary>
    public static string Format(string e164, string? format, string? defaultCountryCode = DefaultCountryCode)
    {
        var digits = DigitsOnly(e164);
        if (string.Equals(format, "Digits", StringComparison.OrdinalIgnoreCase))
            return digits;

        if (string.Equals(format, "Local", StringComparison.OrdinalIgnoreCase))
        {
            var country = DigitsOnly(defaultCountryCode);
            if (country.Length > 0 && digits.StartsWith(country, StringComparison.Ordinal))
                return "0" + digits[country.Length..];
        }

        return "+" + digits;
    }

    /// <summary>Shows only the last three digits. Full phone numbers never go into logs or API answers.</summary>
    public static string Mask(string? phone)
    {
        var digits = DigitsOnly(phone);
        return digits.Length <= 3 ? "***" : "***" + digits[^3..];
    }

    private static string DigitsOnly(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : new string(value.Where(char.IsDigit).ToArray());
}
