using SheikhTravelSystem.Application.Common.Exceptions;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Who is making the current request, as the subscription code needs it. The tenant id comes
/// from the token (or the platform operator's authorised company switch), never from a body.
/// </summary>
public interface ISubscriptionRequestContext
{
    SubscriptionActor Actor { get; }
    int? UserId { get; }
    /// <summary>The tenant the request acts for.</summary>
    int TenantId { get; }
    /// <summary>The tenant the user's own token belongs to.</summary>
    int? TokenTenantId { get; }
    /// <summary>Platform staff are never subject to a tenant's access level.</summary>
    bool IsPlatformStaff { get; }
    /// <summary>
    /// A signed-in user of a company, acting for that company. False for platform staff and
    /// for background work, which the subscription never restricts.
    /// </summary>
    bool IsTenantUserRequest { get; }
    DateTimeOffset UtcNow { get; }
    bool Has(string permission);
}

public static class SubscriptionRequestContextExtensions
{
    public static void Require(this ISubscriptionRequestContext context, string permission)
    {
        if (!context.Has(permission)) throw new ForbiddenException();
    }
}

/// <summary>Emails of the subscription model. Implemented with the notification pipeline.</summary>
public interface ISubscriptionNotifier
{
    /// <summary>Sends the notices due today that have not been sent yet. Returns how many went out.</summary>
    Task<int> SendDueAsync(SubscriptionState state, DateTimeOffset utcNow, CancellationToken ct = default);

    Task<bool> SendInvoiceAsync(int tenantId, SubscriptionInvoiceDto invoice, CancellationToken ct = default);

    /// <summary>A reminder asked for by platform staff. False when the company has no billing email.</summary>
    Task<bool> SendReminderAsync(int tenantId, SubscriptionInvoiceDto invoice, CancellationToken ct = default);

    Task<bool> SendReceiptAsync(int tenantId, string invoiceNumber, decimal amount, string currencyCode, string reference, CancellationToken ct = default);
}

/// <summary>The lifecycle engine, for the "run now" command.</summary>
public interface ISubscriptionLifecycle
{
    /// <summary>Null when another node is already running it.</summary>
    Task<LifecycleRunStats?> RunAsync(DateTimeOffset utcNow, CancellationToken ct = default);
}
