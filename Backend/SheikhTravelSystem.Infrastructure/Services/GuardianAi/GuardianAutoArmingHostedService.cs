using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Guardian AI auto-arming worker (every 30 s):
/// Scans VehicleSecurityProfiles for vehicles in Automatic mode whose AutoArmAt countdown has
/// elapsed — scoped to tenants that have AutoArmEnabled = 1 — and flips IsArmed on, snapshots the
/// parking anchor, writes one audit row, and publishes a SignalR event for the ERP map.
/// Never throws out of the loop; a failed tick is logged and the next tick retries.
/// </summary>
public sealed class GuardianAutoArmingHostedService : BackgroundService
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultWarmup = TimeSpan.FromSeconds(30);

    private readonly IServiceProvider serviceProvider;
    private readonly ILogger<GuardianAutoArmingHostedService> logger;
    private readonly TimeSpan interval;
    private readonly TimeSpan warmup;

    public GuardianAutoArmingHostedService(
        IServiceProvider serviceProvider,
        ILogger<GuardianAutoArmingHostedService> logger)
        : this(serviceProvider, logger, DefaultInterval, DefaultWarmup)
    {
    }

    // Test-only constructor: callers can shrink the warmup/interval so the worker runs
    // its scan immediately. Not registered in DI; use the public parameterless-overload
    // constructor in production.
    internal GuardianAutoArmingHostedService(
        IServiceProvider serviceProvider,
        ILogger<GuardianAutoArmingHostedService> logger,
        TimeSpan interval,
        TimeSpan warmup)
    {
        this.serviceProvider = serviceProvider;
        this.logger = logger;
        this.interval = interval;
        this.warmup = warmup;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let migrations finish before the first scan — the worker reads columns the
        // GuardianAutoArmingMigration adds, so a cold-start race would otherwise log noise.
        if (warmup > TimeSpan.Zero)
        {
            try
            {
                await Task.Delay(warmup, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<IGuardianSecurityRepository>();
                var realtime = scope.ServiceProvider.GetRequiredService<IGuardianRealtimePublisher>();

                var now = DateTime.UtcNow;
                var candidates = await repo.GetDueAutoArmCandidatesAsync(now, stoppingToken);
                if (candidates.Count == 0)
                {
                    await WaitAsync(stoppingToken);
                    continue;
                }

                var armed = 0;
                foreach (var candidate in candidates)
                {
                    if (stoppingToken.IsCancellationRequested)
                        break;

                    var fired = await repo.MarkAutoArmedAsync(candidate.TenantId, candidate.VehicleId, now, stoppingToken);
                    if (!fired)
                        continue;

                    armed++;
                    try
                    {
                        await realtime.PublishAsync(candidate.TenantId, "ReceiveGuardianEvent", new
                        {
                            type = "VehicleAutoArmed",
                            vehicleId = candidate.VehicleId,
                            armedAt = now
                        }, stoppingToken);
                    }
                    catch (Exception publishEx)
                    {
                        // SignalR failures must not stop the loop; the vehicle is already armed.
                        logger.LogWarning(publishEx,
                            "Auto-arm SignalR publish failed for vehicle {VehicleId}; state is already updated.",
                            candidate.VehicleId);
                    }
                }

                if (armed > 0)
                    logger.LogInformation("Guardian auto-arm: armed {Count} vehicle(s).", armed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Guardian auto-arm scan failed.");
            }

            await WaitAsync(stoppingToken);
        }
    }

    private async Task WaitAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(interval, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
