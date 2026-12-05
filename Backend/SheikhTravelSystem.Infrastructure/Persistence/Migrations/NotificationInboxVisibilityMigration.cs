using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

public static class NotificationInboxVisibilityMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF COL_LENGTH('Notifications', 'IsInboxVisible') IS NULL
                    ALTER TABLE Notifications ADD IsInboxVisible BIT NOT NULL
                        CONSTRAINT DF_Notifications_IsInboxVisible DEFAULT 1;
                """, cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE delivery
                SET IsInboxVisible = 0
                FROM Notifications delivery
                WHERE delivery.IsInboxVisible = 1
                  AND EXISTS (
                      SELECT 1
                      FROM Notifications inbox
                      WHERE inbox.Id <> delivery.Id
                        AND inbox.TenantId = delivery.TenantId
                        AND ISNULL(inbox.UserId, 0) = ISNULL(delivery.UserId, 0)
                        AND inbox.Type = delivery.Type
                        AND ISNULL(inbox.ReferenceId, 0) = ISNULL(delivery.ReferenceId, 0)
                        AND ISNULL(inbox.TemplateKey, '') = ISNULL(delivery.TemplateKey, '')
                        AND (ISNULL(delivery.TemplateKey, '') <> '' OR inbox.Title = delivery.Title)
                        AND ISNULL(inbox.Channel, 'InApp') <> ISNULL(delivery.Channel, 'InApp')
                        AND ABS(DATEDIFF(SECOND, inbox.CreatedAt, delivery.CreatedAt)) <= 60
                        AND (
                            CASE ISNULL(inbox.Channel, 'InApp')
                                WHEN 'InApp' THEN 0
                                WHEN 'Browser' THEN 1
                                WHEN 'Push' THEN 2
                                WHEN 'Email' THEN 3
                                WHEN 'Sms' THEN 4
                                WHEN 'WhatsApp' THEN 5
                                ELSE 6
                            END <
                            CASE ISNULL(delivery.Channel, 'InApp')
                                WHEN 'InApp' THEN 0
                                WHEN 'Browser' THEN 1
                                WHEN 'Push' THEN 2
                                WHEN 'Email' THEN 3
                                WHEN 'Sms' THEN 4
                                WHEN 'WhatsApp' THEN 5
                                ELSE 6
                            END
                        )
                  );
                """, cancellationToken: cancellationToken));

            logger.LogInformation("NotificationInboxVisibilityMigration applied successfully.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "NotificationInboxVisibilityMigration failed.");
            throw;
        }
    }
}
