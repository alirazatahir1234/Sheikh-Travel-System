using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// An exact yearly price (SG-47). Until now a plan only had a monthly price and the yearly amount
/// was derived from it (monthly × 12 × (1 − yearly discount)); PKR 17,000 a year can't be stored
/// that way. Adds:
/// <list type="bullet">
///   <item><c>SubscriptionPlanVersions.PriceYearly</c>: the plan's price for a whole year
///   (per vehicle, or per company for a flat plan).</item>
///   <item><c>TenantSubscriptions.UnitPriceYearly</c>: the subscription's own copy, taken with
///   <c>UnitPrice</c> whenever a plan is applied, so a later price change doesn't touch it.</item>
/// </list>
/// Two nullable columns, idempotent; no row changes. Null = derive from the monthly price, as before.
/// </summary>
public static class SubscriptionAnnualPriceMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.SubscriptionPlanVersions', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.SubscriptionPlanVersions', N'PriceYearly') IS NULL
                ALTER TABLE dbo.SubscriptionPlanVersions ADD PriceYearly DECIMAL(18,2) NULL;

            IF OBJECT_ID(N'dbo.TenantSubscriptions', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.TenantSubscriptions', N'UnitPriceYearly') IS NULL
                ALTER TABLE dbo.TenantSubscriptions ADD UnitPriceYearly DECIMAL(18,2) NULL;
            """, cancellationToken: cancellationToken));

        logger.LogInformation("SubscriptionAnnualPriceMigration applied.");
    }
}
