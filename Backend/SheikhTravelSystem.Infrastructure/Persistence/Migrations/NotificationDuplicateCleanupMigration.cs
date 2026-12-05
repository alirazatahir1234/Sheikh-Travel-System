using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Cleans up historical multi-channel notification duplicates (where Sms/Push/Browser/Email rows
/// differed in rendered Message/Title or arrived after NotificationInboxVisibilityMigration ran)
/// and fixes doubled "Ignition ON: Ignition ON" / "Ignition OFF: Ignition OFF" titles and templates.
/// </summary>
public static class NotificationDuplicateCleanupMigration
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
                IF OBJECT_ID('dbo.NotificationTemplates', 'U') IS NOT NULL
                BEGIN
                    UPDATE NotificationTemplates
                    SET Subject = N'{{title}}', UpdatedAt = GETUTCDATE()
                    WHERE TemplateKey IN (N'ignition_on_alert', N'ignition_off_alert')
                      AND Subject IN (N'Ignition ON: {{title}}', N'Ignition OFF: {{title}}');
                END
                """, cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE Notifications
                SET Title = LTRIM(SUBSTRING(Title, CHARINDEX(N':', Title) + 1, LEN(Title)))
                WHERE Title LIKE N'Ignition ON: Ignition ON%'
                   OR Title LIKE N'Ignition OFF: Ignition OFF%';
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

            logger.LogInformation("NotificationDuplicateCleanupMigration applied successfully.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "NotificationDuplicateCleanupMigration failed.");
            throw;
        }
    }
}
