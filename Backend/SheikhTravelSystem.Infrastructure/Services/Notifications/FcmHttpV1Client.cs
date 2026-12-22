using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <param name="DeadTokens">Tokens Google says no longer exist (app removed or token replaced).</param>
public sealed record FcmSendOutcome(bool Success, string Detail, IReadOnlyList<string> DeadTokens);

/// <summary>
/// Minimal FCM HTTP v1 client using a Google service-account JSON file.
/// </summary>
public sealed class FcmHttpV1Client(IHttpClientFactory httpClientFactory, ILogger<FcmHttpV1Client> logger)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        // Omit a null `data` block so FCM does not reject the message.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private string? _cachedToken;
    private DateTime _tokenExpiresAt = DateTime.MinValue;
    private readonly object _gate = new();

    public async Task<FcmSendOutcome> SendAsync(
        string projectId,
        string credentialsPath,
        IReadOnlyList<string> tokens,
        string title,
        string body,
        IReadOnlyDictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        if (tokens.Count == 0)
            return new FcmSendOutcome(false, "No device tokens", []);

        var accessToken = await GetAccessTokenAsync(credentialsPath, cancellationToken);
        if (string.IsNullOrEmpty(accessToken))
            return new FcmSendOutcome(false, "Failed to obtain FCM access token", []);

        var client = httpClientFactory.CreateClient("FcmHttpV1");
        var sent = 0;
        var errors = new List<string>();
        var deadTokens = new List<string>();

        // FCM data values must be strings; drop any null/empty entries.
        var dataBlock = data?
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        foreach (var token in tokens.Distinct())
        {
            var payload = JsonSerializer.Serialize(new
            {
                message = new
                {
                    token,
                    notification = new { title, body },
                    data = dataBlock,
                    android = new
                    {
                        priority = "high",
                        notification = new { channel_id = "sheikhgo_default" }
                    },
                    apns = new { headers = new Dictionary<string, string> { ["apns-priority"] = "10" } }
                }
            }, JsonOpts);

            using var req = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://fcm.googleapis.com/v1/projects/{projectId}/messages:send")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            try
            {
                using var res = await client.SendAsync(req, cancellationToken);
                if (res.IsSuccessStatusCode)
                {
                    sent++;
                }
                else
                {
                    var err = await res.Content.ReadAsStringAsync(cancellationToken);
                    errors.Add($"{(int)res.StatusCode}: {Truncate(err, 120)}");
                    if (IsUnregistered(err))
                        deadTokens.Add(token);
                    logger.LogWarning("FCM send failed for token …{Suffix}: {Status} {Body}",
                        token.Length > 8 ? token[^8..] : token, (int)res.StatusCode, Truncate(err, 200));
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
                logger.LogWarning(ex, "FCM HTTP error");
            }
        }

        if (sent == 0)
            return new FcmSendOutcome(
                false, errors.Count > 0 ? string.Join("; ", errors.Take(3)) : "All FCM sends failed", deadTokens);

        return new FcmSendOutcome(true, $"FCM delivered to {sent}/{tokens.Count} token(s)", deadTokens);
    }

    /// <summary>
    /// True only for FCM's own UNREGISTERED error code. A bare 404 (wrong project) or a 400 (bad payload)
    /// says nothing about the token, so those never retire one.
    /// </summary>
    internal static bool IsUnregistered(string? errorBody)
    {
        if (string.IsNullOrWhiteSpace(errorBody))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(errorBody);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("error", out var error)
                || error.ValueKind != JsonValueKind.Object
                || !error.TryGetProperty("details", out var details)
                || details.ValueKind != JsonValueKind.Array)
                return false;

            return details.EnumerateArray().Any(d =>
                d.ValueKind == JsonValueKind.Object
                && d.TryGetProperty("errorCode", out var code)
                && code.ValueKind == JsonValueKind.String
                && code.GetString() == "UNREGISTERED");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<string?> GetAccessTokenAsync(string credentialsPath, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow < _tokenExpiresAt.AddMinutes(-2))
                return _cachedToken;
        }

        if (!File.Exists(credentialsPath))
        {
            logger.LogWarning("FCM credentials file not found: {Path}", credentialsPath);
            return null;
        }

        await using var stream = File.OpenRead(credentialsPath);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;
        var clientEmail = root.GetProperty("client_email").GetString();
        var privateKeyPem = root.GetProperty("private_key").GetString();
        var tokenUri = root.TryGetProperty("token_uri", out var tu)
            ? tu.GetString() ?? "https://oauth2.googleapis.com/token"
            : "https://oauth2.googleapis.com/token";

        if (string.IsNullOrWhiteSpace(clientEmail) || string.IsNullOrWhiteSpace(privateKeyPem))
            return null;

        var now = DateTime.UtcNow;
        var assertion = CreateServiceAccountJwt(clientEmail!, privateKeyPem!, now);

        var client = httpClientFactory.CreateClient("FcmHttpV1");
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
            ["assertion"] = assertion
        });

        using var res = await client.PostAsync(tokenUri, form, ct);
        var json = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            logger.LogWarning("Google OAuth token exchange failed: {Status} {Body}", (int)res.StatusCode, Truncate(json, 200));
            return null;
        }

        using var tokenDoc = JsonDocument.Parse(json);
        var accessToken = tokenDoc.RootElement.GetProperty("access_token").GetString();
        var expiresIn = tokenDoc.RootElement.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;

        lock (_gate)
        {
            _cachedToken = accessToken;
            _tokenExpiresAt = DateTime.UtcNow.AddSeconds(expiresIn);
        }

        return accessToken;
    }

    private static string CreateServiceAccountJwt(string clientEmail, string privateKeyPem, DateTime utcNow)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem.AsSpan());
        var key = new RsaSecurityKey(rsa);
        var creds = new SigningCredentials(key, SecurityAlgorithms.RsaSha256);

        var token = new JwtSecurityToken(
            issuer: clientEmail,
            audience: "https://oauth2.googleapis.com/token",
            claims:
            [
                new Claim("scope", "https://www.googleapis.com/auth/firebase.messaging"),
                new Claim(JwtRegisteredClaimNames.Sub, clientEmail)
            ],
            notBefore: utcNow,
            expires: utcNow.AddMinutes(55),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";
}
