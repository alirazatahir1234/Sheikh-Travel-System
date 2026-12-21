using System.Data;
using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class PlatformRepository
{
    private const string TenantSelectSql = """
        SELECT t.Id, t.Name, t.Slug, t.Code, t.TenantType,
               COALESCE(tb.Country, (SELECT TOP 1 b.Country FROM Branches b WHERE b.TenantId = t.Id ORDER BY b.Id)) AS Country,
               COALESCE(s.PlanName, t.SubscriptionPlan) AS SubscriptionPlan, t.IsActive, t.CreatedAt,
               (SELECT COUNT(*) FROM Branches b WHERE b.TenantId = t.Id) AS BranchCount,
               (SELECT COUNT(*) FROM Departments d WHERE d.TenantId = t.Id) AS DepartmentCount,
               (SELECT COUNT(*) FROM Roles r WHERE r.TenantId = t.Id) AS RoleCount,
               (SELECT TOP 1
                    CASE WHEN b.City IS NOT NULL AND b.Country IS NOT NULL THEN b.City + N', ' + b.Country
                         WHEN b.City IS NOT NULL THEN b.City
                         WHEN b.Country IS NOT NULL THEN b.Country
                         ELSE NULL END
                FROM Branches b WHERE b.TenantId = t.Id ORDER BY b.Id) AS Location,
               (SELECT COUNT(*) FROM Users u WHERE u.TenantId = t.Id AND u.IsDeleted = 0 AND u.IsActive = 1) AS ActiveUserCount,
               s.MaxUsers,
               (SELECT COUNT(*) FROM Vehicles v WHERE v.TenantId = t.Id AND v.IsDeleted = 0) AS ActiveVehicleCount,
               s.MaxVehicles,
               (SELECT STRING_AGG(m.ModuleCode, N',') WITHIN GROUP (ORDER BY m.ModuleCode)
                FROM TenantModules tm
                INNER JOIN Modules m ON m.Id = tm.ModuleId
                WHERE tm.TenantId = t.Id) AS ModuleCodes,
               s.SubscriptionEndDate,
               s.Status AS SubscriptionStatus,
               (SELECT COUNT(*) FROM DeviceLicences l WHERE l.TenantId = t.Id AND l.Status = N'Active') AS ActiveLicenceCount,
               CASE WHEN s.TenantId IS NULL THEN NULL
                    WHEN COALESCE(s.LicensedUnits, s.MaxGpsDevices, 1) < 1 THEN 1
                    ELSE COALESCE(s.LicensedUnits, s.MaxGpsDevices, 1)
               END AS LicensedUnits
        FROM Tenants t
        LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
        LEFT JOIN TenantBranding tb ON tb.TenantId = t.Id
        """;

    public async Task<IReadOnlyList<TenantListDto>> GetAllTenantsAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<TenantListDto>(new CommandDefinition(
            TenantSelectSql + " WHERE t.DeletedAt IS NULL ORDER BY t.Name",
            cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<TenantListDto>> GetDeletedTenantsAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<TenantListDto>(new CommandDefinition(
            TenantSelectSql + " WHERE t.DeletedAt IS NOT NULL ORDER BY t.DeletedAt DESC",
            cancellationToken: cancellationToken));
        var states = (await connection.QueryAsync<TenantDeletionStatusRow>(new CommandDefinition(
                "SELECT Id, Name, DeletedAt, PurgeRequestedAt, PurgedAt, PurgeError FROM Tenants WHERE DeletedAt IS NOT NULL",
                cancellationToken: cancellationToken)))
            .ToDictionary(r => r.Id);
        return rows
            .Select(r => states.TryGetValue(r.Id, out var st)
                ? r with { DeletionState = st.State, PurgeError = st.PurgeError }
                : r)
            .ToList();
    }

    public async Task<IReadOnlyList<SwitchableTenantRow>> GetSwitchableTenantsAsync(
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<SwitchableTenantRow>(new CommandDefinition(
            """
            SELECT t.Id,
                   t.Name,
                   t.Slug,
                   t.Code,
                   t.IsActive,
                   COALESCE(t.Status, CASE WHEN t.IsActive = 1 THEN N'Active' ELSE N'Suspended' END) AS TenantStatus,
                   s.Status AS SubscriptionStatus
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            WHERE t.DeletedAt IS NULL
            ORDER BY t.Name
            """,
            cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<TenantListDto>> GetTenantByScopeAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<TenantListDto>(new CommandDefinition(
            TenantSelectSql + " WHERE t.Id = @TenantId ORDER BY t.Name",
            new { TenantId = tenantId }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<TenantDetailDto?> GetTenantDetailRowAsync(int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<TenantDetailDto>(new CommandDefinition("""
            SELECT t.Id, t.Name, t.Slug, t.Code, t.TenantType, t.IndustryType,
                   COALESCE(t.StorageModel, N'SharedDatabase') AS StorageModel,
                   COALESCE(t.Status, CASE WHEN t.IsActive = 1 THEN N'Active' ELSE N'Suspended' END) AS Status,
                   t.IsActive, t.DataRegion, t.CreatedAt, t.UpdatedAt,
                   COALESCE(s.PlanName, t.SubscriptionPlan) AS SubscriptionPlan,
                   s.MaxUsers, s.MaxVehicles, s.MaxDrivers, s.MaxBranches, s.MaxGpsDevices,
                   b.Website, b.SupportEmail, b.Country, b.CurrencyCode, b.TimeZone,
                   (SELECT COUNT(*) FROM Branches br WHERE br.TenantId = t.Id) AS BranchCount,
                   (SELECT COUNT(*) FROM Departments d WHERE d.TenantId = t.Id) AS DepartmentCount,
                   (SELECT COUNT(*) FROM Roles r WHERE r.TenantId = t.Id) AS RoleCount,
                   (SELECT TOP 1
                        CASE WHEN br.City IS NOT NULL AND br.Country IS NOT NULL THEN br.City + N', ' + br.Country
                             WHEN br.City IS NOT NULL THEN br.City
                             WHEN br.Country IS NOT NULL THEN br.Country
                             ELSE NULL END
                    FROM Branches br WHERE br.TenantId = t.Id ORDER BY br.Id) AS Location,
                   (SELECT COUNT(*) FROM Users u WHERE u.TenantId = t.Id AND u.IsDeleted = 0 AND u.IsActive = 1) AS ActiveUserCount,
                   (SELECT COUNT(*) FROM Vehicles v WHERE v.TenantId = t.Id AND v.IsDeleted = 0) AS ActiveVehicleCount,
                   (SELECT COUNT(*) FROM Drivers dr WHERE dr.TenantId = t.Id AND dr.IsDeleted = 0) AS ActiveDriverCount
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            LEFT JOIN TenantBranding b ON b.TenantId = t.Id
            WHERE t.Id = @Id
            """, new { Id = id }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<string>> GetTenantModuleCodesOrderedAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var moduleCodes = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT m.ModuleCode
            FROM TenantModules tm
            INNER JOIN Modules m ON m.Id = tm.ModuleId
            WHERE tm.TenantId = @Id
            ORDER BY m.ModuleCode
            """, new { Id = tenantId }, cancellationToken: cancellationToken))).ToList();
        return moduleCodes;
    }

    public async Task<TenantAdminInfoDto?> GetTenantAdminInfoAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<TenantAdminInfoDto>(new CommandDefinition("""
            SELECT TOP 1 u.Id, u.FullName, u.Email, u.Phone,
                   u.IsActive,
                   CASE WHEN u.IsActive = 1 THEN N'Active' ELSE N'Disabled' END AS Status,
                   COALESCE(
                       up.LastLoginAt,
                       (SELECT MAX(s.CreatedAtUtc) FROM AuthSessions s WHERE s.TenantId = u.TenantId AND s.UserId = u.Id)
                   ) AS LastSignInAt
            FROM Users u
            LEFT JOIN UserPresence up ON up.UserId = u.Id
            WHERE u.TenantId = @Id AND u.Role = 1 AND u.IsDeleted = 0
            ORDER BY u.Id
            """, new { Id = tenantId }, cancellationToken: cancellationToken));
        if (row?.LastSignInAt is { } ts && ts.Kind == DateTimeKind.Unspecified)
            row = row with { LastSignInAt = DateTime.SpecifyKind(ts, DateTimeKind.Utc) };
        return row;
    }

    public async Task<TenantCompanyRecord> GetTenantCompanyRecordAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<TenantCompanyRecord>(new CommandDefinition("""
            SELECT tb.LegalName, tb.TradeLicenseNumber, t.InternalNotes,
                   tb.BillingContactName, tb.BillingEmail, tb.BillingAddress, tb.CompanyTRN,
                   (SELECT TOP 1 ps.Value
                    FROM PlatformSettings ps
                    WHERE ps.TenantId = t.Id AND ps.Category = @PhoneCategory AND ps.[Key] = @PhoneKey) AS CompanyPhone
            FROM Tenants t
            LEFT JOIN TenantBilling tb ON tb.TenantId = t.Id
            WHERE t.Id = @TenantId
            """, new
        {
            TenantId = tenantId,
            PhoneCategory = TenantCompanyRecord.PhoneSettingCategory,
            PhoneKey = TenantCompanyRecord.PhoneSettingKey
        }, cancellationToken: cancellationToken)) ?? new TenantCompanyRecord();
    }

    public async Task<bool> UpdateTenantCompanyRecordAsync(
        int tenantId, TenantCompanyRecord record, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // One batch, one transaction: the three places change together or not at all.
        var found = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            UPDATE Tenants SET InternalNotes = @InternalNotes, UpdatedAt = GETUTCDATE() WHERE Id = @TenantId;
            IF @@ROWCOUNT = 0
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            IF EXISTS (SELECT 1 FROM TenantBilling WHERE TenantId = @TenantId)
                UPDATE TenantBilling
                SET LegalName = @LegalName,
                    TradeLicenseNumber = @TradeLicenseNumber,
                    BillingContactName = CASE WHEN @UpdateBilling = 1 THEN @BillingContactName ELSE BillingContactName END,
                    BillingEmail        = CASE WHEN @UpdateBilling = 1 THEN @BillingEmail        ELSE BillingEmail END,
                    BillingAddress      = CASE WHEN @UpdateBilling = 1 THEN @BillingAddress      ELSE BillingAddress END,
                    CompanyTRN          = CASE WHEN @UpdateBilling = 1 THEN @CompanyTRN          ELSE CompanyTRN END
                WHERE TenantId = @TenantId;
            ELSE IF @LegalName IS NOT NULL OR @TradeLicenseNumber IS NOT NULL
                    OR (@UpdateBilling = 1 AND (@BillingContactName IS NOT NULL OR @BillingEmail IS NOT NULL
                        OR @BillingAddress IS NOT NULL OR @CompanyTRN IS NOT NULL))
                INSERT INTO TenantBilling (TenantId, LegalName, TradeLicenseNumber, BillingContactName, BillingEmail, BillingAddress, CompanyTRN)
                VALUES (@TenantId, @LegalName, @TradeLicenseNumber, @BillingContactName, @BillingEmail, @BillingAddress, @CompanyTRN);

            IF EXISTS (SELECT 1 FROM PlatformSettings
                       WHERE TenantId = @TenantId AND Category = @PhoneCategory AND [Key] = @PhoneKey)
                UPDATE PlatformSettings
                SET Value = @CompanyPhone, UpdatedAt = GETUTCDATE()
                WHERE TenantId = @TenantId AND Category = @PhoneCategory AND [Key] = @PhoneKey;
            ELSE IF @CompanyPhone IS NOT NULL
                INSERT INTO PlatformSettings (TenantId, Category, [Key], Value, DataType)
                VALUES (@TenantId, @PhoneCategory, @PhoneKey, @CompanyPhone, N'string');

            COMMIT TRANSACTION;
            SELECT 1;
            """, new
        {
            TenantId = tenantId,
            record.LegalName,
            record.TradeLicenseNumber,
            record.CompanyPhone,
            record.InternalNotes,
            UpdateBilling = record.IncludesBilling ? 1 : 0,
            record.BillingContactName,
            record.BillingEmail,
            record.BillingAddress,
            record.CompanyTRN,
            PhoneCategory = TenantCompanyRecord.PhoneSettingCategory,
            PhoneKey = TenantCompanyRecord.PhoneSettingKey
        }, cancellationToken: cancellationToken));
        return found == 1;
    }

    public async Task<IReadOnlyList<string>> GetLegacyModuleKeysAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var json = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT EnabledModulesJson FROM Tenants WHERE Id = @Id",
            new { Id = tenantId }, cancellationToken: cancellationToken));
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try { return JsonSerializer.Deserialize<string[]>(json) ?? Array.Empty<string>(); }
        catch { return Array.Empty<string>(); }
    }

    public async Task<TenantManagementStatsDto> GetTenantManagementStatsGlobalAsync(CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleAsync<TenantManagementStatsDto>(new CommandDefinition("""
                SELECT
                    (SELECT COUNT(*) FROM Tenants WHERE IsActive = 1) AS ActiveTenants,
                    (SELECT COUNT(*) FROM Users WHERE IsDeleted = 0 AND IsActive = 1
                       AND TenantId NOT IN (SELECT Id FROM Tenants WHERE DeletedAt IS NOT NULL)) AS ActiveUsers,
                    (SELECT COUNT(*) FROM Vehicles WHERE IsDeleted = 0
                       AND TenantId NOT IN (SELECT Id FROM Tenants WHERE DeletedAt IS NOT NULL)) AS ActiveVehicles,
                    (SELECT COUNT(*) FROM TenantSubscriptions
                     WHERE TenantId NOT IN (SELECT Id FROM Tenants WHERE DeletedAt IS NOT NULL)
                       AND SubscriptionEndDate IS NOT NULL
                       AND SubscriptionEndDate >= GETUTCDATE()
                       AND SubscriptionEndDate <= DATEADD(day, 30, GETUTCDATE())) AS ExpiringPlans,
                    -- No revenue here: it comes from the subscriptions (MRR, ARR, collected), SG-47.
                    (SELECT COUNT(*) FROM Tenants
                     WHERE DeletedAt IS NULL
                       AND CreatedAt >= DATEFROMPARTS(YEAR(GETUTCDATE()), MONTH(GETUTCDATE()), 1)) AS TenantsAddedThisMonth
                """, cancellationToken: cancellationToken));
    }

    public async Task<TenantManagementStatsDto> GetTenantManagementStatsScopedAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleAsync<TenantManagementStatsDto>(new CommandDefinition("""
            SELECT
                (SELECT COUNT(*) FROM Tenants WHERE Id = @TenantId AND IsActive = 1) AS ActiveTenants,
                (SELECT COUNT(*) FROM Users WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1) AS ActiveUsers,
                (SELECT COUNT(*) FROM Vehicles WHERE TenantId = @TenantId AND IsDeleted = 0) AS ActiveVehicles,
                (SELECT COUNT(*) FROM TenantSubscriptions
                 WHERE TenantId = @TenantId
                   AND SubscriptionEndDate IS NOT NULL
                   AND SubscriptionEndDate >= GETUTCDATE()
                   AND SubscriptionEndDate <= DATEADD(day, 30, GETUTCDATE())) AS ExpiringPlans,
                -- No revenue here: it comes from the subscriptions (MRR, ARR, collected), SG-47.
                0 AS TenantsAddedThisMonth
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<bool?> SetTenantActiveAsync(
        IDbConnection connection, IDbTransaction transaction, int id, bool isActive,
        CancellationToken cancellationToken = default)
    {
        // The row is locked for the rest of the transaction, so the state read here is the one replaced.
        var current = (await connection.QueryAsync<bool>(new CommandDefinition("""
            SELECT CAST(COALESCE(IsActive, 0) AS BIT) FROM Tenants WITH (UPDLOCK, ROWLOCK) WHERE Id = @Id AND DeletedAt IS NULL
            """, new { Id = id }, transaction, cancellationToken: cancellationToken))).ToList();
        if (current.Count == 0) return null;

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Tenants
            SET IsActive = @IsActive,
                Status = CASE WHEN @IsActive = 1 THEN N'Active' ELSE N'Suspended' END,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @Id AND DeletedAt IS NULL
            """, new { Id = id, IsActive = isActive }, transaction, cancellationToken: cancellationToken));
        return current[0];
    }

    public async Task<TenantUpdateChange?> UpdateTenantAsync(
        System.Data.IDbConnection connection, System.Data.IDbTransaction transaction,
        int id, string name, string? subscriptionPlan,
        CancellationToken cancellationToken = default)
    {
        // 1) Read current state under UPDLOCK so the caller's audit row is consistent.
        var before = await connection.QuerySingleOrDefaultAsync<(string Name, string? SubscriptionPlan, DateTime? DeletedAt)>(new CommandDefinition(
            "SELECT Name, SubscriptionPlan, DeletedAt FROM Tenants WITH (UPDLOCK, ROWLOCK) WHERE Id = @Id",
            new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));
        if (before.Name is null) return null; // company not found
        if (before.DeletedAt is not null)
            throw new ConflictException("This company is archived. Restore it before making changes.");

        var hadSubscription = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM TenantSubscriptions WHERE TenantId = @Id) THEN 1 ELSE 0 END",
            new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));

        // 2) UPDATE Tenants — plan of a managed subscription is not changed here.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Tenants
            SET Name = @Name,
                SubscriptionPlan = CASE
                    WHEN EXISTS (SELECT 1 FROM TenantSubscriptions s WHERE s.TenantId = @Id AND s.PlanVersionId IS NOT NULL)
                    THEN SubscriptionPlan ELSE COALESCE(@SubscriptionPlan, SubscriptionPlan) END,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @Id
            """, new { Id = id, Name = name, SubscriptionPlan = subscriptionPlan },
            transaction: transaction, cancellationToken: cancellationToken));

        // 3) Update or create TenantSubscriptions when not managed.
        if (!string.IsNullOrWhiteSpace(subscriptionPlan))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM TenantSubscriptions WHERE TenantId = @Id AND PlanVersionId IS NOT NULL)
                    SELECT 0;
                ELSE IF EXISTS (SELECT 1 FROM TenantSubscriptions WHERE TenantId = @Id)
                    UPDATE TenantSubscriptions
                    SET PlanName = COALESCE(@PlanName, PlanName),
                        SubscriptionCode = COALESCE(@SubscriptionCode, SubscriptionCode),
                        UpdatedAt = GETUTCDATE()
                    WHERE TenantId = @Id;
                ELSE
                    INSERT INTO TenantSubscriptions (TenantId, PlanName, MaxUsers, MaxVehicles, MaxDrivers, MaxBranches, MaxGpsDevices, Status,
                        SubscriptionStartDate, SubscriptionEndDate, NextBillingDate, BillingCycle, CurrencyCode, AutoRenew)
                    VALUES (@Id, COALESCE(@PlanName, N'Enterprise'), NULL, NULL, NULL, NULL, 1, N'Active',
                        GETUTCDATE(), DATEADD(month, 12, GETUTCDATE()), GETUTCDATE(), @Cycle, N'PKR', 1);
                """, new
            {
                Id = id,
                PlanName = subscriptionPlan,
                SubscriptionCode = SubscriptionPlanCatalog.Resolve(subscriptionPlan).SubscriptionCode,
                Cycle = SubscriptionBillingCycle.Default
            }, transaction: transaction, cancellationToken: cancellationToken));
        }

        // 4) Re-read to see the actual new state (the CASE may have kept the old plan).
        var after = await connection.QuerySingleAsync<(string Name, string? SubscriptionPlan)>(new CommandDefinition(
            "SELECT Name, SubscriptionPlan FROM Tenants WHERE Id = @Id",
            new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));

        var subscriptionCreated = !hadSubscription && await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM TenantSubscriptions WHERE TenantId = @Id) THEN 1 ELSE 0 END",
            new { Id = id }, transaction: transaction, cancellationToken: cancellationToken));

        return new TenantUpdateChange
        {
            OldName = before.Name,
            NewName = after.Name,
            OldPlan = before.SubscriptionPlan,
            NewPlan = after.SubscriptionPlan,
            SubscriptionCreated = subscriptionCreated
        };
    }

    public async Task<(string? DefaultWorkspaceKey, string? HomeRoute, string? RoleCode)?> GetUserWorkspaceProfileAsync(
        int userId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // Prefer the home Users row for this userId. Do not require u.TenantId = scoped
        // tenant — platform SuperAdmin company deep-links (X-Tenant-Id) would otherwise
        // miss yesterday/home workspace profiles and lose elevated RoleCode hints.
        // When multiple rows exist, prefer the matching tenant then lowest Id.
        return await connection.QuerySingleOrDefaultAsync<(string? DefaultWorkspaceKey, string? HomeRoute, string? RoleCode)>(
            new CommandDefinition("""
                SELECT TOP 1 u.DefaultWorkspaceKey, u.HomeRoute,
                       (SELECT TOP 1 r.Code
                        FROM UserRoles ur INNER JOIN Roles r ON r.Id = ur.RoleId AND r.IsActive = 1
                        WHERE ur.UserId = u.Id
                        ORDER BY COALESCE(r.SortOrder, 9999), r.Code) AS RoleCode
                FROM Users u
                WHERE u.Id = @UserId AND u.IsDeleted = 0
                ORDER BY CASE WHEN u.TenantId = @TenantId THEN 0 ELSE 1 END, u.Id
                """,
                new { UserId = userId, TenantId = tenantId },
                cancellationToken: cancellationToken));
    }

    public async Task<(string? DefaultDashboardKey, string? DefaultWorkspaceKey, string? RoleCode)?> GetUserDashboardProfileAsync(
        int userId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<(
            string? DefaultDashboardKey, string? DefaultWorkspaceKey, string? RoleCode)>(new CommandDefinition("""
            SELECT u.DefaultDashboardKey, u.DefaultWorkspaceKey,
                   (SELECT TOP 1 r.Code FROM UserRoles ur
                    INNER JOIN Roles r ON r.Id = ur.RoleId AND r.IsActive = 1
                    WHERE ur.UserId = u.Id
                    ORDER BY COALESCE(r.SortOrder, 9999), r.Code) AS RoleCode
            FROM Users u
            WHERE u.Id = @UserId AND u.TenantId = @TenantId AND u.IsDeleted = 0
            """,
            new { UserId = userId, TenantId = tenantId },
            cancellationToken: cancellationToken));
    }

    // ── Company lifecycle (X1) ───────────────────────────────────────────

    public async Task<TenantDeletionStatusRow?> GetTenantDeletionStatusAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<TenantDeletionStatusRow>(new CommandDefinition(
            "SELECT Id, Name, DeletedAt, PurgeRequestedAt, PurgedAt, PurgeError FROM Tenants WHERE Id = @TenantId",
            new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<TenantDeletionProtectionFacts> GetTenantDeletionProtectionFactsAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleAsync<TenantDeletionProtectionFacts>(new CommandDefinition("""
            SELECT
                (SELECT TOP 1 s.Status FROM TenantSubscriptions s WHERE s.TenantId = @TenantId) AS SubscriptionStatus,
                CAST(ISNULL((SELECT TOP 1
                    CASE
                        WHEN s.UnitPriceYearly IS NOT NULL AND s.UnitPriceYearly > 0
                            THEN s.UnitPriceYearly * CASE WHEN ISNULL(s.LicensedUnits, s.MaxGpsDevices) > 1 THEN ISNULL(s.LicensedUnits, s.MaxGpsDevices) ELSE 1 END
                        WHEN ISNULL(s.UnitPrice, 0) > 0
                            THEN s.UnitPrice * CASE WHEN ISNULL(s.LicensedUnits, s.MaxGpsDevices) > 1 THEN ISNULL(s.LicensedUnits, s.MaxGpsDevices) ELSE 1 END
                        ELSE ISNULL(s.MonthlyAmount, 0)
                    END
                    FROM TenantSubscriptions s WHERE s.TenantId = @TenantId), 0) AS DECIMAL(18, 2)) AS SubscriptionAmount,
                (SELECT COUNT(*) FROM TenantInvoices i WHERE i.TenantId = @TenantId AND i.Kind = N'Invoice'
                   AND i.Status IN (N'Open', N'PartiallyPaid') AND i.Amount - i.AmountPaid > 0) AS UnpaidInvoiceCount,
                CAST(ISNULL((SELECT SUM(i.Amount - i.AmountPaid) FROM TenantInvoices i WHERE i.TenantId = @TenantId AND i.Kind = N'Invoice'
                   AND i.Status IN (N'Open', N'PartiallyPaid') AND i.Amount - i.AmountPaid > 0), 0) AS DECIMAL(18, 2)) AS UnpaidBalance,
                COALESCE(
                    (SELECT TOP 1 i.CurrencyCode FROM TenantInvoices i WHERE i.TenantId = @TenantId AND i.Kind = N'Invoice'
                       AND i.Status IN (N'Open', N'PartiallyPaid') AND i.Amount - i.AmountPaid > 0),
                    (SELECT TOP 1 s.CurrencyCode FROM TenantSubscriptions s WHERE s.TenantId = @TenantId),
                    N'PKR'
                ) AS CurrencyCode
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<bool> SoftDeleteTenantAsync(int tenantId, int userId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Tenants
            SET IsActive = 0,
                Status = N'Suspended',
                DeletedAt = SYSUTCDATETIME(),
                DeletedByUserId = @UserId,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @TenantId AND Id <> 1 AND DeletedAt IS NULL
            """, new { TenantId = tenantId, UserId = userId }, cancellationToken: cancellationToken));
        return affected > 0;
    }

    public async Task<bool> RestoreTenantAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // Can only restore if archived and purge has not started (PurgeRequestedAt IS NULL or PurgeError IS NOT NULL for a failed retry).
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Tenants
            SET DeletedAt = NULL,
                DeletedByUserId = NULL,
                PurgeError = NULL,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @TenantId AND DeletedAt IS NOT NULL AND PurgeRequestedAt IS NULL
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
        return affected > 0;
    }

    public async Task<bool> RequestTenantPurgeAsync(int tenantId, int userId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Tenants
            SET PurgeRequestedAt = SYSUTCDATETIME(),
                PurgeRequestedByUserId = @UserId,
                PurgeError = NULL,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @TenantId AND Id <> 1 AND DeletedAt IS NOT NULL AND PurgeRequestedAt IS NULL AND PurgedAt IS NULL
            """, new { TenantId = tenantId, UserId = userId }, cancellationToken: cancellationToken));
        return affected > 0;
    }

    public async Task<TenantArchiveCheckRow?> GetTenantArchiveCheckAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<TenantArchiveCheckRow>(new CommandDefinition(
            "SELECT DeletedAt FROM Tenants WHERE Id = @TenantId",
            new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }
}
