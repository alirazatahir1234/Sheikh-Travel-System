using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Keeps each session's previous refresh-token hash so a refresh whose response was lost
/// (mobile network) or a parallel refresh from the background GPS isolate does not sign the
/// phone out. The previous token is accepted only for a short window after rotation.
/// Idempotent.
/// </summary>
public static class AuthSessionRefreshGraceMigration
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
                IF OBJECT_ID(N'dbo.AuthSessions', N'U') IS NOT NULL
                   AND COL_LENGTH(N'dbo.AuthSessions', N'PreviousRefreshTokenHash') IS NULL
                BEGIN
                    ALTER TABLE dbo.AuthSessions ADD PreviousRefreshTokenHash NVARCHAR(128) NULL;
                END
                """, cancellationToken: cancellationToken));

            // The rotated-out token is accepted only until this time (short grace window).
            await connection.ExecuteAsync(new CommandDefinition("""
                IF OBJECT_ID(N'dbo.AuthSessions', N'U') IS NOT NULL
                   AND COL_LENGTH(N'dbo.AuthSessions', N'PreviousRefreshTokenValidUntilUtc') IS NULL
                BEGIN
                    ALTER TABLE dbo.AuthSessions ADD PreviousRefreshTokenValidUntilUtc DATETIME2 NULL;
                END
                """, cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition("""
                IF OBJECT_ID(N'dbo.AuthSessions', N'U') IS NOT NULL
                   AND NOT EXISTS (
                       SELECT 1 FROM sys.indexes
                       WHERE name = N'IX_AuthSessions_PreviousRefreshHash_Active'
                         AND object_id = OBJECT_ID(N'dbo.AuthSessions'))
                BEGIN
                    CREATE INDEX IX_AuthSessions_PreviousRefreshHash_Active
                        ON dbo.AuthSessions (PreviousRefreshTokenHash)
                        WHERE RevokedAtUtc IS NULL AND PreviousRefreshTokenHash IS NOT NULL;
                END
                """, cancellationToken: cancellationToken));

            logger.LogInformation("AuthSessionRefreshGraceMigration applied.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AuthSessionRefreshGraceMigration failed.");
            throw;
        }
    }
}
