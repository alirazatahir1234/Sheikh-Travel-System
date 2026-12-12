using System.Text;

namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Text rules for an SMS. A plain SMS holds 160 characters of the GSM alphabet; one character
/// outside it (a curly quote, a long dash, "…") turns the whole message into a 70-character
/// Unicode SMS, which costs two or three messages for the same alert.
/// </summary>
public static class SmsText
{
    /// <summary>Every SMS the platform composes starts with this tag.</summary>
    public const string BrandPrefix = "SheikhGo: ";

    public const int SinglePartLength = 160;
    private const int MultiPartLength = 153;
    private const int UnicodeSinglePartLength = 70;
    private const int UnicodeMultiPartLength = 67;

    private const string GsmBasic =
        "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?" +
        "¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";

    // These exist in the GSM alphabet but take two character slots each.
    private const string GsmExtended = "^{}\\[~]|€";

    /// <summary>
    /// True when the message is already a full SMS (it carries the brand tag), so the sender
    /// must not put the notification title in front of it.
    /// </summary>
    public static bool IsComplete(string? message) =>
        !string.IsNullOrWhiteSpace(message) &&
        message.TrimStart().StartsWith(BrandPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The text that goes out for a notification's title and message.</summary>
    public static string Compose(string? title, string? message)
    {
        string text;
        if (string.IsNullOrWhiteSpace(message))
            text = title ?? string.Empty;
        else if (IsComplete(message) || string.IsNullOrWhiteSpace(title))
            text = message;
        else
            text = $"{title}\n{message}";

        return ToPlainPunctuation(text.Trim());
    }

    /// <summary>Swaps typographic punctuation for the plain form so the SMS stays in the GSM alphabet.</summary>
    public static string ToPlainPunctuation(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case '‘' or '’' or '‚' or '′': sb.Append('\''); break;
                case '“' or '”' or '„' or '″': sb.Append('"'); break;
                case '–' or '—' or '−': sb.Append('-'); break;
                case '…': sb.Append("..."); break;
                case '→': sb.Append("->"); break;
                case '•' or '·': sb.Append('-'); break;
                case ' ' or ' ' or ' ': sb.Append(' '); break;
                case '\r': break;
                default: sb.Append(c); break;
            }
        }

        return sb.ToString();
    }

    public static bool IsGsm(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return true;

        foreach (var c in text)
        {
            if (!GsmBasic.Contains(c) && !GsmExtended.Contains(c))
                return false;
        }

        return true;
    }

    /// <summary>How many SMS the operator bills for this text.</summary>
    public static int CountSegments(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 1;

        if (IsGsm(text))
        {
            var length = text.Sum(c => GsmExtended.Contains(c) ? 2 : 1);
            return length <= SinglePartLength ? 1 : (int)Math.Ceiling(length / (double)MultiPartLength);
        }

        return text.Length <= UnicodeSinglePartLength
            ? 1
            : (int)Math.Ceiling(text.Length / (double)UnicodeMultiPartLength);
    }
}
