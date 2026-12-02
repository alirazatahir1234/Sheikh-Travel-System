using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Why and when a company was suspended, and by whom. Additive and idempotent:
/// nullable columns on Tenants (platform-scope table, no TenantId).
/// </summary>
public static class TenantLifecycleMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await AddColumnIfMissingAsync(connection, "SuspendedReason", "NVARCHAR(500) NULL", cancellationToken);
        await AddColumnIfMissingAsync(connection, "SuspendedAtUtc", "DATETIME2 NULL", cancellationToken);
        await AddColumnIfMissingAsync(connection, "SuspendedByUserId", "INT NULL", cancellationToken);

        logger.LogInformation("Tenant lifecycle migration completed.");
    }

    private static async Task AddColumnIfMissingAsync(
        System.Data.IDbConnection connection, string column, string definition, CancellationToken ct)
    {
        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = N'Tenants' AND COLUMN_NAME = @Column",
            new { Column = column }, cancellationToken: ct));

        if (exists == 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"ALTER TABLE [Tenants] ADD [{column}] {definition}", cancellationToken: ct));
        }
    }
}
