using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Resolves a tenant's active Guardian AI package tier (Basic / Advanced / Enterprise)
/// from TenantFeatures and subscription plan entitlements to gate Voice calls, SOC escalation,
/// custom rules, and safe remote immobilization.
/// </summary>
public interface IGuardianEntitlementService
{
    Task<GuardianPackageTier> ResolveTierAsync(int tenantId, CancellationToken ct = default);
    Task<GuardianPackageTier> ResolveTierAsync(IDbConnection connection, int tenantId, CancellationToken ct = default);
}

public sealed class GuardianEntitlementService(
    IDbConnectionFactory dbFactory,
    IEntitlementService? subscriptionEntitlements = null) : IGuardianEntitlementService
{
    public async Task<GuardianPackageTier> ResolveTierAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await ResolveTierAsync(connection, tenantId, ct);
    }

    public async Task<GuardianPackageTier> ResolveTierAsync(
        IDbConnection connection, int tenantId, CancellationToken ct = default)
    {
        var explicitTier = await ResolveFromTenantFeaturesAsync(connection, tenantId, ct);
        if (explicitTier is not null)
            return explicitTier;

        if (subscriptionEntitlements is not null)
        {
            try
            {
                var ent = await subscriptionEntitlements.GetAsync(tenantId, ct);
                var inferred = InferFromPlanName(ent.PlanName);
                if (inferred is not null)
                    return inferred;
            }
            catch
            {
                // Fall back cleanly if subscription state is not yet provisioned for a tenant.
            }
        }

        // Default to Advanced when no explicit tier flag is assigned so existing tenants retain
        // AI scoring & WhatsApp/Voice while Enterprise-only features (SOC / Immobilizer) stay gated.
        return GuardianPackageCatalog.Find(GuardianPackageCatalog.Advanced)!;
    }

    public static GuardianPackageTier? InferFromPlanName(string? planName)
    {
        if (string.IsNullOrWhiteSpace(planName))
            return null;

        var lower = planName.Trim().ToLowerInvariant();
        if (lower.Contains("enterprise") || lower.Contains("ultimate") || lower.Contains("soc"))
            return GuardianPackageCatalog.Find(GuardianPackageCatalog.Enterprise);
        if (lower.Contains("advanced") || lower.Contains("pro") || lower.Contains("business") || lower.Contains("growth"))
            return GuardianPackageCatalog.Find(GuardianPackageCatalog.Advanced);
        if (lower.Contains("basic") || lower.Contains("starter") || lower.Contains("essential") || lower.Contains("free"))
            return GuardianPackageCatalog.Find(GuardianPackageCatalog.Basic);

        return null;
    }

    private static async Task<GuardianPackageTier?> ResolveFromTenantFeaturesAsync(
        IDbConnection connection, int tenantId, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.TenantFeatures', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return null;

        var keys = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT FeatureKey
            FROM dbo.TenantFeatures
            WHERE TenantId = @TenantId
              AND IsEnabled = 1
              AND FeatureKey IN (N'guardian_enterprise', N'guardian_advanced', N'guardian_basic')
            """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();

        if (keys.Any(k => string.Equals(k, GuardianPackageCatalog.Enterprise, StringComparison.OrdinalIgnoreCase)))
            return GuardianPackageCatalog.Find(GuardianPackageCatalog.Enterprise);
        if (keys.Any(k => string.Equals(k, GuardianPackageCatalog.Advanced, StringComparison.OrdinalIgnoreCase)))
            return GuardianPackageCatalog.Find(GuardianPackageCatalog.Advanced);
        if (keys.Any(k => string.Equals(k, GuardianPackageCatalog.Basic, StringComparison.OrdinalIgnoreCase)))
            return GuardianPackageCatalog.Find(GuardianPackageCatalog.Basic);

        return null;
    }
}
