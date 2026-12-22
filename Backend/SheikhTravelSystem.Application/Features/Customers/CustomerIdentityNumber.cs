namespace SheikhTravelSystem.Application.Features.Customers;

/// <summary>
/// Rules for the customer's identity number (the <c>Customers.CNIC</c> column).
/// <para>
/// The column holds a Pakistani CNIC for most customers, but the same field is the only place
/// to keep a foreigner's passport or national ID, and the OCR path writes whatever document
/// number it read. So the rule is: a 13-digit number is a CNIC and is stored the way the OCR
/// path stores it (<c>12345-1234567-1</c>); anything else must look like a document number.
/// </para>
/// </summary>
public static class CustomerIdentityNumber
{
    /// <summary>Size of <c>Customers.CNIC</c> (NVARCHAR(20)).</summary>
    public const int MaxLength = 20;

    public const int MinLength = 5;
    public const int CnicDigits = 13;

    /// <summary>
    /// A value made only of digits needs at least this many to be a document number.
    /// Shorter than the shortest passport or national ID number in use, so "12345" is refused.
    /// </summary>
    public const int MinDigitsWhenNumeric = 7;

    public const string InvalidMessage =
        "Enter a 13-digit CNIC (12345-1234567-1), or a passport / foreign ID number of 5 to 20 letters, digits and dashes.";

    /// <summary>True when the value is empty (the field is optional) or an acceptable identity number.</summary>
    public static bool IsValid(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return true;

        var value = CollapseSpaces(raw);
        if (value.Length is < MinLength or > MaxLength)
            return false;

        var digits = 0;
        var letters = 0;
        foreach (var c in value)
        {
            if (c is >= '0' and <= '9') digits++;
            else if (char.IsLetter(c)) letters++;
            else if (c is not ('-' or ' ')) return false;
        }

        // Every passport and ID number carries digits; letters alone are a name typed in the wrong box.
        if (digits == 0)
            return false;

        return letters > 0 || digits >= MinDigitsWhenNumeric;
    }

    /// <summary>
    /// The value to store: null when empty, <c>12345-1234567-1</c> for a CNIC typed with or
    /// without its dashes, otherwise the trimmed value as entered.
    /// </summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var value = CollapseSpaces(raw);
        return TryFormatCnic(value, out var cnic) ? cnic : value;
    }

    /// <summary>Letters and digits only, for comparing two identity numbers whatever their separators.</summary>
    public static string ComparisonKey(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? string.Empty
            : new string(raw.Where(c => c is not ('-' or ' ')).ToArray());

    /// <summary>
    /// 13 digits written bare or in the CNIC's own 5-7-1 grouping. Thirteen digits grouped any
    /// other way are left alone: that is another country's ID number, not a mistyped CNIC.
    /// </summary>
    private static bool TryFormatCnic(string value, out string cnic)
    {
        cnic = string.Empty;

        var digits = new string(value.Where(c => c is >= '0' and <= '9').ToArray());
        if (digits.Length != CnicDigits)
            return false;

        var bare = value.Length == CnicDigits;
        var grouped = value.Length == CnicDigits + 2
                      && IsSeparator(value[5])
                      && IsSeparator(value[13]);
        if (!bare && !grouped)
            return false;

        cnic = $"{digits[..5]}-{digits.Substring(5, 7)}-{digits[12]}";
        return true;
    }

    private static bool IsSeparator(char c) => c is '-' or ' ';

    private static string CollapseSpaces(string raw) =>
        string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
