using System.Text.Json;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// What every subscription command does around its own decision: apply it through the
/// repository, bring module rows and the cached entitlement in line, and write the audit event.
/// Keeps the handlers down to "validate, decide, map".
/// </summary>
public sealed class SubscriptionOperations(
    ISubscriptionRepository repository,
    IEntitlementService entitlements,
    ISubscriptionModuleSync modules,
    IAuditEngine audit,
    ISubscriptionRequestContext context)
{
    public ISubscriptionRequestContext Context => context;

    public async Task<SubscriptionMutationResult> ApplyAsync(
        int tenantId,
        string? rowVersion,
        string action,
        string reason,
        Func<SubscriptionState, DateOnly, PlanVersionInfo?, SubscriptionMutation?> decide,
        CancellationToken ct)
    {
        await repository.EnsureAsync(tenantId, context.UtcNow, ct);
        var result = await repository.MutateAsync(tenantId, rowVersion, context.Actor, context.UtcNow, decide, ct);
        await AfterChangeAsync(tenantId, ct);
        await AuditWriteAsync(tenantId, action, reason, new
        {
            statusBefore = result.PreviousStatus.ToString(),
            statusAfter = result.State.Status.ToString(),
            invoices = result.InvoiceNumbers
        }, ct);
        return result;
    }

    /// <summary>After any change: module rows follow plan + overrides, and the next read is fresh.</summary>
    public async Task AfterChangeAsync(int tenantId, CancellationToken ct)
    {
        await modules.SyncAsync(tenantId, ct);
        entitlements.Invalidate(tenantId);
    }

    /// <summary>Every platform write is explained: actor, reason, before and after, mirrored to Audit Center.</summary>
    public Task AuditWriteAsync(int tenantId, string action, string? reason, object? data, CancellationToken ct)
        => audit.RecordAsync(new AuditEventWrite(
            EventKey: AuditEventKeys.SubscriptionChange,
            EntityType: "TenantSubscription",
            EntityId: tenantId,
            Action: action,
            NewValues: data is null ? null : JsonSerializer.Serialize(data),
            Success: true,
            Message: reason,
            TenantId: tenantId,
            TargetTenantId: tenantId,
            ActorTenantId: context.TokenTenantId,
            UserId: context.UserId,
            IpAddress: context.Actor.IpAddress), ct);

    /// <summary>A platform read of one company's subscription data.</summary>
    public Task AuditReadAsync(int tenantId, string action, CancellationToken ct)
    {
        // A company reading its own subscription is not a cross-tenant read.
        if (context.TokenTenantId == tenantId && !context.IsPlatformStaff) return Task.CompletedTask;
        return audit.RecordAsync(new AuditEventWrite(
            EventKey: AuditEventKeys.CrossTenantRead,
            EntityType: "TenantSubscription",
            EntityId: tenantId,
            Action: action,
            NewValues: JsonSerializer.Serialize(new { mode = "single_tenant", tenantId }),
            Success: true,
            Message: $"Read subscription data of company {tenantId}",
            TenantId: tenantId,
            TargetTenantId: tenantId,
            ActorTenantId: context.TokenTenantId,
            UserId: context.UserId,
            IpAddress: context.Actor.IpAddress,
            FailPolicy: AuditFailPolicy.FailLoud), ct);
    }

    /// <summary>A platform read across all companies: one event naming the tenants, not one per tenant.</summary>
    public Task AuditReadAllAsync(string action, IReadOnlyCollection<int> tenantIds, CancellationToken ct)
        => audit.RecordAsync(new AuditEventWrite(
            EventKey: AuditEventKeys.CrossTenantRead,
            EntityType: "TenantSubscription",
            Action: action,
            NewValues: JsonSerializer.Serialize(new { mode = "all_tenants", count = tenantIds.Count, tenantIds }),
            Success: true,
            Message: $"Listed subscriptions of {tenantIds.Count} companies (cross-tenant)",
            TenantId: PlatformTenant.Id,
            TargetTenantId: null,
            ActorTenantId: context.TokenTenantId,
            UserId: context.UserId,
            IpAddress: context.Actor.IpAddress,
            FailPolicy: AuditFailPolicy.FailLoud), ct);

    public static string RowVersion(SubscriptionState state) => Convert.ToBase64String(state.RowVersion);
}

/// <summary>What a subscription command returns: the new status and row version, or the preview.</summary>
public sealed record SubscriptionActionResultDto(
    SubscriptionStatus Status,
    string RowVersion,
    string Message,
    ConsequencePreviewDto? Preview = null,
    IReadOnlyList<string>? InvoiceNumbers = null);
