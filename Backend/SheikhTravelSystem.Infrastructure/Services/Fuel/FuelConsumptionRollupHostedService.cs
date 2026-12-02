using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Nightly background service that aggregates daily fuel consumption records.
/// Runs once a day at ~2:00 AM UTC, with a backfill pass for any missed days.
/// </summary>
public sealed class FuelConsumptionRollupHostedService(
    IServiceProvider serviceProvider,
    ILogger<FuelConsumptionRollupHostedService> logger) : BackgroundService
{
    private const int BackfillDays = 7;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("FuelConsumptionRollupHostedService started.");

        // Initial backfill on startup.
        await RunBackfillAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Sleep until ~2:00 AM UTC.
                var now = DateTime.UtcNow;
                var nextRun = now.Date.AddDays(1).AddHours(2);
                var delay = nextRun - now;
                if (delay.TotalHours < 1) delay = delay.Add(TimeSpan.FromDays(1));

                logger.LogDebug("FuelConsumptionRollup: next run at {NextRun} (in {Delay}).", nextRun, delay);
                await Task.Delay(delay, stoppingToken);

                await RunBackfillAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "FuelConsumptionRollupHostedService cycle failed.");
                await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken);
            }
        }

        logger.LogInformation("FuelConsumptionRollupHostedService stopped.");
    }

    private async Task RunBackfillAsync(CancellationToken ct)
    {
        using var scope = serviceProvider.CreateScope();
        var rollup = scope.ServiceProvider.GetRequiredService<IFuelConsumptionRollup>();

        // Roll up yesterday and any missed days in the backfill window.
        for (var i = 1; i <= BackfillDays; i++)
        {
            var date = DateTime.UtcNow.AddDays(-i).Date;
            try
            {
                await rollup.RollupDailyConsumptionAsync(date, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "FuelConsumptionRollup backfill failed for {Date}.", date);
            }
        }
    }
}
