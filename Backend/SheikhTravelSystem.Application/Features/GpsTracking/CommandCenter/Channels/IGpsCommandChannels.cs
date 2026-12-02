namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Channels;

/// <summary>Which delivery channels for tracker commands are switched on for this installation.</summary>
public interface IGpsCommandChannels
{
    /// <summary>
    /// True only when SMS to trackers is switched on (<c>GpsCommands:Sms:Enabled</c>) and the SMS
    /// gateway under <c>Notifications:Sms</c> is a real HTTP provider with an address. The console
    /// provider only writes to the log, so it does not count.
    /// </summary>
    bool SmsConfigured { get; }
}

public sealed record CommandChannelsDto(bool Gprs, bool Sms);
