using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.CargoTransport;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>Every minute, writes "Left" and "Reached" on the bilties of vehicles that carry goods, from their GPS.</summary>
public sealed class CargoMovementHostedService(
    IServiceProvider serviceProvider,
    ILogger<CargoMovementHostedService> logger) : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = serviceProvider.CreateScope();
                    var written = await scope.ServiceProvider.GetRequiredService<ICargoTransportRepository>().RecordMovementsAsync(stoppingToken);
                    if (written > 0) logger.LogInformation("Recorded cargo movements from GPS ({Rows} rows).", written);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Recording cargo movements failed.");
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
