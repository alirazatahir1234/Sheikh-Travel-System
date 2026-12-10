using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// A deleted company is hidden, never removed: <c>Tenants.DeletedAt</c> marks it and its data stays
/// so it can be restored. Adds columns only.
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
            """, cancellationToken: cancellationToken));

        logger.LogInformation("Tenant soft-delete columns are in place.");
    }
}
