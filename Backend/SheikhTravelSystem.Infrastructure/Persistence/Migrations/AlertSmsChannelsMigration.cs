using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Lets every vehicle alert reach SMS (see docs/ALERT_SMS.md):
/// <list type="bullet">
///   <item><c>Notifications.RecipientPhone</c> — the number of a recipient without a user account
///   (the vehicle's "Owner Phone"), so a queued SMS can still be sent.</item>
///   <item>Overspeed, offline, low fuel and low battery were seeded without SMS. SMS is added to the
///   platform rule only where it still has its seeded value; a rule somebody edited, and every
///   company's own rule, is left alone.</item>
///   <item>Geofence alerts get a platform rule at priority 3 (SMS is removed below 3). The rule lists
///   every channel, because the zone's own "Notify" chips decide which ones are used.</item>
/// </list>
/// Idempotent. Changes no company's data.
/// </summary>
public static class AlertSmsChannelsMigration
{
    private const string AllChannels = "[\"InApp\",\"Browser\",\"Push\",\"Sms\",\"Email\",\"WhatsApp\"]";
    private const string BellPushSms = "[\"InApp\",\"Browser\",\"Push\",\"Sms\"]";

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF OBJECT_ID('dbo.Notifications', 'U') IS NOT NULL
                   AND COL_LENGTH('dbo.Notifications', 'RecipientPhone') IS NULL
                    ALTER TABLE dbo.Notifications ADD RecipientPhone NVARCHAR(32) NULL;
                """, cancellationToken: cancellationToken));

            if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT CASE WHEN OBJECT_ID('dbo.AiCooldownRules', 'U') IS NOT NULL THEN 1 ELSE 0 END",
                    cancellationToken: cancellationToken)) != 1)
            {
                logger.LogInformation("AlertSmsChannelsMigration applied (no AiCooldownRules table yet).");
                return;
            }

            // Seeded as bell + push: add SMS, only where the rule is untouched.
            foreach (var eventType in new[] { "speed_exceeded", "vehicle_offline" })
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.AiCooldownRules
                    SET ChannelsJson = @Channels, UpdatedAt = GETUTCDATE()
                    WHERE TenantId IS NULL AND EventType = @EventType
                      AND REPLACE(ISNULL(ChannelsJson, N''), N' ', N'') = N'["InApp","Browser","Push"]';
                    """,
                    new { EventType = eventType, Channels = BellPushSms },
                    cancellationToken: cancellationToken));
            }

            // Seeded as bell only at priority 2: SMS needs priority 3.
            foreach (var eventType in new[] { "low_fuel", "low_battery" })
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.AiCooldownRules
                    SET ChannelsJson = @Channels, MinPriority = 3, UpdatedAt = GETUTCDATE()
                    WHERE TenantId IS NULL AND EventType = @EventType AND MinPriority = 2
                      AND REPLACE(ISNULL(ChannelsJson, N''), N' ', N'') = N'["InApp","Browser"]';
                    """,
                    new { EventType = eventType, Channels = BellPushSms },
                    cancellationToken: cancellationToken));
            }

            var geofenceRules = new (string EventType, int MinPriority)[]
            {
                ("geofence_enter", 3),
                ("geofence_exit", 3),
                ("geofence_dwell", 3),
                ("geofence_overspeed", 3),
                ("geofence_idle", 3),
                ("geofence_after_hours_exit", 4),
            };

            foreach (var rule in geofenceRules)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    IF NOT EXISTS (SELECT 1 FROM dbo.AiCooldownRules WHERE EventType = @EventType AND TenantId IS NULL)
                    INSERT INTO dbo.AiCooldownRules (TenantId, EventType, CooldownMinutes, MinPriority, ChannelsJson, IsActive)
                    VALUES (NULL, @EventType, 5, @MinPriority, @Channels, 1);
                    """,
                    new { rule.EventType, rule.MinPriority, Channels = AllChannels },
                    cancellationToken: cancellationToken));
            }

            logger.LogInformation("AlertSmsChannelsMigration applied successfully.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AlertSmsChannelsMigration failed.");
            throw;
        }
    }
}
