using System.Text.RegularExpressions;

namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

/// <summary>
/// Reads a tracker's text reply to a command. Jimi / EV26R firmware answers a good
/// setting with "OK!", "OK! SOS1:…", "OK Center Number:…" or "SENALM set OK!", and an
/// unknown command with "invalid command!". Anything else (a WHERE# position, a URL#
/// Maps link) is information, not a verdict.
/// </summary>
public static partial class TrackerCommandReplyClassifier
{
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
    public const string Info = "Info";

    public static string Classify(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
            return Info;

        if (RejectedPattern().IsMatch(reply))
            return Rejected;

        return AcceptedPattern().IsMatch(reply) ? Accepted : Info;
    }

    [GeneratedRegex(@"invalid|error|fail|not\s+support|unknown\s+command", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RejectedPattern();

    [GeneratedRegex(@"^\s*OK\b|\bset\s+OK\b|\bsuccess", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AcceptedPattern();
}
