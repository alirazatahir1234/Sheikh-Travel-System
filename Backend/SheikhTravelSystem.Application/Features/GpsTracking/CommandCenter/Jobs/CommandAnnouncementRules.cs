using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;

/// <summary>Who hears about a command's new status.</summary>
public enum AnnouncementAudience
{
    /// <summary>Users of the company holding Gps.CommandApprove, except the requester.</summary>
    Approvers,
    /// <summary>The person who asked for the command (never a machine).</summary>
    Requester,
    /// <summary>The vehicle's current driver, in the driver app.</summary>
    Driver
}

public sealed record CommandAnnouncement(
    AnnouncementAudience Audience,
    string Title,
    string Message,
    /// <summary>Also the push "type", which the mobile app uses to open the right screen.</summary>
    string TemplateKey);

/// <summary>Pure: a changed command in, the notices it deserves out (design pages 6, 7 and 10).</summary>
public static class CommandAnnouncementRules
{
    public const string Module = "gps-commands";
    public const string KeyApproval = "gps.command.approval";
    public const string KeyDone = "gps.command.done";
    public const string KeyFailed = "gps.command.failed";
    public const string KeyExpired = "gps.command.expired";
    public const string KeyDriverNotice = "gps.command.driver_notice";

    public static IReadOnlyList<CommandAnnouncement> For(ChangedCommandRow command)
    {
        var label = Label(command.CommandType);
        var vehicle = string.IsNullOrWhiteSpace(command.PlateNumber) ? "a vehicle" : command.PlateNumber!.Trim();
        var notices = new List<CommandAnnouncement>();

        switch (command.Status)
        {
            case GpsCommandStatuses.PendingApproval:
                notices.Add(new(AnnouncementAudience.Approvers,
                    $"Approval needed: {label} {vehicle}",
                    $"{Requester(command)} asked to {label.ToLowerInvariant()} {vehicle}"
                        + (string.IsNullOrWhiteSpace(command.Reason) ? "." : $" · {command.Reason!.Trim()}"),
                    KeyApproval));
                break;

            case GpsCommandStatuses.Armed when IsVehicleStop(command.CommandType):
                notices.Add(new(AnnouncementAudience.Driver,
                    "Vehicle will be immobilised",
                    $"{vehicle} will be immobilised when it stops. Please stop safely and contact your fleet manager.",
                    KeyDriverNotice));
                break;

            case GpsCommandStatuses.Acknowledged:
                notices.Add(new(AnnouncementAudience.Requester, $"Done: {label} {vehicle}",
                    "The tracker confirmed the command.", KeyDone));
                break;

            case GpsCommandStatuses.Failed:
            case GpsCommandStatuses.Timeout:
            case GpsCommandStatuses.NotConfigured:
                notices.Add(new(AnnouncementAudience.Requester, $"Failed: {label} {vehicle}",
                    string.IsNullOrWhiteSpace(command.ErrorMessage) ? "The command could not be delivered." : command.ErrorMessage!.Trim(),
                    KeyFailed));
                break;

            case GpsCommandStatuses.Expired:
                notices.Add(new(AnnouncementAudience.Requester, $"Expired: {label} {vehicle}",
                    "It was not delivered in time and will not be sent late. Send it again if it is still needed.",
                    KeyExpired));
                break;
        }

        return notices;
    }

    /// <summary>The user id of a person's request; null for schedules, automations and fatigue.</summary>
    public static int? RequesterUserId(string? requestedBy)
        => int.TryParse(requestedBy, out var id) && id > 0 ? id : null;

    public static bool IsVehicleStop(string commandType)
        => GpsCommandPolicy.RiskOf(commandType) == CommandRisk.Critical
           && !string.Equals(commandType, "relayOff", StringComparison.OrdinalIgnoreCase);

    private static string Requester(ChangedCommandRow command)
    {
        var by = command.RequestedBy ?? string.Empty;
        if (by.StartsWith("automation:", StringComparison.OrdinalIgnoreCase)) return "An automation";
        if (by.StartsWith("schedule:", StringComparison.OrdinalIgnoreCase)) return "A schedule";
        if (by.StartsWith("system:", StringComparison.OrdinalIgnoreCase)) return "SheikhGo";
        return "A colleague";
    }

    /// <summary>Plain-language names (design page 9), not the raw catalogue labels.</summary>
    public static string Label(string commandType) => commandType switch
    {
        "engineStop" => "Immobilise",
        "engineResume" => "Restore engine",
        "relayOn" => "Output on",
        "relayOff" => "Output off",
        "positionSingle" => "Request location",
        "status" or "check" => "Device health",
        "version" => "Firmware version",
        "restart" => "Restart tracker",
        _ => GpsCommandCatalog.Find(commandType)?.Label ?? commandType
    };
}
