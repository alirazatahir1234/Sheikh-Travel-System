using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// What the platform records about a company beyond its display name:
/// <list type="bullet">
///   <item><c>TenantBilling.LegalName</c> and <c>TenantBilling.TradeLicenseNumber</c>, next to the tax number.</item>
///   <item><c>Tenants.InternalNotes</c>: notes of platform staff. Only the platform's company detail
///   reads it; it is on Tenants and not on TenantBranding because a company's own administrators can
///   read and change TenantBranding through Settings.</item>
/// </list>
/// Adds three nullable columns. Idempotent. Changes no company's data.
/// </summary>
public static class TenantCompanyRecordMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.TenantBilling', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'dbo.TenantBilling', N'LegalName') IS NULL
                    ALTER TABLE dbo.TenantBilling ADD LegalName NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.TenantBilling', N'TradeLicenseNumber') IS NULL
                    ALTER TABLE dbo.TenantBilling ADD TradeLicenseNumber NVARCHAR(100) NULL;
            END

            IF OBJECT_ID(N'dbo.Tenants', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.Tenants', N'InternalNotes') IS NULL
                ALTER TABLE dbo.Tenants ADD InternalNotes NVARCHAR(2000) NULL;
            """, cancellationToken: cancellationToken));

        logger.LogInformation("TenantCompanyRecordMigration applied.");
    }
}
