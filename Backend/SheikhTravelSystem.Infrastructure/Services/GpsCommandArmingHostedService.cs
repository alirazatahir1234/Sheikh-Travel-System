using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>
/// Command Center worker (every 15 s):
/// 1. Expires commands that were not delivered inside their window — nothing is ever sent late.
/// 2. Releases armed engine/immobiliser commands once a fresh fix shows the vehicle below the
///    company's speed limit, and keeps the waiting reason current for the rest.
/// </summary>
public sealed class GpsCommandArmingHostedService(
    IServiceProvider serviceProvider,
    ILogger<GpsCommandArmingHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the app finish starting (migrations add the columns this worker reads).
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<IGpsDeviceRepository>();

                var expired = await repository.ExpireStaleCommandsAsync(stoppingToken);
                var released = await repository.DispatchArmedCommandsAsync(stoppingToken);

                if (expired > 0 || released > 0)
                    logger.LogInformation(
                        "GPS command arming: {Expired} expired, {Released} armed command(s) released.",
                        expired, released);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "GPS command arming scan failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
