using System.Net;
using System.Text;

namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>The optional daily email with the previous day's failed notifications.</summary>
public static class NotificationFailureDigest
{
    /// <summary>PlatformSettings key (category Notifications). Missing = off.</summary>
    public const string SettingKey = "DailyFailureEmail";

    public const int SendHour = 8;
    private const int LastHour = 12;

    /// <summary>
    /// The local day to report on, or null outside the sending window (08:00 to 12:00 company time). The window
    /// lets a restarted server catch up without mailing late in the day.
    /// </summary>
    public static DateOnly? DayToReport(DateTime localNow) =>
        localNow.Hour is >= SendHour and < LastHour ? DateOnly.FromDateTime(localNow).AddDays(-1) : null;

    public static int FailedCount(NotificationDeliverySummary summary) => summary.Channels.Sum(c => c.Failed);

    public static string Subject(DateOnly day, int failed) =>
        $"SheikhGo: {failed} {(failed == 1 ? "notification" : "notifications")} failed on {day:dd MMM yyyy}";

    /// <summary>Counts and causes only: no phone numbers, names or alert text.</summary>
    public static string BuildHtml(string companyName, DateOnly day, NotificationDeliverySummary summary, string? portalUrl)
    {
        const string cell = "style=\"padding:6px 12px;border-bottom:1px solid #e2e8f0;text-align:left\"";
        var html = new StringBuilder("<html><body style=\"font-family:Arial,sans-serif;color:#0f172a;font-size:14px\">")
            .Append($"<h2 style=\"font-size:18px\">Failed notifications on {day:dd MMM yyyy}</h2>")
            .Append($"<p>{WebUtility.HtmlEncode(companyName)}: {FailedCount(summary)} did not arrive.</p>")
            .Append($"<table style=\"border-collapse:collapse\"><tr><th {cell}>Channel</th><th {cell}>Failed</th><th {cell}>Sent</th></tr>");
        foreach (var c in summary.Channels.Where(c => c.Failed > 0).OrderByDescending(c => c.Failed))
            html.Append($"<tr><td {cell}>{WebUtility.HtmlEncode(c.Channel)}</td><td {cell}>{c.Failed}</td><td {cell}>{c.Sent}</td></tr>");
        html.Append("</table><h3 style=\"font-size:15px\">Why</h3><ul>");
        foreach (var r in summary.Reasons.Where(r => r.Failed > 0))
            html.Append($"<li>{WebUtility.HtmlEncode(r.Label)}: {r.Failed}</li>");
        html.Append("</ul>");
        if (!string.IsNullOrWhiteSpace(portalUrl))
            html.Append($"<p><a href=\"{WebUtility.HtmlEncode(portalUrl.TrimEnd('/'))}/notifications/history\">Open delivery history</a></p>");
        return html.Append("<p style=\"color:#64748b;font-size:12px\">You can switch this email off on the Delivery history page.</p></body></html>")
            .ToString();
    }
}
