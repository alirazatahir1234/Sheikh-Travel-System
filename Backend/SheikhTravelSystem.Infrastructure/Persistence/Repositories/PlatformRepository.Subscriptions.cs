using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class PlatformRepository
{
    public async Task<CompanyLicenseDto?> LoadCompanyLicenseAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition("""
            SELECT
                t.Id AS TenantId,
                t.Name AS CompanyName,
                COALESCE(s.SubscriptionCode, sp.SubscriptionCode) AS SubscriptionCode,
                COALESCE(s.PlanName, t.SubscriptionPlan, sp.DisplayName) AS PlanName,
                COALESCE(sp.DisplayName, s.PlanName, t.SubscriptionPlan) AS PlanDisplayName,
                COALESCE(s.Status, N'Active') AS Status,
                s.SubscriptionStartDate AS StartDate,
                s.SubscriptionEndDate AS EndDate,
                COALESCE(s.AutoRenew, 1) AS AutoRenew,
                -- A managed subscription stores its effective limits (plan version + overrides);
                -- NULL there means unlimited, so the plan row is not a fallback for it.
                s.PlanVersionId,
                CASE WHEN s.PlanVersionId IS NOT NULL THEN s.MaxUsers ELSE COALESCE(s.MaxUsers, sp.MaxUsers) END AS MaxUsers,
                CASE WHEN s.PlanVersionId IS NOT NULL THEN s.MaxDrivers ELSE COALESCE(s.MaxDrivers, sp.MaxDrivers) END AS MaxDrivers,
                COALESCE(s.MaxVehicles, sp.MaxVehicles) AS MaxVehicles,
                CASE WHEN s.PlanVersionId IS NOT NULL THEN s.MaxBranches ELSE COALESCE(s.MaxBranches, sp.MaxBranches) END AS MaxBranches,
                COALESCE(s.MaxGpsDevices, sp.MaxGpsDevices) AS MaxGpsDevices,
                CASE WHEN s.PlanVersionId IS NOT NULL THEN s.StorageQuotaGb ELSE COALESCE(s.StorageQuotaGb, sp.StorageQuotaGb) END AS StorageQuotaGb,
                CASE WHEN s.PlanVersionId IS NOT NULL THEN s.AICredits ELSE COALESCE(s.AICredits, sp.AICredits) END AS AICredits,
                COALESCE(s.GPSEnabled, sp.GPSEnabled, 1) AS GPSEnabled,
                sp.DefaultModuleCodesJson,
                (SELECT COUNT(*) FROM Users u WHERE u.TenantId = t.Id AND u.IsDeleted = 0 AND u.IsActive = 1) AS UsedUsers,
                (SELECT COUNT(*) FROM Drivers d WHERE d.TenantId = t.Id AND d.IsDeleted = 0) AS UsedDrivers,
                (SELECT COUNT(*) FROM Vehicles v WHERE v.TenantId = t.Id AND v.IsDeleted = 0) AS UsedVehicles,
                (SELECT COUNT(*) FROM Branches b WHERE b.TenantId = t.Id) AS UsedBranches,
                (SELECT COUNT(*) FROM GpsDevices g
                 INNER JOIN Vehicles v ON v.Id = g.VehicleId AND v.TenantId = t.Id AND v.IsDeleted = 0
                 WHERE g.IsDeleted = 0) AS UsedGpsDevices
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            LEFT JOIN SubscriptionPlans sp ON sp.SubscriptionCode = COALESCE(
                s.SubscriptionCode,
                CASE
                    WHEN UPPER(COALESCE(s.PlanName, t.SubscriptionPlan, N'')) LIKE N'%ENTERPRISE%' THEN N'ENTERPRISE'
                    WHEN UPPER(COALESCE(s.PlanName, t.SubscriptionPlan, N'')) LIKE N'%PRO%' THEN N'PRO'
                    WHEN UPPER(COALESCE(s.PlanName, t.SubscriptionPlan, N'')) LIKE N'%STARTER%' THEN N'STARTER'
                    ELSE N'ENTERPRISE'
                END)
            WHERE t.Id = @TenantId
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));

        if (row is null) return null;

        var planName = (string?)row.PlanName;
        var subscriptionCode = (string?)row.SubscriptionCode;
        var licensedFromDb = SubscriptionPlanCatalog.ParseModuleCodes((string?)row.DefaultModuleCodesJson);
        var licensed = licensedFromDb.Count > 0
            ? licensedFromDb
            : SubscriptionPlanCatalog.LicensedModuleCodes(subscriptionCode ?? planName);

        var installed = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT m.ModuleCode
            FROM TenantModules tm
            INNER JOIN Modules m ON m.Id = tm.ModuleId
            WHERE tm.TenantId = @TenantId
            ORDER BY m.ModuleCode
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken))).ToList();

        return new CompanyLicenseDto(
            CompanyId: (int)row.TenantId,
            TenantId: (int)row.TenantId,
            CompanyName: (string)row.CompanyName,
            SubscriptionCode: subscriptionCode,
            PlanName: planName,
            PlanDisplayName: (string?)row.PlanDisplayName,
            Status: (string)row.Status,
            StartDate: (DateTime?)row.StartDate,
            EndDate: (DateTime?)row.EndDate,
            // SQL BIT / COALESCE(..., 1) often arrives as int via Dapper dynamic — do not cast (bool).
            AutoRenew: AsSqlBool(row.AutoRenew),
            // Licensed = plan plus overrides, which is exactly what the module rows hold.
            LicensedModules: (int?)row.PlanVersionId is not null && installed.Count > 0 ? installed : licensed.ToList(),
            InstalledModules: installed,
            MaxUsers: (int?)row.MaxUsers,
            MaxDrivers: (int?)row.MaxDrivers,
            MaxVehicles: (int?)row.MaxVehicles,
            MaxBranches: (int?)row.MaxBranches,
            MaxGpsDevices: (int?)row.MaxGpsDevices,
            StorageQuotaGb: (int?)row.StorageQuotaGb,
            AICredits: (int?)row.AICredits,
            GPSEnabled: AsSqlBool(row.GPSEnabled),
            UsedUsers: (int)row.UsedUsers,
            UsedDrivers: (int)row.UsedDrivers,
            UsedVehicles: (int)row.UsedVehicles,
            UsedBranches: (int)row.UsedBranches,
            UsedGpsDevices: (int)row.UsedGpsDevices);
    }

    /// <summary>
    /// Dapper <c>dynamic</c> maps SQL Server BIT (and numeric COALESCE defaults) as
    /// <see cref="int"/> / <see cref="byte"/>; a direct <c>(bool)</c> cast throws
    /// <see cref="Microsoft.CSharp.RuntimeBinder.RuntimeBinderException"/>.
    /// </summary>
    private static bool AsSqlBool(object? value) => value switch
    {
        null => false,
        bool b => b,
        byte by => by != 0,
        short s => s != 0,
        int i => i != 0,
        long l => l != 0,
        decimal d => d != 0,
        _ => Convert.ToBoolean(value)
    };

    public async Task<string?> ResolvePlanNameAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT COALESCE(s.PlanName, t.SubscriptionPlan, s.SubscriptionCode)
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            WHERE t.Id = @TenantId
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<SubscriptionPlanDto>> LoadSubscriptionPlansFromDbAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var connection = dbFactory.CreateConnection();
            var rows = (await connection.QueryAsync<(
                string SubscriptionCode, string DisplayName, string? Description, string PlanType, string Status,
                int SortOrder, int? DurationMonths, bool IsDefault, bool Visible, string? DocumentationUrl,
                string? DefaultModuleCodesJson, int? MaxUsers, int? MaxVehicles, int? MaxDrivers,
                int? MaxBranches, int? MaxGpsDevices, int? StorageQuotaGb, int? AICredits, bool GPSEnabled)>(
                new CommandDefinition("""
                        SELECT SubscriptionCode, DisplayName, Description, PlanType, Status, SortOrder,
                               DurationMonths, IsDefault, Visible, DocumentationUrl, DefaultModuleCodesJson,
                               MaxUsers, MaxVehicles, MaxDrivers, MaxBranches, MaxGpsDevices,
                               StorageQuotaGb, AICredits, GPSEnabled
                        FROM SubscriptionPlans
                        WHERE Visible = 1
                          AND (PlanType IS NULL OR PlanType <> N'TrackerAnnual')
                        ORDER BY SortOrder, DisplayName
                        """, cancellationToken: cancellationToken))).ToList();

            return rows.Select(r => new SubscriptionPlanDto(
                r.SubscriptionCode,
                r.DisplayName,
                r.Description,
                r.PlanType,
                r.Status,
                r.SortOrder,
                r.DurationMonths,
                r.IsDefault,
                r.Visible,
                r.DocumentationUrl,
                SubscriptionPlanCatalog.ParseModuleCodes(r.DefaultModuleCodesJson),
                r.MaxUsers,
                r.MaxVehicles,
                r.MaxDrivers,
                r.MaxBranches,
                r.MaxGpsDevices,
                r.StorageQuotaGb,
                r.AICredits,
                r.GPSEnabled)).ToList();
        }
        catch
        {
            // Table may not exist yet.
            return Array.Empty<SubscriptionPlanDto>();
        }
    }
}
