using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Channels;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Infrastructure.Services.GpsControl;

public sealed class TraccarGpsTransportProvider(ITraccarClient traccar) : IGpsTransportProvider
{
    public string Name => "Traccar";

    public bool CanHandle(string transport) =>
        string.Equals(transport, "Traccar", StringComparison.OrdinalIgnoreCase)
        || string.Equals(transport, "Auto", StringComparison.OrdinalIgnoreCase);

    public async Task<GpsTransportSendResult> SendAsync(
        GpsTransportSendRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.TraccarDeviceId is null or <= 0)
            return new GpsTransportSendResult(false, Name, null, "Device is not linked to Traccar.");

        var type = request.TraccarType ?? "custom";
        var attributes = request.Attributes;
        if (string.Equals(type, "custom", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(request.Payload)
            && (attributes is null || !attributes.ContainsKey("data")))
        {
            attributes = new Dictionary<string, object>(attributes ?? new Dictionary<string, object>())
            {
                ["data"] = request.Payload
            };
        }

        var sent = await traccar.SendCommandAsync(
            request.TraccarDeviceId.Value,
            type,
            attributes,
            cancellationToken);

        return sent
            ? new GpsTransportSendResult(true, Name, null, null)
            : new GpsTransportSendResult(false, Name, null, "Traccar dispatch failed.");
    }
}

/// <summary>
/// Tracker commands by SMS to the tracker's SIM, through the same HTTP gateway the notification
/// SMS channel uses. Off until <c>GpsCommands:Sms:Enabled</c> is true and that gateway is a real
/// HTTP provider; while off, the rendered command is kept on the job and nothing is sent.
/// </summary>
public sealed class SmsGpsTransportProvider(
    IGpsCommandChannels channels,
    IEnumerable<INotificationChannelSender> senders,
    ILogger<SmsGpsTransportProvider> logger) : IGpsTransportProvider
{
    public string Name => "Sms";

    public bool CanHandle(string transport) =>
        string.Equals(transport, "Sms", StringComparison.OrdinalIgnoreCase);

    public async Task<GpsTransportSendResult> SendAsync(
        GpsTransportSendRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!channels.SmsConfigured)
            return new GpsTransportSendResult(false, Name, null,
                "SMS gateway not connected. The command text is kept on the job for manual delivery.");

        if (string.IsNullOrWhiteSpace(request.SmsPhone))
            return new GpsTransportSendResult(false, Name, null, "The tracker has no SIM number.");

        var sender = senders.FirstOrDefault(s =>
            string.Equals(s.Channel, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase));
        if (sender is null)
            return new GpsTransportSendResult(false, Name, null, "SMS channel is not available.");

        // The command text is the whole message: the tracker parses it, so no title line is added.
        var result = await sender.SendAsync(new ChannelSendRequest(
            0, null, null, request.Payload, string.Empty, NotificationChannels.Sms, Phone: request.SmsPhone.Trim()), cancellationToken);

        if (!result.Success)
            logger.LogWarning("Tracker SMS not sent by {Provider}: {Response}", result.Provider, result.Response);

        return result.Success
            ? new GpsTransportSendResult(true, Name, result.Response, null)
            : new GpsTransportSendResult(false, Name, null, result.Response ?? "SMS gateway refused the message.");
    }
}

/// <summary>Reads the SMS switches once per request scope.</summary>
public sealed class GpsCommandChannels(IConfiguration configuration) : IGpsCommandChannels
{
    public bool SmsConfigured
    {
        get
        {
            if (!configuration.GetValue("GpsCommands:Sms:Enabled", false)) return false;
            var sms = configuration.GetSection("Notifications:Sms");
            return sms.GetValue("Enabled", false)
                   && string.Equals(sms.GetValue<string>("Provider"), "Http", StringComparison.OrdinalIgnoreCase)
                   && !string.IsNullOrWhiteSpace(sms.GetValue<string>("Http:BaseUrl"));
        }
    }
}

public sealed class SimulatorGpsTransportProvider : IGpsTransportProvider
{
    public string Name => "Simulator";

    public bool CanHandle(string transport) =>
        string.Equals(transport, "Simulator", StringComparison.OrdinalIgnoreCase);

    public Task<GpsTransportSendResult> SendAsync(
        GpsTransportSendRequest request,
        CancellationToken cancellationToken = default)
    {
        var canned = request.Payload.ToUpperInvariant() switch
        {
            var p when p.Contains("STATUS") =>
                "Battery:85%;GPS:OK;ACC:OFF;GSM:22;Speed:0;Relay:0",
            var p when p.Contains("VERSION") => "VERSION:EV26R_FW_1.2.0",
            var p when p.Contains("ICCID") => "ICCID:89860000000000000001",
            var p when p.Contains("IMSI") => "IMSI:310150123456789",
            var p when p.Contains("PARAM") => "PARAM:OK;HBT:60;APN:internet",
            var p when p.Contains("RELAY") => "RELAY OK",
            var p when p.Contains("RESET") => "RESET OK",
            _ => $"SIM_OK:{request.Payload}"
        };

        return Task.FromResult(new GpsTransportSendResult(true, Name, canned, null));
    }
}

/// <summary>Stub providers so non-Traccar transports can plug in later without ERP changes.</summary>
public sealed class StubGpsTransportProvider(string name) : IGpsTransportProvider
{
    public string Name { get; } = name;

    public bool CanHandle(string transport) =>
        string.Equals(transport, Name, StringComparison.OrdinalIgnoreCase);

    public Task<GpsTransportSendResult> SendAsync(
        GpsTransportSendRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new GpsTransportSendResult(
            false, Name, null, $"{Name} transport is not implemented yet (Stage 16 stub)."));
}

public sealed class GpsTransportRouter(IEnumerable<IGpsTransportProvider> providers) : IGpsTransportRouter
{
    public Task<GpsTransportSendResult> SendAsync(
        GpsTransportSendRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = providers.FirstOrDefault(p => p.CanHandle(request.Transport))
            ?? providers.FirstOrDefault(p => p.CanHandle("Traccar"));

        if (provider is null)
            return Task.FromResult(new GpsTransportSendResult(false, request.Transport, null, "No transport provider registered."));

        return provider.SendAsync(request, cancellationToken);
    }
}
