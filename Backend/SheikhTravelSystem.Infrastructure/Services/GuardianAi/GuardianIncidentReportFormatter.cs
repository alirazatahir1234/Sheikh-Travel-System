using System.Globalization;
using System.Text;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>Formats a Guardian TheftIncidentReportDto into a CSV file suitable for law enforcement / insurer export.</summary>
public static class GuardianIncidentReportFormatter
{
    public static string ToCsv(TheftIncidentReportDto report)
    {
        var sb = new StringBuilder();
        var inc = report.Incident;

        sb.AppendLine("Section,TimestampUtc,FieldOrAction,ValueOrActor,Details");
        AppendRow(sb, "Summary", inc.ReportedAt, "IncidentNumber", inc.IncidentNumber, inc.Status);
        AppendRow(sb, "Summary", inc.ReportedAt, "Vehicle", $"{inc.VehicleName} ({inc.PlateNumber})", inc.CompanyName ?? "");
        AppendRow(sb, "Summary", inc.ReportedAt, "DeviceImei", inc.DeviceImei ?? "", inc.LastKnownAddress ?? "");
        AppendRow(sb, "Summary", inc.ReportedAt, "PoliceReportReference", inc.PoliceReportReference ?? "Pending", inc.RecoveryNotes ?? "");

        foreach (var entry in report.Timeline)
        {
            AppendRow(sb, "Timeline", entry.CreatedAt, entry.Action, entry.Actor, entry.Details ?? "");
        }

        foreach (var loc in report.Locations)
        {
            var coords = string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6}", loc.Latitude, loc.Longitude);
            var speed = loc.Speed.HasValue ? string.Format(CultureInfo.InvariantCulture, "{0:F1} km/h", loc.Speed.Value) : "0 km/h";
            AppendRow(sb, "Location", loc.RecordedAt, coords, speed, $"Ignition={loc.Ignition?.ToString() ?? "Unknown"}");
        }

        return sb.ToString();
    }

    private static void AppendRow(StringBuilder sb, string section, DateTime timestampUtc, string col3, string col4, string col5)
    {
        sb.Append(Escape(section)).Append(',')
          .Append(Escape(timestampUtc.ToString("O", CultureInfo.InvariantCulture))).Append(',')
          .Append(Escape(col3)).Append(',')
          .Append(Escape(col4)).Append(',')
          .AppendLine(Escape(col5));
    }

    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
