using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Common.Interfaces;

public record NotificationCreateOptions(
    int? UserId,
    int? TenantId,
    string Title,
    string Message,
    NotificationType Type,
    int? ReferenceId = null,
    int Priority = 2,
    string Channel = "InApp",
    string? RecipientType = null,
    string? TemplateKey = null,
    bool SendNow = true,
    string? Email = null,
    string? Phone = null,
    string? Module = null,
    IReadOnlyDictionary<string, string>? Variables = null,
    IReadOnlyList<string>? Channels = null,
    bool? IsInboxVisible = null);

public record ChannelSendRequest(
    int NotificationId,
    int? UserId,
    int? TenantId,
    string Title,
    string Message,
    string Channel,
    string? Email = null,
    string? Phone = null,
    string? TemplateKey = null,
    // Carried into the FCM data block so a tap deep-links to the right item
    // instead of only opening the inbox.
    string? TypeName = null,
    string? Module = null,
    int? ReferenceId = null,
    // 4+ = critical. The SMS sender never caps these and asks the gateway to send them first.
    int? Priority = null);

public record ChannelSendResult(
    bool Success,
    string Status,
    string? Response,
    string? Provider = null,
    // Carrier/aggregator message id, set when the provider accepted the message and will DLR later.
    // Dispatchers should store this on the queue row so a later DLR webhook can match it.
    string? ProviderMessageId = null);

public interface INotificationChannelSender
{
    string Channel { get; }
    Task<ChannelSendResult> SendAsync(ChannelSendRequest request, CancellationToken cancellationToken = default);
}

public interface INotificationRealtimePublisher
{
    Task PublishToUserAsync(int userId, object payload, CancellationToken cancellationToken = default);
    Task PublishToDispatchersAsync(object payload, CancellationToken cancellationToken = default);
}

public interface INotificationService
{
    Task CreateAsync(
        int? userId,
        string title,
        string message,
        NotificationType type,
        int? referenceId = null,
        CancellationToken cancellationToken = default);

    Task CreateForAllAsync(
        string title,
        string message,
        NotificationType type,
        int? referenceId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Broadcast to all active tenant users across one or more channels.</summary>
    Task CreateForAllChannelsAsync(
        string title,
        string message,
        NotificationType type,
        IReadOnlyList<string> channels,
        int priority = 2,
        string? module = null,
        int? referenceId = null,
        string? templateKey = null,
        IReadOnlyDictionary<string, string>? variables = null,
        int? tenantId = null,
        CancellationToken cancellationToken = default);

    Task<int> CreateAndDispatchAsync(NotificationCreateOptions options, CancellationToken cancellationToken = default);

    Task DispatchByIdAsync(int notificationId, CancellationToken cancellationToken = default);

    Task DispatchPendingAsync(int maxBatch = 50, CancellationToken cancellationToken = default);

    /// <summary>Highest Priority among due pending non-InApp deliveries (0 if none).</summary>
    Task<int> PeekHighestPendingPriorityAsync(CancellationToken cancellationToken = default);

    Task InvalidateUnreadCacheAsync(int? userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// True when an SMS for the same alert already went to this number (a recipient without a user account)
    /// inside the cooldown.
    /// </summary>
    Task<bool> WasSmsSentToPhoneAsync(
        int tenantId,
        string phone,
        int? referenceId,
        string? templateKey,
        string title,
        int cooldownMinutes,
        CancellationToken cancellationToken = default);
}
