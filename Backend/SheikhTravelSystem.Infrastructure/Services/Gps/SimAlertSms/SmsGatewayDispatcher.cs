using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;

namespace SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms;

/// <summary>
/// Picks an <see cref="ISmsGatewayAdapter"/> by provider key — tenant override from
/// <c>GpsAlerts.TenantSmsProviders</c> if present, else global <c>Notifications:Sms:Provider</c>.
/// Also resolves the alphanumeric sender id (tenant override wins).
/// </summary>
public sealed class SmsGatewayDispatcher(
    IEnumerable<ISmsGatewayAdapter> adapters,
    IDbConnectionFactory dbFactory,
    IConfiguration configuration,
    ILogger<SmsGatewayDispatcher> logger) : ISmsGatewayDispatcher
{
    private readonly Dictionary<string, ISmsGatewayAdapter> _adaptersByKey =
        adapters.ToDictionary(a => a.ProviderKey, StringComparer.OrdinalIgnoreCase);

    public ISmsGatewayAdapter? GetAdapter(string providerKey) =>
        _adaptersByKey.TryGetValue(providerKey, out var a) ? a : null;

    public async Task<SmsSendResult> SendAsync(SmsSendRequest request, CancellationToken ct = default)
    {
        var (providerKey, senderOverride) = await ResolveProviderAsync(request.TenantId, ct);
        var adapter = GetAdapter(providerKey);
        if (adapter is null)
        {
            logger.LogWarning("SMS provider '{Provider}' has no adapter registered — marking Unconfigured.", providerKey);
            return new SmsSendResult(false, null, "Unconfigured", $"No adapter for provider '{providerKey}'.", null);
        }

        var effectiveRequest = request with { SenderId = senderOverride ?? request.SenderId };
        try
        {
            return await adapter.SendAsync(effectiveRequest, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMS adapter {Provider} threw for queue #{QueueId}", providerKey, request.QueueId);
            return new SmsSendResult(false, null, "Failed", ex.Message, null);
        }
    }

    private async Task<(string providerKey, string? senderOverride)> ResolveProviderAsync(int tenantId, CancellationToken ct)
    {
        try
        {
            using var conn = dbFactory.CreateConnection();
            var row = await conn.QuerySingleOrDefaultAsync<(string ProviderKey, string? SenderId)?>(new CommandDefinition("""
                SELECT ProviderKey, SenderId
                FROM GpsAlerts.TenantSmsProviders
                WHERE TenantId = @TenantId AND IsActive = 1;
                """, new { TenantId = tenantId }, cancellationToken: ct));
            if (row is { } r && !string.IsNullOrWhiteSpace(r.ProviderKey))
                return (r.ProviderKey, r.SenderId);
        }
        catch (Exception ex)
        {
            // Schema may not be migrated yet on this environment; fall through to global.
            logger.LogDebug(ex, "TenantSmsProviders lookup failed; using global provider.");
        }

        var globalProvider = configuration.GetValue<string>("Notifications:Sms:Provider") ?? "Console";
        var globalSender = configuration.GetValue<string>("Notifications:Sms:DefaultFrom");
        return (globalProvider, globalSender);
    }
}
