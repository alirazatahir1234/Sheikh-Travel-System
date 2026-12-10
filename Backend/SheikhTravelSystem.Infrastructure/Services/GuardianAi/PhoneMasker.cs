namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Masks phone numbers for structured logs so full PII never reaches log sinks.
/// Keeps only the last three digits (e.g. "+923001112222" → "***222").
/// </summary>
public static class PhoneMasker
{
    public static string MaskLastThree(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return "(none)";

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length <= 3)
            return "***";

        return "***" + digits[^3..];
    }
}
