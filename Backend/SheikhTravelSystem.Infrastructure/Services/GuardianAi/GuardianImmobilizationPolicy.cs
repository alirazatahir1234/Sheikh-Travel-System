namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Pure rules (no SQL) for the life cycle of a remote immobilization command after it has been
/// handed to Traccar, so they can be unit tested:
/// how a Traccar send response maps to a status, how a device reply is read, when a command
/// counts as physically confirmed by a position, and when a silent device becomes <c>NoAck</c>.
/// Statuses are strings over the wire (see ImmobilizationCommandDto.Status).
/// </summary>
public static class GuardianImmobilizationPolicy
{
    public const string Queued = "Queued";
    public const string Sent = "Sent";
    public const string QueuedOffline = "QueuedOffline";
    public const string Executed = "Executed";
    public const string DeviceRejected = "DeviceRejected";
    public const string Confirmed = "Confirmed";
    public const string NoAck = "NoAck";
    public const string Failed = "Failed";
    public const string Acknowledged = "Acknowledged";

    public const string EngineStop = "engineStop";
    public const string EngineResume = "engineResume";

    /// <summary>A command Traccar reported as sent must be answered by the device within this time.</summary>
    public static readonly TimeSpan AckTimeout = TimeSpan.FromMinutes(5);

    /// <summary>A command Traccar is holding for an offline device gets longer before it is flagged.</summary>
    public static readonly TimeSpan OfflineQueueTimeout = TimeSpan.FromMinutes(30);

    /// <summary>Positions older than this after the send are not used as physical confirmation.</summary>
    public static readonly TimeSpan ConfirmationWindow = TimeSpan.FromHours(6);

    /// <summary>Statuses that still wait for the device: a commandResult or a confirming position may arrive.</summary>
    public static readonly string[] AwaitingDeviceStatuses = [Sent, QueuedOffline];

    /// <summary>Statuses from which an operator may request a fresh attempt.</summary>
    public static readonly string[] RetryableStatuses = [NoAck, Failed, DeviceRejected];

    private static readonly string[] FailureMarkers =
        ["fail", "error", "unsupport", "not support", "invalid", "denied", "reject", "timeout"];

    /// <summary>
    /// Traccar POST /api/commands/send: 200 means the command went to the device now; 202 means the
    /// device is offline and Traccar queued it; anything else (or no response) is a failure.
    /// </summary>
    public static string MapSendResponse(int? httpStatusCode)
        => httpStatusCode switch
        {
            202 => QueuedOffline,
            >= 200 and < 300 => Sent,
            _ => Failed
        };

    /// <summary>
    /// A device reply whose text reads as a failure becomes <c>DeviceRejected</c>; any other reply,
    /// including an empty one, counts as <c>Executed</c> (GT06-family trackers often answer with a bare OK).
    /// </summary>
    public static string ClassifyDeviceResult(string? resultText)
    {
        if (string.IsNullOrWhiteSpace(resultText))
            return Executed;

        var text = resultText.Trim().ToLowerInvariant();
        return FailureMarkers.Any(text.Contains) ? DeviceRejected : Executed;
    }

    /// <summary>
    /// Returns <c>NoAck</c> when a command still awaiting the device has been waiting longer than its
    /// timeout; null when it should keep waiting or is not in an awaiting status.
    /// </summary>
    public static string? EvaluateAckTimeout(string status, DateTime? sentAtUtc, DateTime utcNow)
    {
        if (sentAtUtc is null)
            return null;

        var waited = utcNow - sentAtUtc.Value;
        return status switch
        {
            Sent when waited > AckTimeout => NoAck,
            QueuedOffline when waited > OfflineQueueTimeout => NoAck,
            _ => null
        };
    }

    /// <summary>
    /// A position confirms the command when the tracker reports its relay state (<c>blocked</c>), the
    /// position was recorded after the send and inside the confirmation window, and the state matches
    /// the direction of the command: blocked for engineStop, unblocked for engineResume.
    /// </summary>
    public static bool EvaluateBlockedConfirmation(
        string commandType, bool? blocked, DateTime positionTimeUtc, DateTime? sentAtUtc)
    {
        if (blocked is null || sentAtUtc is null)
            return false;

        if (positionTimeUtc < sentAtUtc.Value || positionTimeUtc - sentAtUtc.Value > ConfirmationWindow)
            return false;

        return commandType switch
        {
            EngineStop => blocked.Value,
            EngineResume => !blocked.Value,
            _ => false
        };
    }

    public static bool CanRetry(string status)
        => RetryableStatuses.Contains(status, StringComparer.Ordinal);

    public static bool IsAwaitingDevice(string status)
        => AwaitingDeviceStatuses.Contains(status, StringComparer.Ordinal);

    /// <summary>Short human text for push and audit when the command changes state.</summary>
    public static string BuildStateMessage(string commandType, string? plateNumber, string status, string? resultText)
    {
        var action = commandType == EngineResume ? "Engine resume" : "Engine stop";
        var vehicle = string.IsNullOrWhiteSpace(plateNumber) ? "the vehicle" : plateNumber.Trim();
        var text = status switch
        {
            Sent => $"{action} on {vehicle} was sent to the tracker; waiting for the device to confirm.",
            QueuedOffline => $"{action} on {vehicle} is queued: the tracker is offline and will receive it when it reconnects.",
            Executed => $"{action} on {vehicle} was executed by the tracker{(string.IsNullOrWhiteSpace(resultText) ? "." : $" ({resultText.Trim()}).")}",
            DeviceRejected => $"{action} on {vehicle} was rejected by the tracker{(string.IsNullOrWhiteSpace(resultText) ? "." : $": {resultText.Trim()}")}",
            Confirmed => $"{action} on {vehicle} is confirmed: the tracker reports the engine {(commandType == EngineResume ? "unblocked" : "blocked")}.",
            NoAck => $"{action} on {vehicle} got no acknowledgement from the tracker. Check the vehicle and retry if needed.",
            Failed => $"{action} on {vehicle} could not be sent to the tracker.",
            _ => $"{action} on {vehicle}: {status}."
        };
        return text.Length <= 500 ? text : text[..500];
    }
}
