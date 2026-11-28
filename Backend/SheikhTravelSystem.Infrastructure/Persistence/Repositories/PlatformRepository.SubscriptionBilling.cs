using Dapper;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class PlatformRepository
{
    // Billing itself lives in SubscriptionRepository. What stays here are the few lookups the
    // company context, the login gate and the notification code already used.

    /// <summary>
    /// True when the company's subscription status holds something back (read-only or blocked).
    /// Kept for the company context the mobile app reads; the entitlement is the full answer.
    /// </summary>
    public async Task<bool> AreSubscriptionFeaturesLockedAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT CAST(CASE WHEN Status IN (N'Restricted', N'Suspended', N'Expired', N'Pending', N'Terminated') THEN 1 ELSE 0 END AS BIT)
            FROM TenantSubscriptions WHERE TenantId = @TenantId
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    /// <summary>What is owed on invoices past their due date. Overdue is derived from the due date, never stored.</summary>
    public async Task<decimal> SumOverdueSubscriptionInvoicesAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<decimal>(new CommandDefinition("""
            SELECT COALESCE(SUM(Amount - AmountPaid), 0)
            FROM TenantInvoices
            WHERE TenantId = @TenantId AND Kind = N'Invoice'
              AND Status IN (N'Open', N'PartiallyPaid')
              AND DueOn < CAST(SYSUTCDATETIME() AS DATE)
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<int> CountActiveVehiclesAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM Vehicles WHERE TenantId = @TenantId AND IsDeleted = 0",
            new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Where billing mail goes: the company's billing email, else its support email (kept on
    /// TenantBranding, not Tenants), else its first active owner or admin. Roles come from
    /// UserRoles/Roles — Users.Role is the legacy numeric enum and must not be compared to codes.
    /// </summary>
    internal const string ResolveBillingEmailSql = """
        SELECT TOP 1 COALESCE(NULLIF(LTRIM(RTRIM(tb.BillingEmail)), N''), NULLIF(LTRIM(RTRIM(b.SupportEmail)), N''), u.Email)
        FROM Tenants t
        LEFT JOIN TenantBilling tb ON tb.TenantId = t.Id
        LEFT JOIN TenantBranding b ON b.TenantId = t.Id
        OUTER APPLY (
            SELECT TOP 1 usr.Email
            FROM Users usr
            INNER JOIN UserRoles ur ON ur.UserId = usr.Id
            INNER JOIN Roles r ON r.Id = ur.RoleId AND r.IsActive = 1
            WHERE usr.TenantId = t.Id AND usr.IsDeleted = 0 AND usr.IsActive = 1
              AND r.Code IN (N'OWNER', N'TENANT_ADMIN', N'ADMIN', N'SUPER_ADMIN')
            ORDER BY CASE r.Code WHEN N'OWNER' THEN 0 WHEN N'TENANT_ADMIN' THEN 1 WHEN N'ADMIN' THEN 2 ELSE 3 END, usr.Id
        ) u
        WHERE t.Id = @TenantId
        """;

    public async Task<string?> ResolveBillingEmailAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            ResolveBillingEmailSql, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    /// <summary>Whether the company itself is switched on, with its stored subscription status.</summary>
    public async Task<(bool TenantIsActive, string SubscriptionStatus, DateTime? PaidThroughUtc, DateTime? AccessExpiresAtUtc)?> GetTenantSubscriptionAccessAsync(
        int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<(
            bool? TenantActive, string? Status, DateTime? PaidThrough, DateTime? AccessExpires)>(
            new CommandDefinition("""
                SELECT COALESCE(t.IsActive, 0) AS TenantActive,
                       COALESCE(s.Status, N'Active') AS Status,
                       s.PaidThroughUtc AS PaidThrough,
                       s.AccessExpiresAtUtc AS AccessExpires
                FROM Tenants t
                LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
                WHERE t.Id = @TenantId
                """, new { TenantId = tenantId }, cancellationToken: cancellationToken));

        if (row.TenantActive is null && row.Status is null)
            return null;

        return (row.TenantActive ?? false, row.Status ?? "Active", row.PaidThrough, row.AccessExpires);
    }
}
