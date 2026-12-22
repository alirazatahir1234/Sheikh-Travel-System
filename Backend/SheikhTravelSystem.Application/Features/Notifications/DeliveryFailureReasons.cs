namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Groups the free-text answers in the delivery log ("why it did not arrive") into the few causes a company can act
/// on. The first rule with a matching phrase wins. The same rules classify in memory and, through
/// <see cref="ToSqlCase"/>, filter in SQL, so a cause's count and the list behind it always agree.
/// </summary>
public static class DeliveryFailureReasons
{
    public const string Other = "other";

    /// <param name="Code">Stable id on the wire (TypeScript: reason filter).</param>
    /// <param name="Label">What the page and the daily email say.</param>
    /// <param name="Phrases">Matched anywhere in the text, ignoring case.</param>
    public sealed record Rule(string Code, string Label, params string[] Phrases);

    public static readonly IReadOnlyList<Rule> Rules =
    [
        new("not_configured", "Channel is not set up on the server",
            "not configured", "unconfigured", "BaseUrl missing", "No provider for", "No sender registered",
            "No WhatsApp account", "not implemented"),
        new("no_app", "Driver app is not installed or signed in",
            "app is not installed", "No device tokens", "UNREGISTERED"),
        new("switched_off", "Switched off by the company or the person",
            "switched off", "Blocked by user preferences"),
        new("no_contact", "No valid phone number or email address",
            "No recipient", "Phone number is not valid", "owner's user account"),
        new("credentials", "Login or key refused by the provider",
            "Password missing", "credentials", "access token", "authenticat", "401", "403"),
        new("template", "WhatsApp template missing or not approved",
            "template"),
        new("limit", "Sending limit reached",
            "limit", "429", "too many"),
        new("network", "Provider did not answer",
            "timed out", "timeout", "network", "connection", "refused", "host", "502", "503", "504"),
    ];

    private const string OtherLabel = "Other";

    public static string Classify(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return Other;

        return Rules.FirstOrDefault(r => r.Phrases.Any(p => response.Contains(p, StringComparison.OrdinalIgnoreCase)))?.Code
               ?? Other;
    }

    public static string LabelFor(string code) => Rules.FirstOrDefault(r => r.Code == code)?.Label ?? OtherLabel;

    public static bool IsKnown(string? code) => code == Other || Rules.Any(r => r.Code == code);

    /// <summary>The rules as a SQL CASE over <paramref name="column"/>. Built from the constants above only.</summary>
    public static string ToSqlCase(string column)
    {
        var whens = Rules.Select(r =>
            "WHEN " + string.Join(" OR ", r.Phrases.Select(p =>
                $"CHARINDEX(N'{p.Replace("'", "''").ToLowerInvariant()}', LOWER({column})) > 0"))
            + $" THEN N'{r.Code}'");
        return $"CASE {string.Join(" ", whens)} ELSE N'{Other}' END";
    }
}
