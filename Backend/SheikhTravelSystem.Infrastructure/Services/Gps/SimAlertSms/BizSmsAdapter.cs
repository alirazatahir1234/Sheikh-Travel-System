using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms;

/// <summary>
/// BizSMS (bizsms.pk) send-SMS adapter.
///
/// SEND is implemented against the public cURL example: POST https://api.bizsms.pk/v1/send
/// (form-encoded: api_key, sender, recipient, message), response JSON { status, message_id }.
///
/// DLR webhook payload shape and signature mechanism are NOT documented publicly; the methods
/// <see cref="VerifyDlrSignatureAsync"/> and <see cref="ParseDlrAsync"/> throw
/// <see cref="NotImplementedException"/> until BizSMS support confirms them in writing.
/// This is a deliberate guard: silently accepting a DLR we cannot verify would violate the
/// guardrail that "gateway accepted" is not "delivered".
/// </summary>
public sealed class BizSmsAdapter(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<BizSmsAdapter> logger) : ISmsGatewayAdapter
{
    public const string HttpClientName = "SheikhGoBizSms";
    public string ProviderKey => "BizSMS";

    public async Task<SmsSendResult> SendAsync(SmsSendRequest request, CancellationToken ct = default)
    {
        var section = configuration.GetSection("Notifications:Sms:BizSms");
        var baseUrl = section.GetValue<string>("BaseUrl");
        var apiKey = section.GetValue<string>("ApiKey");
        var defaultSender = section.GetValue<string>("DefaultSender");
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey))
        {
            return new SmsSendResult(false, null, "Unconfigured",
                "Notifications:Sms:BizSms:BaseUrl or :ApiKey is missing (set via user-secrets or Key Vault).", null);
        }

        var sender = request.SenderId ?? defaultSender;
        var form = new Dictionary<string, string>
        {
            ["api_key"] = apiKey,
            ["recipient"] = request.ToPhone,
            ["message"] = request.Body,
        };
        if (!string.IsNullOrWhiteSpace(sender))
            form["sender"] = sender;

        var client = httpClientFactory.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl) { Content = new FormUrlEncodedContent(form) };
        try
        {
            using var response = await client.SendAsync(req, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "SMS[BizSMS] HTTP {Status} for queue #{QueueId} → {Phone}: {Body}",
                    (int)response.StatusCode, request.QueueId,
                    PhoneMasker.MaskLastThree(request.ToPhone), Truncate(body, 200));
                return new SmsSendResult(false, null, "Failed",
                    $"HTTP {(int)response.StatusCode}: {Truncate(body, 160)}", Truncate(body, 300));
            }

            var (ok, msgId, parseErr) = TryParseAcceptResponse(body);
            if (!ok)
            {
                return new SmsSendResult(false, null, "Failed",
                    parseErr ?? "Could not parse BizSMS response.", Truncate(body, 300));
            }

            logger.LogInformation(
                "SMS[BizSMS] accepted queue #{QueueId} → {Phone}, messageId={MessageId}",
                request.QueueId, PhoneMasker.MaskLastThree(request.ToPhone), msgId);

            return new SmsSendResult(true, msgId, "Sent", null, Truncate(body, 300));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMS[BizSMS] send failed for queue #{QueueId}", request.QueueId);
            return new SmsSendResult(false, null, "Failed", ex.Message, null);
        }
    }

    private static (bool ok, string? messageId, string? error) TryParseAcceptResponse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return (false, null, "Empty response body.");
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            // Marketing cURL example shows { status, message_id }. Accept both snake_case and camelCase.
            var status = TryGetString(root, "status") ?? TryGetString(root, "Status");
            var messageId = TryGetString(root, "message_id") ?? TryGetString(root, "messageId")
                            ?? TryGetString(root, "id");
            if (string.IsNullOrWhiteSpace(status))
                return (false, null, "No 'status' field in response.");
            if (!string.Equals(status, "queued", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(status, "accepted", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
                return (false, null, $"Provider rejected: status='{status}'.");
            if (string.IsNullOrWhiteSpace(messageId))
                return (false, null, "No 'message_id' in accepted response.");
            return (true, messageId, null);
        }
        catch (JsonException ex)
        {
            return (false, null, $"Non-JSON response: {ex.Message}");
        }
    }

    private static string? TryGetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Truncate(string? s, int max) =>
        string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max] + "…";

    public Task<bool> VerifyDlrSignatureAsync(SmsDlrInput input, CancellationToken ct = default) =>
        throw new NotImplementedException(
            "BizSMS DLR webhook signature scheme is not public. "
            + "Add verification here only after BizSMS support confirms HMAC/shared-secret format in writing.");

    public Task<SmsDlrPayload?> ParseDlrAsync(SmsDlrInput input, CancellationToken ct = default) =>
        throw new NotImplementedException(
            "BizSMS DLR webhook payload shape is not public. "
            + "Implement only against a written spec from BizSMS support. "
            + "Until then DLR rows remain Sent and the configurable optimistic-delivery timeout (if any) handles terminal state.");
}
