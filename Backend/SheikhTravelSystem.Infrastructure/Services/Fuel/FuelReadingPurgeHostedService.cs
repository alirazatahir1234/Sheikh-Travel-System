using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Nightly purge of raw FuelReadings older than the configured RetentionDays per tenant.
/// Keeps FuelRefillEvents and FuelTheftAlerts permanently — only raw readings are purged.
/// Runs at 3:30 AM UTC (after consumption rollup at 2:00 AM).
/// </summary>
public sealed class FuelReadingPurgeHostedService(
    IServiceProvider serviceProvider,
    ILogger<FuelReadingPurgeHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("FuelReadingPurgeHostedService started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Sleep until ~3:30 AM UTC.
                var now = DateTime.UtcNow;
                var nextRun = now.Date.AddDays(1).AddHours(3).AddMinutes(30);
                var delay = nextRun - now;
                if (delay.TotalHours < 1) delay = delay.Add(TimeSpan.FromDays(1));

                await Task.Delay(delay, stoppingToken);
                await PurgeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "FuelReadingPurgeHostedService cycle failed.");
                await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken);
            }
        }

        logger.LogInformation("FuelReadingPurgeHostedService stopped.");
    }

    private async Task PurgeAsync(CancellationToken ct)
    {
        using var scope = serviceProvider.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        using var connection = dbFactory.CreateConnection();

        // Get per-tenant retention configs (default 90 days if no config).
        var tenantRetentions = await connection.QueryAsync<(int TenantId, int Days)>(new CommandDefinition("""
            SELECT t.Id AS TenantId,
                   ISNULL(fc.ReadingRetentionDays, 90) AS Days
            FROM Tenants t
            LEFT JOIN FuelConfigurations fc ON fc.TenantId = t.Id
            WHERE t.IsDeleted = 0
            """, cancellationToken: ct));

        var totalPurged = 0;
        foreach (var (tenantId, days) in tenantRetentions)
        {
            var cutoff = DateTime.UtcNow.AddDays(-days);

            var deleted = await connection.ExecuteAsync(new CommandDefinition("""
                DELETE TOP (5000) FROM FuelReadings
                WHERE TenantId = @TenantId
                  AND ServerTimestamp < @Cutoff
                  AND EventProcessed = 1
                """, new { TenantId = tenantId, Cutoff = cutoff }, cancellationToken: ct));

            if (deleted > 0)
            {
                totalPurged += deleted;
                logger.LogInformation(
                    "FuelReadingPurge: deleted {Count} readings for tenant {TenantId} older than {Days} days.",
                    deleted, tenantId, days);
            }
        }

        if (totalPurged > 0)
            logger.LogInformation("FuelReadingPurge: total {Total} readings purged.", totalPurged);
    }
}
