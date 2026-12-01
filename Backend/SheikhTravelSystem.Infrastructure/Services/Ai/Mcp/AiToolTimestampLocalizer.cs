using System.Globalization;
using System.Text.RegularExpressions;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;

/// <summary>
/// MCP tool results carry UTC instants ("2026-11-30T11:40:29.000Z"). Models read those out as
/// "11:40 (UTC)" or mix the zones up. Rewriting them to the tenant's local time with an explicit
/// offset ("2026-11-30T16:40:29+05:00") lets the answer say the time the user sees on the map.
/// The instant is unchanged; only its written form is.
/// </summary>
public static partial class AiToolTimestampLocalizer
{
    [GeneratedRegex(@"\b(\d{4}-\d{2}-\d{2})[T ](\d{2}:\d{2}:\d{2})(?:\.\d{1,7})?Z\b", RegexOptions.CultureInvariant)]
    private static partial Regex UtcInstant();

    public static string Localize(string content, TimeZoneInfo timeZone)
    {
        if (string.IsNullOrEmpty(content) || !content.Contains('Z'))
            return content;

        return UtcInstant().Replace(content, m =>
        {
            if (!DateTime.TryParseExact(
                    $"{m.Groups[1].Value}T{m.Groups[2].Value}",
                    "yyyy-MM-dd'T'HH:mm:ss",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out var utc))
            {
                return m.Value;
            }

            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone);
            var offset = new DateTimeOffset(local, timeZone.GetUtcOffset(local));
            return offset.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        });
    }
}
