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
    public string? StatusCallbackUrl { get; set; }
    public bool RequireTwilioSignature { get; set; } = true;
}

public static class GuardianVoiceSecurity
{
    public static string ComputeCallbackSignature(long alertId, string authToken)
        => ComputeScopedSignature("guardian-dtmf", alertId, authToken);

    public static bool VerifyCallbackSignature(long alertId, string? signature, string? authToken)
        => VerifyScopedSignature("guardian-dtmf", alertId, signature, authToken);

    public static string ComputeStatusCallbackSignature(long alertId, string authToken)
        => ComputeScopedSignature("guardian-status", alertId, authToken);

    public static bool VerifyStatusCallbackSignature(long alertId, string? signature, string? authToken)
        => VerifyScopedSignature("guardian-status", alertId, signature, authToken);

    /// <summary>
    /// Computes Twilio's standard X-Twilio-Signature (HMAC-SHA1 over full request URL + sorted POST form params).
    /// </summary>
    public static string ComputeTwilioRequestSignature(
        string fullRequestUrl,
        IEnumerable<KeyValuePair<string, string>> formParameters,
        string authToken)
    {
        var sb = new StringBuilder(fullRequestUrl.Trim());
        foreach (var pair in formParameters.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            sb.Append(pair.Key);
            sb.Append(pair.Value);
        }

        var keyBytes = Encoding.UTF8.GetBytes(authToken.Trim());
        var dataBytes = Encoding.UTF8.GetBytes(sb.ToString());
        using var hmac = new HMACSHA1(keyBytes);
        return Convert.ToBase64String(hmac.ComputeHash(dataBytes));
    }

    public static bool VerifyTwilioRequestSignature(
        string fullRequestUrl,
        IEnumerable<KeyValuePair<string, string>> formParameters,
        string? headerSignature,
        string? authToken)
    {
        if (string.IsNullOrWhiteSpace(fullRequestUrl)
            || string.IsNullOrWhiteSpace(headerSignature)
            || string.IsNullOrWhiteSpace(authToken))
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(
            ComputeTwilioRequestSignature(fullRequestUrl, formParameters, authToken));
        var actual = Encoding.UTF8.GetBytes(headerSignature.Trim());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static string ComputeScopedSignature(string scope, long alertId, string authToken)
    {
        var keyBytes = Encoding.UTF8.GetBytes(authToken.Trim());
        var payloadBytes = Encoding.UTF8.GetBytes($"{scope}:{alertId}");
        using var hmac = new HMACSHA256(keyBytes);
        return Convert.ToHexString(hmac.ComputeHash(payloadBytes)).ToLowerInvariant();
    }

    private static bool VerifyScopedSignature(string scope, long alertId, string? signature, string? authToken)
    {
        if (alertId <= 0 || string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(authToken))
            return false;

        var expected = Encoding.UTF8.GetBytes(ComputeScopedSignature(scope, alertId, authToken));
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

            var formFields = new List<KeyValuePair<string, string>>
            {
                new("To", toPhoneNumber.Trim()),
                new("From", opts.FromNumber.Trim()),
                new("Twiml", twiml)
            };

            var statusCallbackBase = !string.IsNullOrWhiteSpace(opts.StatusCallbackUrl)
                ? opts.StatusCallbackUrl.Trim()
                : (!string.IsNullOrWhiteSpace(opts.DtmfCallbackUrl) && opts.DtmfCallbackUrl.Contains("/voice/dtmf", StringComparison.OrdinalIgnoreCase)
                    ? opts.DtmfCallbackUrl.Replace("/voice/dtmf", "/voice/status", StringComparison.OrdinalIgnoreCase)
                    : null);

            if (!string.IsNullOrWhiteSpace(statusCallbackBase) && alertId is > 0)
            {
                var statusSig = GuardianVoiceSecurity.ComputeStatusCallbackSignature(alertId.Value, opts.AuthToken);
                var sep = statusCallbackBase.Contains('?') ? "&" : "?";
                formFields.Add(new("StatusCallback", $"{statusCallbackBase}{sep}alertId={alertId.Value}&sig={statusSig}"));
                formFields.Add(new("StatusCallbackMethod", "POST"));
                formFields.Add(new("StatusCallbackEvent", "completed"));
            }

            req.Content = new FormUrlEncodedContent(formFields);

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
            logger.LogWarning(ex, "Guardian voice call exception for {Phone}", PhoneMasker.MaskLastThree(toPhoneNumber));
            return new VoiceCallDispatchResult(false, "Failed", null, ex.Message);
        }
    }
}
