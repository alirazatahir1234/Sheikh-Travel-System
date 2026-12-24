using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Marks a command that must keep working while a company is read-only: safety first
/// (SOS, location sharing) and nothing that changes business data.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AllowWhileReadOnlyAttribute : Attribute;

/// <summary>
/// The server decides, not the UI: while a company is Restricted (read-only), every command a
/// tenant user sends is stopped with 402 SUBSCRIPTION_READ_ONLY. Queries pass. Platform staff,
/// background jobs and the commands listed here are not affected.
/// </summary>
public sealed class SubscriptionEntitlementBehavior<TRequest, TResponse>(
    IEntitlementService entitlements,
    ISubscriptionRequestContext context)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    // Decided once per request type.
    private static readonly bool Guarded = SubscriptionReadOnlyRules.IsGuardedWrite(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!Guarded || !context.IsTenantUserRequest)
            return await next();

        var entitlement = await entitlements.GetAsync(context.TenantId, cancellationToken);
        if (entitlement.IsReadOnly)
        {
            throw new SubscriptionBlockedException(
                SubscriptionBlockCodes.ReadOnly,
                "Your subscription is read-only",
                entitlement.Status,
                entitlement.SuspendsOn,
                entitlement.IsLicensed(TenantModuleCatalog.GpsModuleCode)
                    ? "Read-only until the invoice is paid. Live map and vehicle records still work."
                    : "Read-only until the invoice is paid. You can still open your records.");
        }

        return await next();
    }
}

public static class SubscriptionReadOnlyRules
{
    /// <summary>Safety commands of the driver app and the GPS intake: they always go through.</summary>
    private static readonly HashSet<string> AlwaysAllowed = new(StringComparer.Ordinal)
    {
        "DriverPostLocationCommand",
        "DriverPostLocationBatchCommand",
        "DriverSosCommand",
        "IngestPositionCommand"
    };

    /// <summary>
    /// Signing in and out, reading notifications and the company's own billing actions are not
    /// business writes: a read-only company still needs them.
    /// </summary>
    private static readonly string[] ExemptNamespaces =
    [
        ".Features.Auth",
        ".Features.Notifications",
        ".Features.Subscriptions"
    ];

    /// <summary>A write is, by this codebase's convention, a MediatR request whose name ends in "Command".</summary>
    public static bool IsGuardedWrite(Type requestType)
    {
        if (!requestType.Name.EndsWith("Command", StringComparison.Ordinal)) return false;
        if (AlwaysAllowed.Contains(requestType.Name)) return false;
        if (requestType.IsDefined(typeof(AllowWhileReadOnlyAttribute), inherit: false)) return false;

        var ns = requestType.Namespace ?? string.Empty;
        return !ExemptNamespaces.Any(exempt => ns.Contains(exempt, StringComparison.Ordinal));
    }
}
