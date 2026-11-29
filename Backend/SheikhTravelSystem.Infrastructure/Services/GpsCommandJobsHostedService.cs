using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Infrastructure.Services.Gps;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>
/// Command Center jobs worker (every 20 s): schedules, automations and status announcements.
/// Overdue rentals are checked every 5 minutes. <c>GpsCommands:JobsEnabled</c> = false stops it.
/// </summary>
public sealed class GpsCommandJobsHostedService(
    IServiceProvider serviceProvider,
    IConfiguration configuration,
    ILogger<GpsCommandJobsHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RentalInterval = TimeSpan.FromMinutes(5);
    private DateTime _lastRentalScanUtc = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("GpsCommands:JobsEnabled", true))
        {
            logger.LogInformation("GPS command jobs worker is switched off (GpsCommands:JobsEnabled = false).");
            return;
        }

        // Let the app finish starting (migrations create the tables this worker reads).
        try { await Task.Delay(TimeSpan.FromSeconds(40), stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            using (var scope = serviceProvider.CreateScope())
            {
                var processor = scope.ServiceProvider.GetRequiredService<CommandJobsProcessor>();
                var now = DateTime.UtcNow;
                await StepAsync("schedules", () => processor.RunDueSchedulesAsync(now, stoppingToken), stoppingToken);
                await StepAsync("alerts", () => processor.PlanFromAlertsAsync(now, stoppingToken), stoppingToken);
                if (now - _lastRentalScanUtc >= RentalInterval)
                {
                    _lastRentalScanUtc = now;
                    await StepAsync("rentals", () => processor.PlanFromRentalsAsync(now, stoppingToken), stoppingToken);
                }
                await StepAsync("runs", () => processor.SendDueRunsAsync(now, stoppingToken), stoppingToken);
                await StepAsync("announcements", () => processor.AnnounceChangesAsync(now, stoppingToken), stoppingToken);
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task StepAsync(string name, Func<Task<int>> step, CancellationToken stoppingToken)
    {
        try
        {
            var count = await step();
            if (count > 0) logger.LogInformation("GPS command jobs {Step}: {Count}.", name, count);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "GPS command jobs step {Step} failed.", name);
        }
    }
}
