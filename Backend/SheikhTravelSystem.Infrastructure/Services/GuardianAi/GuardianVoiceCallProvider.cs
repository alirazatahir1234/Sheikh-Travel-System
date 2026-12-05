using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianVoiceOptions
{
    public const string SectionName = "GuardianVoice";

    public bool Enabled { get; set; }
    public string? Provider { get; set; } = "Twilio";
    public string? AccountSid { get; set; }
    public string? AuthToken { get; set; }
    public string? FromNumber { get; set; }
    public string? DtmfCallbackUrl { get; set; }
}

public static class GuardianVoiceSecurity
{
    public static string ComputeCallbackSignature(long alertId, string authToken)
    {
        var keyBytes = Encoding.UTF8.GetBytes(authToken.Trim());
        var payloadBytes = Encoding.UTF8.GetBytes($"guardian-dtmf:{alertId}");
        using var hmac = new HMACSHA256(keyBytes);
        return Convert.ToHexString(hmac.ComputeHash(payloadBytes)).ToLowerInvariant();
    }

    public static bool VerifyCallbackSignature(long alertId, string? signature, string? authToken)
    {
        if (alertId <= 0 || string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(authToken))
            return false;

        var expected = Encoding.UTF8.GetBytes(ComputeCallbackSignature(alertId, authToken));
        var actual = Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}

public sealed record VoiceCallDispatchResult(
    bool Success,
    string Status,
    string? ProviderReference,
    string? Details);

public interface IGuardianVoiceCallProvider
{
    Task<VoiceCallDispatchResult> InitiateAlertCallAsync(
        string toPhoneNumber,
        long? alertId,
        string message,
        CancellationToken ct = default);
}

public sealed class TwilioGuardianVoiceCallProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<GuardianVoiceOptions> options,
    ILogger<TwilioGuardianVoiceCallProvider> logger) : IGuardianVoiceCallProvider
{
    public const string HttpClientName = "GuardianVoice";

    public async Task<VoiceCallDispatchResult> InitiateAlertCallAsync(
        string toPhoneNumber,
        long? alertId,
        string message,
        CancellationToken ct = default)
    {
        var opts = options.Value;
        if (!opts.Enabled
            || string.IsNullOrWhiteSpace(opts.AccountSid)
            || string.IsNullOrWhiteSpace(opts.AuthToken)
            || string.IsNullOrWhiteSpace(opts.FromNumber))
        {
            return new VoiceCallDispatchResult(
                Success: false,
                Status: "Unconfigured",
                ProviderReference: null,
                Details: "GuardianVoice provider credentials are not configured.");
        }

        var safeText = System.Security.SecurityElement.Escape(
            string.IsNullOrWhiteSpace(message)
                ? "Security Alert from SheikhGo Guardian AI. Your vehicle has detected unauthorized movement."
                : message);

        var actionAttr = string.Empty;
        if (!string.IsNullOrWhiteSpace(opts.DtmfCallbackUrl) && alertId is > 0)
        {
            var sig = GuardianVoiceSecurity.ComputeCallbackSignature(alertId.Value, opts.AuthToken);
            var separator = opts.DtmfCallbackUrl.Contains('?') ? "&" : "?";
            var signedUrl = $"{opts.DtmfCallbackUrl}{separator}alertId={alertId.Value}&sig={sig}";
            actionAttr = $" action=\"{System.Security.SecurityElement.Escape(signedUrl)}\" method=\"POST\"";
        }

        var twiml =
            $"<Response><Gather numDigits=\"1\"{actionAttr}>" +
            $"<Say>{safeText} If this activity is authorized, press 1. If you suspect vehicle theft, press 2 to report an emergency.</Say>" +
            "</Gather><Say>No response received. Escalating to your emergency contacts.</Say></Response>";

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            var url = $"https://api.twilio.com/2010-04-01/Accounts/{opts.AccountSid.Trim()}/Calls.json";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{opts.AccountSid.Trim()}:{opts.AuthToken.Trim()}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
            req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = toPhoneNumber.Trim(),
                ["From"] = opts.FromNumber.Trim(),
                ["Twiml"] = twiml
            });

            using var resp = await client.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                logger.LogWarning("Guardian voice call failed ({Status}): {Body}", resp.StatusCode, body);
                return new VoiceCallDispatchResult(false, "Failed", null, $"HTTP {(int)resp.StatusCode}");
            }

            string? sid = null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("sid", out var sidProp))
                    sid = sidProp.GetString();
            }
            catch { /* non-JSON body ignored */ }

            return new VoiceCallDispatchResult(true, "Sent", sid ?? "twilio-call", "Automated voice call initiated.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Guardian voice call exception for {Phone}", toPhoneNumber);
            return new VoiceCallDispatchResult(false, "Failed", null, ex.Message);
        }
    }
}
