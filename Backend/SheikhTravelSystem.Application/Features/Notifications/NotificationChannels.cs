namespace SheikhTravelSystem.Application.Features.Notifications;

public static class NotificationChannels
{
    public const string InApp = "InApp";
    public const string Email = "Email";
    public const string Sms = "Sms";
    public const string Push = "Push";
    public const string Browser = "Browser";
    public const string WhatsApp = "WhatsApp";

    public static readonly IReadOnlyList<string> All =
    [
        InApp, Email, Sms, Push, Browser, WhatsApp
    ];

    public static string Normalize(string? channel) =>
        string.IsNullOrWhiteSpace(channel) ? InApp : channel.Trim();

    public static int InboxPriority(string? channel) => Normalize(channel).ToLowerInvariant() switch
    {
        "inapp" => 0,
        "browser" => 1,
        "push" => 2,
        "email" => 3,
        "sms" => 4,
        "whatsapp" => 5,
        _ => 6
    };

    public static IReadOnlyList<string> OrderForDispatch(IEnumerable<string>? channels)
    {
        var normalized = (channels ?? [InApp])
            .Select(Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(InboxPriority)
            .ToList();

        return normalized.Count > 0 ? normalized : [InApp];
    }

    public static bool IsInboxChannel(string channel, IReadOnlyList<string> channels)
    {
        var inboxChannel = channels
            .Select(Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(InboxPriority)
            .FirstOrDefault()
            ?? InApp;

        return string.Equals(Normalize(channel), inboxChannel, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Templates such as "Ignition OFF: {{title}}" combined with Title="Ignition OFF" previously
    /// produced "Ignition OFF: Ignition OFF". Collapse repeated leading "Prefix: Prefix".
    /// </summary>
    public static string CollapseDuplicateTitlePrefix(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var trimmed = title.Trim();
        var colon = trimmed.IndexOf(':');
        if (colon <= 0 || colon >= trimmed.Length - 1) return trimmed;

        var prefix = trimmed[..colon].Trim();
        var rest = trimmed[(colon + 1)..].TrimStart();
        if (prefix.Length > 0 && rest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var after = rest[prefix.Length..];
            if (after.Length == 0 || !char.IsLetterOrDigit(after[0]))
                return rest;
        }
        return trimmed;
    }
}
