using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

/// <summary>
/// Background queue dispatcher for <c>GpsAlerts.NotificationQueue</c> (SMS &amp; Auto-Call retries + delivery logs).
/// </summary>
public sealed class GpsSimAlertQueueWorkerHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<GpsSimAlertQueueWorkerHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Brief startup delay so migrations finish on boot
        await Task.Delay(TimeSpan.FromSeconds(12), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IGpsSimAlertService>();
                var count = await service.ProcessPendingQueueBatchAsync(25, stoppingToken);
                if (count > 0)
                    logger.LogInformation("GpsSimAlertQueueWorker processed {Count} queued SMS/Call alert(s).", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "GpsSimAlertQueueWorker cycle error.");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }
}
