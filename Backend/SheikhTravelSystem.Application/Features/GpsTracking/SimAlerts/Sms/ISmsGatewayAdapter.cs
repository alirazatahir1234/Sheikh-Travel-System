namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;

/// <summary>
/// Request handed to a provider adapter to send one SMS. The adapter owns payload shape, auth, and transport.
/// </summary>
public sealed record SmsSendRequest(
    long QueueId,
    int TenantId,
    string ToPhone,
    string Body,
    string? SenderId,
    string Priority);

/// <summary>
/// Result returned by a provider adapter after an attempted send.
/// Accepted = true only if the provider ACCEPTED the message. This is NOT delivery confirmation;
/// delivery is confirmed by a later <see cref="SmsDlrPayload"/> callback.
/// </summary>
public sealed record SmsSendResult(
    bool Accepted,
    string? ProviderMessageId,
    string Status, // "Sent" (accepted) | "Failed" | "Unconfigured"
    string? FailReason,
    string? RawResponse);

/// <summary>
/// Provider-agnostic snapshot of an incoming DLR webhook request. The API layer builds this
/// from <c>HttpRequest</c> and hands it to the adapter — keeps Application free of ASP.NET Core.
/// </summary>
public sealed record SmsDlrInput(
    IReadOnlyDictionary<string, string> Headers,
    IReadOnlyDictionary<string, string> Query,
    string? Body,
    string? ContentType);

/// <summary>
/// Parsed delivery-receipt payload returned by an adapter after a verified DLR.
/// </summary>
public sealed record SmsDlrPayload(
    string ProviderMessageId,
    string DeliveryStatus, // "Delivered" | "Failed" | "Expired"
    string? FailReason,
    DateTime? ReceivedAtUtc);

/// <summary>
/// One SMS provider adapter. Keep concrete adapters free of cross-cutting concerns
/// (queue, logging, DLR persistence) — those live in <c>SmsGatewayDispatcher</c>
/// and the DLR controller. An adapter owns transport + payload shape + signature verification only.
/// </summary>
public interface ISmsGatewayAdapter
{
    /// <summary>Provider key used in configuration (<c>Notifications:Sms:Provider</c>) and the DLR webhook route.</summary>
    string ProviderKey { get; }

    Task<SmsSendResult> SendAsync(SmsSendRequest request, CancellationToken ct = default);

    /// <summary>Verify authenticity of a DLR callback (HMAC, shared secret, or IP allowlist).</summary>
    Task<bool> VerifyDlrSignatureAsync(SmsDlrInput input, CancellationToken ct = default);

    /// <summary>Parse a verified DLR callback into a provider-neutral payload.</summary>
    Task<SmsDlrPayload?> ParseDlrAsync(SmsDlrInput input, CancellationToken ct = default);
}
