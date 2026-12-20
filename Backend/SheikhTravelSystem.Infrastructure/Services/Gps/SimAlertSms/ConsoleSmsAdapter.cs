using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms;

/// <summary>
/// Dev / unconfigured default. Logs the would-be send and reports Unconfigured so the queue row
/// moves to terminal Unconfigured — never falsely to Delivered.
/// </summary>
public sealed class ConsoleSmsAdapter(ILogger<ConsoleSmsAdapter> logger) : ISmsGatewayAdapter
{
    public string ProviderKey => "Console";

    public Task<SmsSendResult> SendAsync(SmsSendRequest request, CancellationToken ct = default)
    {
        logger.LogInformation(
            "SMS[Console] would send queue #{QueueId} tenant {Tenant} → {Phone} sender={Sender} body=\"{Body}\"",
            request.QueueId, request.TenantId, PhoneMasker.MaskLastThree(request.ToPhone),
            request.SenderId ?? "(none)", request.Body);
        return Task.FromResult(new SmsSendResult(
            Accepted: false,
            ProviderMessageId: null,
            Status: "Unconfigured",
            FailReason: "Console adapter — no live SMS provider configured.",
            RawResponse: null));
    }

    public Task<bool> VerifyDlrSignatureAsync(SmsDlrInput input, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<SmsDlrPayload?> ParseDlrAsync(SmsDlrInput input, CancellationToken ct = default) =>
        Task.FromResult<SmsDlrPayload?>(null);
}
