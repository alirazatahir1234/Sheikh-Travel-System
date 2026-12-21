using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

public static class UserMustChangePasswordMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory, ILogger logger, CancellationToken ct)
    {
        using var connection = dbFactory.CreateConnection();
        connection.Open();
        using var tx = connection.BeginTransaction();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('dbo.Users', 'MustChangePassword') IS NULL
                ALTER TABLE dbo.Users
                ADD MustChangePassword BIT NOT NULL
                    CONSTRAINT DF_Users_MustChangePassword DEFAULT(0);
            """, transaction: tx, cancellationToken: ct));

        tx.Commit();
        logger.LogInformation("UserMustChangePasswordMigration applied");
    }
}
