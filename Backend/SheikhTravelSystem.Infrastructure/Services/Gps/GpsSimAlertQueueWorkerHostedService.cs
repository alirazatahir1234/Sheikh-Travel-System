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

                // Phase 2 guardrail: Critical events with no delivery in 2 min get a server-voice fallback,
                // regardless of the per-rule AutoCallMode setting.
                var escalated = await service.SweepCriticalEscalationsAsync(
                    escalationAfter: TimeSpan.FromMinutes(2),
                    batchSize: 50,
                    ct: stoppingToken);
                if (escalated > 0)
                    logger.LogWarning("GpsSimAlertQueueWorker escalated {Count} undelivered Critical event(s) to server voice.", escalated);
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
