using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.FuelManagement.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Fuel;

/// <summary>
/// Background service that periodically scans GpsPositions with unprocessed fuel data,
/// calibrates ADC-to-liters, and writes to FuelReadings + updates VehicleCurrentLocation.
/// Runs every 15 seconds to stay close to real-time without overloading the database.
/// </summary>
public sealed class FuelReadingProcessorHostedService(
    IServiceProvider serviceProvider,
    ILogger<FuelReadingProcessorHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("FuelReadingProcessorHostedService started.");

        // Short initial delay to let the app start up.
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<IFuelReadingProcessor>();
                var count = await processor.ProcessPendingFuelReadingsAsync(stoppingToken);

                if (count > 0)
                    logger.LogDebug("FuelReadingProcessor cycle: {Count} readings processed.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "FuelReadingProcessorHostedService cycle failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }

        logger.LogInformation("FuelReadingProcessorHostedService stopped.");
    }
}
