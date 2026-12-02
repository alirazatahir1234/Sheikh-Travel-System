using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Background service that runs fuel event detection every 60 seconds.
/// Detects refueling events and fuel theft/anomaly drops from calibrated FuelReadings.
/// </summary>
public sealed class FuelEventDetectionHostedService(
    IServiceProvider serviceProvider,
    ILogger<FuelEventDetectionHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("FuelEventDetectionHostedService started.");

        // Wait for FuelReadingProcessor to run first.
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var detector = scope.ServiceProvider.GetRequiredService<IFuelEventDetector>();
                var (refills, alerts) = await detector.DetectEventsAsync(stoppingToken);

                if (refills > 0 || alerts > 0)
                    logger.LogInformation(
                        "FuelEventDetection cycle: {Refills} refills, {Alerts} theft alerts.", refills, alerts);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "FuelEventDetectionHostedService cycle failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }

        logger.LogInformation("FuelEventDetectionHostedService stopped.");
    }
}
