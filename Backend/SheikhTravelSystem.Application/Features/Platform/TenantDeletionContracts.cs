using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>Where a company is on the way out. Stored as columns on <c>Tenants</c>.</summary>
public static class TenantDeletionState
{
    /// <summary>Hidden, users blocked, all data kept. Can be restored.</summary>
    public const string Archived = "Archived";
    /// <summary>Permanent delete asked for; the background worker is removing the data.</summary>
    public const string Deleting = "Deleting";
    /// <summary>The permanent delete stopped with an error. Still archived; can be tried again.</summary>
    public const string Failed = "Failed";
    /// <summary>Data removed. Only the company record, SheikhGo billing and the audit log remain.</summary>
    public const string Deleted = "Deleted";
}

/// <summary>Archive / permanent-delete status of one company (class, not tuple — Dapper bug).</summary>
public sealed class TenantDeletionStatusRow
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DateTime? DeletedAt { get; init; }
    public DateTime? PurgeRequestedAt { get; init; }
    public DateTime? PurgedAt { get; init; }
    public string? PurgeError { get; init; }

    public bool IsArchived => DeletedAt is not null;

    public string? State =>
        PurgedAt is not null ? TenantDeletionState.Deleted
        : PurgeRequestedAt is not null && PurgeError is not null ? TenantDeletionState.Failed
        : PurgeRequestedAt is not null ? TenantDeletionState.Deleting
        : DeletedAt is not null ? TenantDeletionState.Archived
        : null;
}

/// <summary>Facts behind the protections: a paying company, or one that owes money, is never removed.</summary>
public sealed class TenantDeletionProtectionFacts
{
    public string? SubscriptionStatus { get; init; }
    public decimal SubscriptionAmount { get; init; }
    public int UnpaidInvoiceCount { get; init; }
    public decimal UnpaidBalance { get; init; }
    public string? CurrencyCode { get; init; }
}

/// <summary>The protections, as one place both archive and permanent delete use.</summary>
public static class TenantDeletionRules
{
    /// <summary>
    /// Subscription states that protect a company. Includes Suspended by user's decision:
    /// "end it on Subscriptions first". Uses CountsTowardsMrr + Suspended.
    /// </summary>
    public static bool IsProtectedStatus(SubscriptionStatus status) =>
        status.CountsTowardsMrr() || status == SubscriptionStatus.Suspended;

    /// <summary>Null when the company may be archived/deleted; otherwise the reason, ready to show.</summary>
    public static string? WhyProtected(int tenantId, TenantDeletionProtectionFacts facts)
    {
        if (tenantId == PlatformTenant.Id)
            return "The platform company cannot be deleted.";

        if (facts.SubscriptionAmount > 0
            && !string.IsNullOrWhiteSpace(facts.SubscriptionStatus)
            && Enum.TryParse<SubscriptionStatus>(facts.SubscriptionStatus, true, out var status)
            && IsProtectedStatus(status))
        {
            return $"This company has a paid subscription that is still {facts.SubscriptionStatus}. Cancel or end it first.";
        }

        if (facts.UnpaidInvoiceCount > 0)
        {
            var money = SubscriptionBannerBuilder.Money(facts.UnpaidBalance, facts.CurrencyCode ?? "PKR");
            return $"This company has {facts.UnpaidInvoiceCount} unpaid invoice(s) ({money}). Settle or void them first.";
        }

        return null;
    }

    /// <summary>Same rule everywhere: spaces around the name and letter case do not matter.</summary>
    public static bool NameMatches(string? typed, string name) =>
        string.Equals(typed?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed record TenantPurgeTableDto(string Table, long Rows);

/// <summary>What a permanent delete would do. Nothing is changed by building it.</summary>
public sealed record TenantPurgePreviewDto(
    int TenantId,
    string Name,
    string? State,
    long RowsToDelete,
    IReadOnlyList<TenantPurgeTableDto> Deleted,
    IReadOnlyList<TenantPurgeTableDto> Kept,
    /// <summary>Links from rows that stay to rows that go, set to empty so the delete can go ahead.</summary>
    IReadOnlyList<TenantPurgeTableDto> LinksCleared,
    /// <summary>Anything listed here stops the delete; nothing is removed.</summary>
    IReadOnlyList<string> Blockers,
    string? ProtectedReason,
    string? PurgeError);

/// <summary>Reads and removes one archived company's data (Infrastructure).</summary>
public interface ITenantPurgeService
{
    Task<TenantPurgePreviewDto> PreviewAsync(int tenantId, CancellationToken cancellationToken = default);

    /// <summary>Wakes the background worker so a requested delete starts now instead of at the next poll.</summary>
    void Wake();
}

/// <summary>Minimal row for the archived-company guard (class, not tuple — Dapper bug).</summary>
public sealed class TenantArchiveCheckRow
{
    public DateTime? DeletedAt { get; init; }
}
