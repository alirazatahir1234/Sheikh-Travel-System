using System.Globalization;

namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>What is known about a vehicle alert when its SMS is written. Only the label and the event are required.</summary>
public sealed record AlertSmsFacts(
    string VehicleLabel,
    string EventText,
    DateTime LocalTime,
    string? Place = null,
    string? DriverName = null,
    decimal? SpeedKmh = null,
    double? Latitude = null,
    double? Longitude = null);

/// <summary>
/// Writes one SMS for a vehicle alert so the reader needs nothing else:
/// <c>SheikhGo: LEB-8825 Ignition ON 14:32 12-Dec. Near Model Town, Lahore. Driver Ali. https://maps.google.com/?q=31.4812,74.3206</c>.
/// It is kept inside one SMS (160 characters): the plate, the event and the time always stay, and the map
/// link, place, driver and speed are added in that order while they still fit.
/// </summary>
public static class AlertSmsComposer
{
    private const int MaxPlaceLength = 40;
    private const int MaxDriverLength = 24;

    public static string Compose(AlertSmsFacts facts)
    {
        var label = Clean(facts.VehicleLabel);
        if (label.Length == 0)
            label = "Vehicle";

        var eventText = Clean(facts.EventText);
        var time = facts.LocalTime.ToString("HH:mm d-MMM", CultureInfo.InvariantCulture);

        // A name in Urdu or Arabic makes it a 70-character SMS; allow two parts there instead of cutting the name.
        var limit = SmsText.IsGsm(label + eventText) ? SmsText.SinglePartLength : 134;

        var fixedLength = SmsText.BrandPrefix.Length + label.Length + 1 + 1 + time.Length + 1;
        var roomForEvent = Math.Max(12, limit - fixedLength);
        if (eventText.Length > roomForEvent)
            eventText = eventText[..(roomForEvent - 2)].TrimEnd() + "..";

        var head = $"{SmsText.BrandPrefix}{label} {eventText} {time}.";

        var link = facts is { Latitude: { } lat, Longitude: { } lng } && IsRealPosition(lat, lng)
            ? string.Create(CultureInfo.InvariantCulture, $" https://maps.google.com/?q={lat:0.####},{lng:0.####}")
            : null;
        var place = ShortPlace(facts.Place) is { Length: > 0 } p ? $" Near {p}." : null;
        var driver = Clean(facts.DriverName) is { Length: > 0 } d ? $" Driver {Shorten(d, MaxDriverLength)}." : null;
        var speed = facts.SpeedKmh is > 0
            ? string.Create(CultureInfo.InvariantCulture, $" {facts.SpeedKmh.Value:0} km/h.")
            : null;

        // Decide what fits in order of use to the reader, then write it in reading order.
        var used = head.Length;
        bool Fits(string? part)
        {
            if (part is null || used + part.Length > limit)
                return false;
            used += part.Length;
            return true;
        }

        var withLink = Fits(link);
        var withPlace = Fits(place);
        var withDriver = Fits(driver);
        var withSpeed = Fits(speed);

        return SmsText.ToPlainPunctuation(string.Concat(
            head,
            withPlace ? place : null,
            withDriver ? driver : null,
            withSpeed ? speed : null,
            withLink ? link : null));
    }

    /// <summary>An address as geocoders write it is too long for an SMS: keep its first two parts.</summary>
    private static string ShortPlace(string? place)
    {
        var text = Clean(place);
        if (text.Length == 0)
            return text;

        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var shortened = parts.Length > 2 ? $"{parts[0]}, {parts[1]}" : string.Join(", ", parts);
        return Shorten(shortened, MaxPlaceLength);
    }

    private static string Shorten(string text, int max) =>
        text.Length <= max ? text : text[..(max - 2)].TrimEnd() + "..";

    private static string Clean(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.');

    // Trackers report 0,0 when they have no fix; a link to the Gulf of Guinea helps nobody.
    private static bool IsRealPosition(double latitude, double longitude) =>
        Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180
        && !(Math.Abs(latitude) < 0.0001 && Math.Abs(longitude) < 0.0001);
}
