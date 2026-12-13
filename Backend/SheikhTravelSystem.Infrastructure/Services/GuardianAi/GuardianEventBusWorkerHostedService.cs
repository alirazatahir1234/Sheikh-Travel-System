using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Decoupled background alerting worker consuming envelopes from IGuardianEventBus.
/// Provides exponential-backoff retries up to MaxRetries and dead-letter capture so
/// GPS ingestion remains sub-millisecond even under bursty fleet traffic.
/// </summary>
public sealed class GuardianEventBusWorkerHostedService(
    IGuardianEventBus eventBus,
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<GuardianEventBusOptions> options,
    ILogger<GuardianEventBusWorkerHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var envelope in eventBus.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessEnvelopeAsync(envelope, stoppingToken);
                eventBus.RecordProcessed();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                var maxRetries = Math.Clamp(options.CurrentValue.MaxRetries, 0, 5);
                if (envelope.Attempt < maxRetries)
                {
                    eventBus.RecordRetried();
                    var next = envelope with { Attempt = envelope.Attempt + 1 };
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(250 * Math.Pow(2, next.Attempt)), stoppingToken);
                            await eventBus.PublishAsync(next, stoppingToken);
                        }
                        catch (OperationCanceledException) { }
                    }, stoppingToken);
                }
                else
                {
                    eventBus.RecordDeadLetter(envelope, ex.Message);
                    logger.LogError(ex,
                        "Guardian event bus message {MessageId} ({Kind}) moved to dead-letter after {Attempts} attempts.",
                        envelope.MessageId, envelope.Kind, envelope.Attempt);
                }
            }
        }
    }

    private async Task ProcessEnvelopeAsync(GuardianBusEnvelope envelope, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        var inlineIngest = scope.ServiceProvider.GetRequiredService<IGuardianInlineIngestService>();
        using var connection = dbFactory.CreateConnection();

        switch (envelope.Kind)
        {
            case "GpsAlert" when !string.IsNullOrWhiteSpace(envelope.EventType):
                await inlineIngest.EvaluateGpsAlertAsync(
                    connection, envelope.TenantId, envelope.VehicleId, envelope.EventType,
                    envelope.Latitude, envelope.Longitude, envelope.Speed,
                    envelope.Message ?? envelope.EventType, envelope.OccurredAtUtc, ct);
                break;

            case "Movement":
                await inlineIngest.EvaluateMovementAsync(
                    connection, envelope.TenantId, envelope.VehicleId,
                    envelope.Latitude, envelope.Longitude, envelope.Speed, envelope.OccurredAtUtc, ct);
                break;
        }
    }
}
