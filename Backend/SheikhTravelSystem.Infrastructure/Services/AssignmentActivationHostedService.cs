using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>
/// Every minute, moves Scheduled assignments whose start time has arrived to Active in storage
/// (DriverAssignmentOps.ActivateDueScheduledAssignmentsAsync). The assignment grid already displays such
/// rows as Active, but vehicle detail, the driver roster and the driver app read stored Active rows only,
/// so without this flip a scheduled driver never appeared on the vehicle.
/// </summary>
public class AssignmentActivationHostedService(
    IServiceProvider serviceProvider,
    ILogger<AssignmentActivationHostedService> logger) : BackgroundService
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
                    await ActivateAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Scheduled assignment activation failed.");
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
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task ActivateAsync(CancellationToken cancellationToken)
    {
        using var scope = serviceProvider.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        using var connection = dbFactory.CreateConnection();

        var activated = await DriverAssignmentOps.ActivateDueScheduledAssignmentsAsync(connection, cancellationToken);
        if (activated > 0)
            logger.LogInformation("Activated {Count} scheduled assignment(s) whose start time arrived.", activated);
    }
}
