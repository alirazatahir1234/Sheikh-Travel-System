using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

/// <summary>
/// Shared guard that forces a tenant to be picked before a Fleet Alerts write runs.
/// Mirrors the /platform/tenants and /platform/fleet-alerts rule: writes in
/// "All companies" mode must 409, not silently pick the ambient tenant or crash
/// with a 500 (<see cref="ITenantContext.GetRequiredTenantId"/> throws
/// <see cref="InvalidOperationException"/>, which maps to 500).
/// </summary>
internal static class SimAlertWriteGuard
{
    public static int RequireTenantForWrite(this ITenantContext ctx, string actionDescription)
    {
        if (ctx.TenantId is int id && id > 0 && !ctx.IsCrossTenantBypass)
            return id;

        throw new ConflictException(
            $"Pick a company from the header switcher before {actionDescription}. " +
            "The Fleet Alerts module cannot write across all companies at once.");
    }
}
