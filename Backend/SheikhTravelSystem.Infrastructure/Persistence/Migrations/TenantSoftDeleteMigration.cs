using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// A deleted company is hidden, never removed: <c>Tenants.DeletedAt</c> marks it and its data stays
/// so it can be restored. Adds columns only; drops nothing.
/// </summary>
public static class TenantSoftDeleteMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('Tenants', 'DeletedAt') IS NULL
                ALTER TABLE Tenants ADD DeletedAt DATETIME2 NULL;

            IF COL_LENGTH('Tenants', 'DeletedByUserId') IS NULL
                ALTER TABLE Tenants ADD DeletedByUserId INT NULL;

            IF COL_LENGTH('Tenants', 'DeleteReason') IS NULL
                ALTER TABLE Tenants ADD DeleteReason NVARCHAR(480) NULL;
            """, cancellationToken: cancellationToken));

        // If the hotfix column IsDeleted has rows set to 1, log a warning (do not drop it).
        // Dynamic SQL: SQL Server validates column names even in unreachable CASE branches.
        var deletedCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @cnt INT = 0;
            IF COL_LENGTH('Tenants', 'IsDeleted') IS NOT NULL
                EXEC sp_executesql N'SELECT @c = COUNT(*) FROM Tenants WHERE IsDeleted = 1',
                     N'@c INT OUTPUT', @c = @cnt OUTPUT;
            SELECT @cnt;
            """, cancellationToken: cancellationToken));
        if (deletedCount > 0)
            logger.LogWarning("TenantSoftDeleteMigration: {Count} Tenants row(s) have IsDeleted = 1. These should be migrated to DeletedAt.", deletedCount);

        logger.LogInformation("Tenant soft-delete columns are in place.");
    }
}
