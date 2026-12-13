using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed record QueuedGuardianDelivery(
    long Id,
    int TenantId,
    long? SecurityAlertId,
    long? TheftIncidentId,
    string Channel,
    int EscalationLevel,
    string Recipient,
    int AttemptCount,
    string? Message,
    int? RecipientUserId = null);

public sealed record GuardianDeliveryOutcome(
    bool Success,
    string FinalStatus,
    string? ProviderReference,
    string? ResponsePayload,
    DateTime? NextRetryAtUtc);

public interface IGuardianDeliveryDispatcher
{
    Task<GuardianDeliveryOutcome> DispatchAsync(QueuedGuardianDelivery delivery, CancellationToken ct = default);
}

public sealed class GuardianDeliveryDispatcher(
    IEnumerable<INotificationChannelSender> channelSenders,
    IGuardianVoiceCallProvider voiceProvider,
    IGuardianRealtimePublisher realtimePublisher,
    ILogger<GuardianDeliveryDispatcher> logger) : IGuardianDeliveryDispatcher
{
    private const int MaxAttempts = 3;

    public async Task<GuardianDeliveryOutcome> DispatchAsync(
        QueuedGuardianDelivery delivery, CancellationToken ct = default)
    {
        var title = delivery.TheftIncidentId.HasValue
            ? "SheikhGo Guardian AI: Theft Emergency"
            : $"SheikhGo Guardian AI: Level {delivery.EscalationLevel} Security Alert";
        var body = string.IsNullOrWhiteSpace(delivery.Message)
            ? "Suspicious vehicle security activity detected by SheikhGo Guardian AI."
            : delivery.Message;

        var normalizedChannel = delivery.Channel.Trim();

        if (normalizedChannel.Equals("Soc", StringComparison.OrdinalIgnoreCase))
        {
            await realtimePublisher.PublishAsync(delivery.TenantId, "SocEscalationReceived", new
            {
                deliveryId = delivery.Id,
                alertId = delivery.SecurityAlertId,
                incidentId = delivery.TheftIncidentId,
                escalationLevel = delivery.EscalationLevel,
                title,
                message = body,
                timestampUtc = DateTime.UtcNow
            }, ct);

            return new GuardianDeliveryOutcome(true, "Sent", $"soc-signalr-{delivery.Id}", "Broadcast to SOC dashboard via SignalR.", null);
        }

        if (normalizedChannel.Equals("VoiceCall", StringComparison.OrdinalIgnoreCase))
        {
            var voiceResult = await voiceProvider.InitiateAlertCallAsync(
                delivery.Recipient, delivery.SecurityAlertId, body, ct);
            if (voiceResult.Success)
            {
                return new GuardianDeliveryOutcome(true, "Sent", voiceResult.ProviderReference, voiceResult.Details, null);
            }

            if (voiceResult.Status == "Unconfigured")
            {
                return new GuardianDeliveryOutcome(false, "Unconfigured", null, voiceResult.Details, null);
            }

            return BuildRetryOrFail(delivery.AttemptCount, voiceResult.Details);
        }

        var targetChannel = normalizedChannel.ToLowerInvariant() switch
        {
            "sms" or "emergencycontact" => NotificationChannels.Sms,
            "whatsapp" => NotificationChannels.WhatsApp,
            "push" => NotificationChannels.Push,
            "email" => NotificationChannels.Email,
            _ => normalizedChannel
        };

        var sender = channelSenders.FirstOrDefault(s =>
            string.Equals(s.Channel, targetChannel, StringComparison.OrdinalIgnoreCase));

        if (sender is null)
        {
            logger.LogWarning("No INotificationChannelSender registered for Guardian channel '{Channel}'.", targetChannel);
            return new GuardianDeliveryOutcome(false, "Failed", null, $"No sender registered for channel '{targetChannel}'.", null);
        }

        // Push is delivered to a user's registered devices; without a user there is no device to reach.
        if (targetChannel == NotificationChannels.Push && delivery.RecipientUserId is null)
        {
            return new GuardianDeliveryOutcome(
                false, "Failed", null,
                "Push needs the owner's user account. Set an owner on the vehicle's security profile.", null);
        }

        var isEmail = delivery.Recipient.Contains('@');
        var request = new ChannelSendRequest(
            NotificationId: (int)Math.Clamp(delivery.Id, 1, int.MaxValue),
            UserId: delivery.RecipientUserId,
            TenantId: delivery.TenantId,
            Title: title,
            Message: body,
            Channel: targetChannel,
            Email: isEmail ? delivery.Recipient : null,
            Phone: isEmail ? null : delivery.Recipient,
            TypeName: "GuardianSecurityAlert",
            Module: "GuardianAI",
            ReferenceId: (int?)delivery.SecurityAlertId ?? (int?)delivery.TheftIncidentId,
            // Guardian only reaches SMS for a high risk score: never capped, sent ahead of routine alerts.
            Priority: 4);

        try
        {
            var result = await sender.SendAsync(request, ct);

            // The sender reports "Skipped" as handled (company SMS switch off, cap reached).
            // Nothing went out, and a retry would not change that.
            if (string.Equals(result.Status, "Skipped", StringComparison.OrdinalIgnoreCase))
            {
                return new GuardianDeliveryOutcome(false, "Unconfigured", result.Provider ?? targetChannel, result.Response, null);
            }

            if (result.Success)
            {
                return new GuardianDeliveryOutcome(true, "Sent", result.Provider ?? targetChannel, result.Response, null);
            }

            if (string.Equals(result.Status, "Unconfigured", StringComparison.OrdinalIgnoreCase))
            {
                return new GuardianDeliveryOutcome(false, "Unconfigured", result.Provider ?? targetChannel, result.Response, null);
            }

            return BuildRetryOrFail(delivery.AttemptCount, result.Response ?? result.Status);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Guardian delivery #{Id} via {Channel} threw exception.", delivery.Id, targetChannel);
            return BuildRetryOrFail(delivery.AttemptCount, ex.Message);
        }
    }

    private static GuardianDeliveryOutcome BuildRetryOrFail(int currentAttempts, string? reason)
    {
        if (currentAttempts < MaxAttempts)
        {
            var delayMinutes = Math.Pow(2, currentAttempts); // 2m, 4m
            return new GuardianDeliveryOutcome(
                Success: false,
                FinalStatus: "RetryPending",
                ProviderReference: null,
                ResponsePayload: reason,
                NextRetryAtUtc: DateTime.UtcNow.AddMinutes(delayMinutes));
        }

        return new GuardianDeliveryOutcome(false, "Failed", null, reason, null);
    }
}
