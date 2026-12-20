namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;

/// <summary>
/// Routes an outbound SimAlert SMS to the right <see cref="ISmsGatewayAdapter"/> based on
/// the tenant's provider override (table <c>GpsAlerts.TenantSmsProviders</c>) or the global
/// <c>Notifications:Sms:Provider</c> configuration. Also resolves alphanumeric sender id
/// (tenant override wins over global).
/// </summary>
public interface ISmsGatewayDispatcher
{
    Task<SmsSendResult> SendAsync(SmsSendRequest request, CancellationToken ct = default);

    /// <summary>Look up an adapter by provider key; returns null when no adapter is registered for that key.</summary>
    ISmsGatewayAdapter? GetAdapter(string providerKey);
}
