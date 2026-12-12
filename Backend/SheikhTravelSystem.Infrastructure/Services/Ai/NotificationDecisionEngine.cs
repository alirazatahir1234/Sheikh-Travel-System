using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Services.Notifications;

namespace SheikhTravelSystem.Infrastructure.Services.Ai;

public sealed class NotificationDecisionEngine(
    IDbConnectionFactory dbFactory,
    IDistributedCache cache,
    INotificationService notifications,
    NotificationRecipientResolver recipientResolver,
    IUserPresenceService presence,
    IAlertNotificationAudit alertAudit,
    IAiManagementService aiManagement,
    ITenantContext tenantContext,
    INotificationPreferencesRepository preferencesRepo,
    ITenantTimeZoneResolver timeZones,
    ISmsDeliveryPolicy smsPolicy,
    ILogger<NotificationDecisionEngine> logger) : INotificationDecisionEngine
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<NotificationDecisionResult> EvaluateAsync(
        NotificationDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        var resolvedTenantId = request.TenantId ?? tenantContext.TenantId;
        if (resolvedTenantId is null or <= 0)
        {
            logger.LogWarning(
                "Notification decision skipped: missing tenant for event {EventType}",
                request.EventType);
            return new NotificationDecisionResult(
                false, "Suppress", "Tenant required",
                request.SuggestedPriority ?? 2,
                []);
        }

        var tenantId = resolvedTenantId.Value;
        var config = await aiManagement.GetConfigAsync(tenantId, cancellationToken);
        if (!config.DecisionEngineEnabled)
        {
            return new NotificationDecisionResult(
                true, "Bypass", "Decision engine disabled",
                request.SuggestedPriority ?? 2,
                NotificationChannels.OrderForDispatch(request.RequestedChannels));
        }

        using var connection = dbFactory.CreateConnection();
        var rule = await connection.QuerySingleOrDefaultAsync<CooldownRuleRow>(
            new CommandDefinition("""
                SELECT TOP 1 CooldownMinutes, MinPriority, ChannelsJson, CorrelateWith
                FROM AiCooldownRules
                WHERE IsActive = 1 AND EventType = @EventType
                  AND (TenantId = @TenantId OR TenantId IS NULL)
                ORDER BY CASE WHEN TenantId IS NULL THEN 1 ELSE 0 END
                """,
                new { request.EventType, TenantId = tenantId },
                cancellationToken: cancellationToken));

        var cooldownMinutes = rule?.CooldownMinutes ?? DefaultCooldown(request.EventType);
        var minPriority = rule?.MinPriority ?? 1;
        var priority = Math.Max(request.SuggestedPriority ?? InferPriority(request.EventType), minPriority);

        var channels = ParseChannels(rule?.ChannelsJson, request.RequestedChannels, priority);

        // The company's own SMS switch (Settings → Notifications). When it is off no SMS row is
        // created at all, so the delivery history is not filled with SMS that could never go out.
        if (channels.Contains(NotificationChannels.Sms, StringComparer.OrdinalIgnoreCase)
            && !await smsPolicy.IsCompanySmsEnabledAsync(tenantId, cancellationToken))
        {
            channels = channels
                .Where(c => !string.Equals(c, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        // Tenant-level notification preferences — apply once per event. Unknown event types
        // and untouched tenants resolve to ResolvedNotificationPreference.SystemDefault
        // (everything on, no quiet hours), so this is a no-op until an admin opens the
        // settings page. Critical events (priority >= 4) with CriticalOverride still
        // bypass the toggles and quiet hours, so a theft/SOS alert is never silenced by
        // a routine channel toggle.
        var preference = await preferencesRepo.ResolveAsync(tenantId, request.EventType, cancellationToken);
        var isCriticalOverride = preference.CriticalOverride && priority >= 4;
        if (!isCriticalOverride)
        {
            var filtered = ApplyPreference(channels, preference);
            if (filtered.Count < channels.Count)
            {
                channels = filtered;
            }

            // Quiet hours drop SMS only — push and web are less intrusive at night and keep
            // the user informed when they open the app. Tenant timezone comes from the
            // existing resolver so a 22:00 start means local 22:00, not UTC.
            if (channels.Contains(NotificationChannels.Sms, StringComparer.OrdinalIgnoreCase))
            {
                var tz = await timeZones.GetTenantTimeZoneAsync(tenantId, cancellationToken);
                var localHour = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Hour;
                if (preference.IsInQuietHours(localHour))
                {
                    channels = channels
                        .Where(c => !string.Equals(c, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }
            }
        }

        if (channels.Count == 0)
        {
            await WriteAuditAsync(tenantId, request, "Suppress", "Tenant preference blocked every channel", priority, [], null, cancellationToken);
            return new NotificationDecisionResult(false, "Suppress", "Tenant preference blocked every channel", priority, [], null);
        }

        var cooldownKey = string.IsNullOrWhiteSpace(request.CooldownScope)
            ? $"ai:cd:{tenantId}:{request.EventType}:{request.ReferenceId ?? 0}"
            : $"ai:cd:{tenantId}:{request.EventType}:{request.ReferenceId ?? 0}:{request.CooldownScope}";

        if (cooldownMinutes > 0)
        {
            try
            {
                var existing = await cache.GetStringAsync(cooldownKey, cancellationToken);
                if (!string.IsNullOrEmpty(existing))
                {
                    await WriteAuditAsync(tenantId, request, "Suppress", "Cooldown active", priority, [], cooldownKey, cancellationToken);
                    return new NotificationDecisionResult(false, "Suppress", "Cooldown active", priority, [], cooldownKey);
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Redis optional — skip cooldown when cache unavailable
            }
        }

        // Correlation: if a related open critical already notified recently, suppress medium siblings
        if (!string.IsNullOrWhiteSpace(rule?.CorrelateWith) && request.ReferenceId is int refId)
        {
            var related = rule!.CorrelateWith!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var rel in related)
            {
                var relKey = $"ai:cd:{tenantId}:{rel}:{refId}";
                try
                {
                    if (!string.IsNullOrEmpty(await cache.GetStringAsync(relKey, cancellationToken)))
                    {
                        await WriteAuditAsync(tenantId, request, "Correlate", $"Correlated with {rel}", priority, [], cooldownKey, cancellationToken);
                        return new NotificationDecisionResult(false, "Correlate", $"Suppressed — correlated with {rel}", priority, [], cooldownKey);
                    }
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // Redis optional
                }
            }
        }

        if (request.TargetUserId is int uid)
            channels = (await presence.SelectChannelsAsync(uid, priority, channels, cancellationToken)).ToList();

        if (channels.Count == 0)
        {
            await WriteAuditAsync(tenantId, request, "Skip", "No channels after policy", priority, [], cooldownKey, cancellationToken);
            return new NotificationDecisionResult(false, "Skip", "No channels after preference/presence policy", priority, [], cooldownKey);
        }

        if (cooldownMinutes > 0)
        {
            try
            {
                await cache.SetStringAsync(
                    cooldownKey, "1",
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(cooldownMinutes) },
                    cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Redis optional
            }
        }

        await WriteAuditAsync(tenantId, request, "Notify", "Allowed", priority, channels, cooldownKey, cancellationToken);
        return new NotificationDecisionResult(true, "Notify", "Allowed", priority, channels, cooldownKey);
    }

    public async Task<int> DispatchIfAllowedAsync(
        NotificationDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantId = request.TenantId ?? tenantContext.TenantId;
        if (tenantId is not int tid || tid <= 0)
        {
            logger.LogDebug(
                "Skipping notification dispatch for {EventType}: no tenant context (background/hosted callers must pass TenantId).",
                request.EventType);
            return 0;
        }

        var decision = await EvaluateAsync(request with { TenantId = tid }, cancellationToken);
        if (!decision.ShouldNotify)
        {
            logger.LogDebug("Notification suppressed ({Decision}): {EventType} — {Reason}",
                decision.Decision, request.EventType, decision.Reason);
            return 0;
        }

        if (request.Broadcast)
        {
            if (!NotificationRecipientPolicy.AllowsBroadcast(request.EventType))
            {
                logger.LogWarning("Rejected broadcast for non-system event {EventType}", request.EventType);
                return 0;
            }

            await notifications.CreateForAllChannelsAsync(
                request.Title, request.Message, request.Type, decision.Channels,
                decision.Priority, ModuleFor(request.EventType), request.ReferenceId,
                templateKey: TemplateFor(request.EventType),
                tenantId: tid,
                cancellationToken: cancellationToken);

            if (request.AlertEventId is int alertId)
            {
                foreach (var ch in decision.Channels)
                    await alertAudit.LogAsync(alertId, ch, null, "Sent", null, cancellationToken);
            }

            return decision.Channels.Count;
        }

        var recipientIds = await recipientResolver.ResolveUserIdsAsync(request, tid, cancellationToken);
        if (recipientIds.Count == 0)
        {
            logger.LogWarning(
                "Notification {EventType} ref {ReferenceId} produced zero recipients for tenant {TenantId}",
                request.EventType, request.ReferenceId, tid);
            return 0;
        }

        var orderedChannels = NotificationChannels.OrderForDispatch(decision.Channels);
        var count = 0;
        foreach (var userId in recipientIds)
        {
            var inboxCreated = false;
            foreach (var channel in orderedChannels)
            {
                if (!await alertAudit.IsAlertTypeEnabledAsync(userId, request.EventType, channel, cancellationToken))
                    continue;

                var templateKey = TemplateFor(request.EventType);
                // A scoped request (one geofence) is deduplicated by its caller and by the scoped cooldown key; the
                // per-vehicle history check would swallow the second zone's alert.
                if (string.IsNullOrWhiteSpace(request.CooldownScope) && await AlreadyDispatchedAsync(
                        userId, tid, request.ReferenceId, templateKey, request.Title, channel,
                        DefaultCooldown(request.EventType), cancellationToken))
                {
                    logger.LogDebug(
                        "Skip duplicate {Channel} for user {UserId} event {EventType} ref {ReferenceId}",
                        channel, userId, request.EventType, request.ReferenceId);
                    continue;
                }

                // InApp/Browser/Push: deliver immediately for realtime UX.
                // Email/SMS/WhatsApp: queue for NotificationDispatchHostedService so
                // SMTP latency cannot block driver actions (Accept Trip times out at 20s).
                var createdId = await notifications.CreateAndDispatchAsync(new NotificationCreateOptions(
                    userId, tid, request.Title, request.Message, request.Type, request.ReferenceId,
                    decision.Priority, channel, Module: ModuleFor(request.EventType),
                    TemplateKey: templateKey,
                    SendNow: IsRealtimeChannel(channel),
                    Channels: orderedChannels,
                    IsInboxVisible: !inboxCreated), cancellationToken);

                if (createdId > 0)
                {
                    inboxCreated = true;

                    if (request.AlertEventId is int alertId)
                        await alertAudit.LogAsync(alertId, channel, userId.ToString(), "Sent", null, cancellationToken);

                    count++;
                }
            }
        }
        return count;
    }

    private async Task<bool> AlreadyDispatchedAsync(
        int userId,
        int tenantId,
        int? referenceId,
        string? templateKey,
        string title,
        string channel,
        int cooldownMinutes,
        CancellationToken cancellationToken)
    {
        if (referenceId is null || cooldownMinutes <= 0)
            return false;

        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM Notifications
                WHERE UserId = @UserId
                  AND TenantId = @TenantId
                  AND IsDeleted = 0
                  AND ReferenceId = @ReferenceId
                  AND ISNULL(TemplateKey, '') = ISNULL(@TemplateKey, '')
                  AND (@TemplateKey IS NOT NULL OR Title = @Title)
                  AND ISNULL(Channel, 'InApp') = @Channel
                  AND CreatedAt >= DATEADD(MINUTE, -@CooldownMinutes, GETUTCDATE())
            ) THEN 1 ELSE 0 END
            """,
            new
            {
                UserId = userId,
                TenantId = tenantId,
                ReferenceId = referenceId.Value,
                TemplateKey = templateKey,
                Title = NotificationChannels.CollapseDuplicateTitlePrefix(title),
                Channel = channel,
                CooldownMinutes = Math.Max(cooldownMinutes, 1)
            },
            cancellationToken: cancellationToken));
    }

    private async Task WriteAuditAsync(
        int tenantId, NotificationDecisionRequest request, string decision, string reason,
        int priority, IReadOnlyList<string> channels, string? cooldownKey, CancellationToken ct)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO AiDecisionAudit
                (TenantId, EventType, ReferenceType, ReferenceId, Decision, Reason, Priority, ChannelsJson, CooldownKey, CreatedAt)
            VALUES
                (@TenantId, @EventType, @ReferenceType, @ReferenceId, @Decision, @Reason, @Priority, @ChannelsJson, @CooldownKey, GETUTCDATE())
            """,
            new
            {
                TenantId = tenantId,
                request.EventType,
                ReferenceType = request.AlertEventId is not null ? "GpsAlertEvent" : "Entity",
                request.ReferenceId,
                Decision = decision,
                Reason = reason,
                Priority = priority,
                ChannelsJson = JsonSerializer.Serialize(channels, JsonOpts),
                CooldownKey = cooldownKey
            },
            cancellationToken: ct));
    }

    private static int DefaultCooldown(string eventType) => eventType.ToLowerInvariant() switch
    {
        "sos" => 1,
        "vehicle_offline" => 30,
        "speed_exceeded" or "road_speed_exceeded" => 15,
        "ignition_on" or "ignition_off" => 5,
        "harsh_braking" => 10,
        "low_fuel" or "low_battery" => 60,
        "fuel_station_stop" => 120,
        "fuel_fraud" => 60,
        "compliance_reminder" => 1440,
        "trip_created" or "trip_started" or "trip_completed" or "trip_driver_arriving"
            or "trip_delayed" or "trip_cancelled" or "trip_updated" or "trip_driver_assigned" => 1,
        _ => 5
    };

    private static int InferPriority(string eventType) => eventType.ToLowerInvariant() switch
    {
        "sos" => 4,
        "vehicle_offline" or "speed_exceeded" or "road_speed_exceeded"
            or "ignition_on" or "ignition_off" or "harsh_braking" or "compliance_reminder" => 3,
        _ => 2
    };

    private static string ModuleFor(string eventType) => eventType.ToLowerInvariant() switch
    {
        "booking_created" => "Booking",
        "trip_created" or "trip_driver_assigned" or "trip_started" or "trip_completed"
            or "trip_delayed" or "trip_cancelled" or "trip_updated" or "trip_driver_arriving" => "Trip",
        "payment_received" => "Finance",
        "compliance_reminder" => "Compliance",
        _ => "Fleet"
    };

    private static string? TemplateFor(string eventType) => eventType.ToLowerInvariant() switch
    {
        "sos" => "sos_alert",
        "speed_exceeded" or "road_speed_exceeded" => "speed_alert",
        "ignition_on" => "ignition_on_alert",
        "ignition_off" => "ignition_off_alert",
        "harsh_braking" => "harsh_braking_alert",
        "vehicle_offline" => "vehicle_offline",
        "geofence_enter" => "geofence_enter_alert",
        "geofence_exit" => "geofence_exit_alert",
        "booking_created" => "booking_created",
        "trip_created" => "trip_created",
        "trip_driver_assigned" => "trip_driver_assigned",
        "trip_started" => "trip_started",
        "trip_completed" => "trip_completed",
        "trip_delayed" => "trip_delayed",
        "trip_cancelled" => "trip_cancelled",
        "trip_updated" => "trip_updated",
        "trip_driver_arriving" => "trip_driver_arriving",
        "payment_received" => "payment_received",
        "compliance_reminder" => "compliance_reminder",
        _ => null
    };

    private static bool IsRealtimeChannel(string channel) =>
        channel is NotificationChannels.InApp
            or NotificationChannels.Browser
            or NotificationChannels.Push;

    private static List<string> ParseChannels(string? json, IReadOnlyList<string>? requested, int priority)
    {
        List<string> channels;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try { channels = JsonSerializer.Deserialize<List<string>>(json!) ?? []; }
            catch { channels = []; }
        }
        else
        {
            channels = requested?.ToList() ?? [NotificationChannels.InApp, NotificationChannels.Browser];
        }

        if (requested is { Count: > 0 })
            channels = channels.Intersect(requested, StringComparer.OrdinalIgnoreCase).ToList();

        if (priority < 3)
            channels = channels.Where(c => c is not NotificationChannels.Sms).ToList();

        if (channels.Count == 0)
            channels = [NotificationChannels.InApp];

        return channels.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Drops channels the tenant has disabled for this event. Web covers both InApp and
    /// Browser (same page from the user's perspective); SMS and Push are independent.
    /// Returns a NEW list so callers can compare length to detect any change.
    /// </summary>
    private static List<string> ApplyPreference(IReadOnlyList<string> channels, ResolvedNotificationPreference pref)
    {
        if (pref.SmsEnabled && pref.PushEnabled && pref.WebEnabled)
            return channels.ToList();

        var result = new List<string>(channels.Count);
        foreach (var ch in channels)
        {
            if (string.Equals(ch, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase))
            {
                if (pref.SmsEnabled) result.Add(ch);
                continue;
            }
            if (string.Equals(ch, NotificationChannels.Push, StringComparison.OrdinalIgnoreCase))
            {
                if (pref.PushEnabled) result.Add(ch);
                continue;
            }
            if (string.Equals(ch, NotificationChannels.InApp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ch, NotificationChannels.Browser, StringComparison.OrdinalIgnoreCase))
            {
                if (pref.WebEnabled) result.Add(ch);
                continue;
            }
            // Email and WhatsApp are not configurable in Branch 3 — pass through untouched.
            result.Add(ch);
        }
        return result;
    }

    private sealed class CooldownRuleRow
    {
        public int CooldownMinutes { get; init; }
        public int MinPriority { get; init; }
        public string? ChannelsJson { get; init; }
        public string? CorrelateWith { get; init; }
    }
}
