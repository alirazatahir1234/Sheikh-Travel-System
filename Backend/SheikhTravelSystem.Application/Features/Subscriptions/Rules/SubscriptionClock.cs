namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// Business dates of a subscription are calendar dates in the tenant's time zone. This turns
/// "now" into that date. An unknown zone id never throws: it falls back to Pakistan time,
/// the zone the product is sold in.
/// </summary>
public static class SubscriptionClock
{
    public const string DefaultTimeZoneId = "Asia/Karachi";

    private static readonly TimeZoneInfo Fallback = ResolveFallback();

    public static TimeZoneInfo Zone(string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return Fallback;
    }

    /// <summary>The id to store: the given one when the system knows it, otherwise the default.</summary>
    public static string Normalize(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId)) return DefaultTimeZoneId;
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            return timeZoneId.Trim();
        }
        catch (TimeZoneNotFoundException) { return DefaultTimeZoneId; }
        catch (InvalidTimeZoneException) { return DefaultTimeZoneId; }
    }

    public static DateOnly Today(DateTimeOffset utcNow, string? timeZoneId)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, Zone(timeZoneId)).DateTime);

    public static DateOnly ToLocalDate(DateTime utc, string? timeZoneId)
        => Today(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZoneId);

    private static TimeZoneInfo ResolveFallback()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);
        }
        catch (Exception)
        {
            return TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "Pakistan Standard Time", "PKT");
        }
    }
}
