using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Domain.Constants;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Infrastructure.Persistence;

public class TenantProvisioningService(
    IDbConnectionFactory dbFactory,
    IPasswordHasher passwordHasher,
    IOptions<LocalizationOptions> localization,
    IAuditEngine auditEngine,
    SubscriptionRepository subscriptionRepository,
    ILogger<TenantProvisioningService> logger) : ITenantProvisioningService
{
    private static readonly (string Name, string Code)[] DefaultRoles =
    [
        ("Tenant Admin", "TENANT_ADMIN"),
        ("Owner", "OWNER"),
        ("Fleet Manager", "FLEET_MANAGER"),
        ("Dispatcher", "DISPATCHER"),
        ("GPS Operator", "GPS_OPERATOR"),
        ("Driver Manager", "DRIVER_MANAGER"),
        ("Accountant", "ACCOUNTANT"),
        ("Driver", "DRIVER"),
    ];

    public async Task<int> ProvisionAsync(
        ProvisionTenantCommand request,
        SubscriptionSetup subscriptionSetup,
        SubscriptionActor actor,
        DateTimeOffset utcNow,
        int? createdByUserId,
        CancellationToken cancellationToken = default)
    {
        // One timezone for branding, the General/Timezone setting and the HQ branch: the requested one,
        // else the platform default (Localization:DefaultTimeZone). An explicit value (e.g. Asia/Dubai) is kept.
        request = request with
        {
            TimeZone = string.IsNullOrWhiteSpace(request.TimeZone)
                ? localization.Value.EffectiveDefaultTimeZone
                : request.TimeZone.Trim()
        };

        using var connection = dbFactory.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();

        try
        {
            var tenantId = await ProvisionCoreAsync(
                connection, transaction, request, createdByUserId, cancellationToken);

            // Subscription state, first invoice, module choice and EntitlementsChanged outbox row
            // all commit in this same transaction. If the plan has no published version, nothing is
            // written and the operator gets a 422.
            await subscriptionRepository.InitialiseOnConnectionAsync(
                connection, transaction, tenantId, subscriptionSetup, actor, utcNow, cancellationToken);

            transaction.Commit();
            return tenantId;
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 2601 or 2627)
        {
            // Race: another request committed the same slug or email between our pre-checks and
            // the INSERT. Map the constraint name to the same codes the pre-checks use.
            transaction.Rollback();
            var code = ex.Message.Contains("UQ_Users_Email", StringComparison.OrdinalIgnoreCase)
                ? "admin_email_taken"
                : ex.Message.Contains("UQ_Tenants_Slug", StringComparison.OrdinalIgnoreCase)
                    ? "tenant_slug_taken"
                    : null;
            if (code is not null)
                throw new ConflictException(
                    code == "admin_email_taken"
                        ? "This email address is already in use."
                        : "Tenant slug already exists.",
                    code);
            throw; // some other unique constraint — let the global handler deal with it
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private async Task<int> ProvisionCoreAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ProvisionTenantCommand request,
        int? createdByUserId,
        CancellationToken cancellationToken)
    {
        var slug = request.Slug.Trim().ToLowerInvariant();
        // No modules chosen = exactly the plan's modules. No product is assumed.
        var moduleCodes = request.ModuleCodes is { Count: > 0 }
            ? TenantModuleCatalog.WithProductRules(request.ModuleCodes).ToList()
            : await PlanModuleCodesAsync(connection, transaction, request, cancellationToken);
        var legacyJson = TenantModuleCatalog.SerializeLegacyKeys(
            TenantModuleCatalog.LegacyKeysFromCodes(moduleCodes));

        var companyRecord = new TenantCompanyRecord
        {
            LegalName = request.LegalName,
            TradeLicenseNumber = request.TradeLicenseNumber,
            CompanyPhone = request.CompanyPhone,
            InternalNotes = request.InternalNotes
        }.Normalized();

        var tenantId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO Tenants (Name, Slug, Code, IsActive, TenantType, IndustryType, StorageModel, Status, DataRegion,
                CreatedByUserId, EnabledModulesJson, SubscriptionPlan, InternalNotes, CreatedAt)
            VALUES (@Name, @Slug, @Code, 1, @TenantType, @IndustryType, @StorageModel, @Status, @DataRegion,
                @CreatedBy, @ModulesJson, @PlanName, @InternalNotes, GETUTCDATE());
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            companyRecord.InternalNotes,
            Name = request.Name.Trim(),
            Slug = slug,
            Code = request.Code?.Trim(),
            request.TenantType,
            request.IndustryType,
            request.StorageModel,
            request.Status,
            request.DataRegion,
            CreatedBy = createdByUserId,
            ModulesJson = legacyJson,
            request.PlanName
        }, transaction: transaction, cancellationToken: cancellationToken));

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            var code = $"SK-{tenantId:D4}";
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE Tenants SET Code = @Code WHERE Id = @TenantId",
                new { TenantId = tenantId, Code = code },
                transaction: transaction,
                cancellationToken: cancellationToken));
        }

        // Legacy TenantSubscriptions row: filled from the resolved plan version so the row's
        // values match what the subscription engine will write over it in InitialiseOnConnectionAsync.
        var billingCycle = SubscriptionBillingCycle.Normalize(request.BillingCycle, SubscriptionBillingCycle.Default);
        var startDate = (request.SubscriptionStartDate ?? DateTime.UtcNow).Date;
        var endDate = request.SubscriptionEndDate?.Date ?? SubscriptionBillingCycle.PeriodEnd(startDate, billingCycle);
        var plan = SubscriptionPlanCatalog.Resolve(request.PlanName);
        var licensedDevices = request.MaxGpsDevices ?? plan.MaxGpsDevices ?? 1;
        var brandingCurrency = request.CurrencyCode ?? AppConstants.DefaultCurrency;
        var billingCurrency = SubscriptionPlanPricing.ResolveBillingCurrency(request.Country, brandingCurrency);
        var monthlyAmount = SubscriptionPlanPricing.ResolveMonthlyAmountInCurrency(
            request.PlanName, licensedDevices, billingCurrency);

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSubscriptions (TenantId, PlanName, SubscriptionCode, MaxUsers, MaxVehicles, MaxDrivers, MaxBranches, MaxGpsDevices,
                Status, SubscriptionStartDate, SubscriptionEndDate, NextBillingDate, BillingCycle, MonthlyAmount, CurrencyCode, AutoRenew)
            VALUES (@TenantId, @PlanName, @SubscriptionCode, @MaxUsers, @MaxVehicles, @MaxDrivers, @MaxBranches, @MaxGpsDevices,
                @Status, @StartDate, @EndDate, @StartDate, @BillingCycle, @MonthlyAmount, @CurrencyCode, 1);
            """, new
        {
            TenantId = tenantId,
            request.PlanName,
            plan.SubscriptionCode,
            request.MaxUsers,
            request.MaxVehicles,
            request.MaxDrivers,
            request.MaxBranches,
            MaxGpsDevices = licensedDevices,
            request.Status,
            StartDate = startDate,
            EndDate = endDate,
            BillingCycle = billingCycle,
            MonthlyAmount = monthlyAmount,
            CurrencyCode = billingCurrency
        }, transaction: transaction, cancellationToken: cancellationToken));

        foreach (var code in moduleCodes)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO TenantModules (TenantId, ModuleId)
                SELECT @TenantId, m.Id FROM Modules m WHERE m.ModuleCode = @Code;
                """, new { TenantId = tenantId, Code = code },
                transaction: transaction,
                cancellationToken: cancellationToken));
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantBranding (TenantId, Website, SupportEmail, Country, CurrencyCode, TimeZone)
            VALUES (@TenantId, @Website, @SupportEmail, @Country, @CurrencyCode, @TimeZone);
            """, new
        {
            TenantId = tenantId,
            request.Website,
            request.SupportEmail,
            request.Country,
            CurrencyCode = request.CurrencyCode ?? AppConstants.DefaultCurrency,
            request.TimeZone
        }, transaction: transaction, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSecuritySettings (TenantId, IsMfaRequired, PasswordExpiryDays, SessionTimeoutMinutes,
                IsGdprEnabled, IsAuditLoggingEnabled, IsVatEnabled)
            VALUES (@TenantId, @IsMfaRequired, @PasswordExpiryDays, @SessionTimeoutMinutes,
                @IsGdprEnabled, @IsAuditLoggingEnabled, @IsVatEnabled);
            """, new
        {
            TenantId = tenantId,
            request.IsMfaRequired,
            request.PasswordExpiryDays,
            request.SessionTimeoutMinutes,
            request.IsGdprEnabled,
            request.IsAuditLoggingEnabled,
            request.IsVatEnabled
        }, transaction: transaction, cancellationToken: cancellationToken));

        await SeedDefaultGeneralSettingsAsync(
            connection, transaction, tenantId, request, companyRecord.CompanyPhone, cancellationToken);

        // A billing address on its own used to be dropped: the row was written only for a contact, an email or a tax number.
        if (!string.IsNullOrWhiteSpace(request.BillingContactName)
            || !string.IsNullOrWhiteSpace(request.BillingEmail)
            || !string.IsNullOrWhiteSpace(request.BillingAddress)
            || !string.IsNullOrWhiteSpace(request.CompanyTRN)
            || companyRecord.LegalName is not null
            || companyRecord.TradeLicenseNumber is not null)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO TenantBilling (TenantId, BillingContactName, BillingEmail, BillingAddress, CompanyTRN,
                    LegalName, TradeLicenseNumber)
                VALUES (@TenantId, @BillingContactName, @BillingEmail, @BillingAddress, @CompanyTRN,
                    @LegalName, @TradeLicenseNumber);
                """, new
            {
                TenantId = tenantId,
                request.BillingContactName,
                request.BillingEmail,
                request.BillingAddress,
                request.CompanyTRN,
                companyRecord.LegalName,
                companyRecord.TradeLicenseNumber
            }, transaction: transaction, cancellationToken: cancellationToken));
        }

        if (!string.IsNullOrWhiteSpace(request.GpsProviderName))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO TenantGpsSettings (TenantId, ProviderName)
                VALUES (@TenantId, @ProviderName);
                """, new { TenantId = tenantId, ProviderName = request.GpsProviderName },
                transaction: transaction,
                cancellationToken: cancellationToken));
        }

        var hash = passwordHasher.Hash(request.AdminPassword);
        var adminUserId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO Users (TenantId, FullName, Email, PasswordHash, Phone, Role, IsActive, CreatedAt, IsDeleted)
            VALUES (@TenantId, @Name, @Email, @Hash, @Phone, @Role, 1, GETUTCDATE(), 0);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            Name = request.AdminFullName.Trim(),
            Email = request.AdminEmail.Trim(),
            Hash = hash,
            Phone = request.AdminMobile?.Trim() ?? string.Empty,
            Role = (int)UserRole.Admin
        }, transaction: transaction, cancellationToken: cancellationToken));

        await SeedRolesAsync(connection, transaction, tenantId, cancellationToken);
        await TenantRolePermissionSeeder.SeedSystemRolePermissionsForTenantAsync(
            connection, tenantId, cancellationToken, transaction);
        // Opt-in modules chosen at provisioning (TravelNexus, Rental) are outside the templates — grant them now,
        // in the same transaction, so the first admin can open the module straight away.
        await TenantRolePermissionSeeder.GrantModulePermissionsForTenantAsync(
            connection, tenantId, moduleCodes, cancellationToken, transaction);
        await AssignAdminRoleAsync(connection, transaction, tenantId, adminUserId, cancellationToken);

        if (request.GenerateOrganizationStructure)
            await LinkAdminToOrganizationAsync(
                connection, transaction, tenantId, adminUserId, request, cancellationToken);

        // Audit row: last statement before the subscription core so it rolls back with the company.
        var adminAccess = string.IsNullOrWhiteSpace(request.AdminPassword)
            ? "invitation" : "password";
        var (provOld, provNew) = TenantAuditPayloads.Provision(
            request.Name.Trim(), slug, request.Code?.Trim(), request.PlanName,
            moduleCodes.ToList(), request.Country, request.CurrencyCode ?? AppConstants.DefaultCurrency,
            request.TimeZone, request.AdminEmail.Trim(), adminAccess);

        await auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: TenantAuditEventKeys.Provision,
            EntityType: "Tenant",
            EntityId: tenantId,
            Action: "Create",
            OldValues: provOld,
            NewValues: provNew,
            Success: true,
            Message: "Company provisioned",
            TenantId: tenantId,
            TargetTenantId: tenantId,
            FailPolicy: AuditFailPolicy.FailClosed), connection, transaction, cancellationToken);

        return tenantId;
    }

    private static async Task<List<string>> PlanModuleCodesAsync(
        IDbConnection connection, IDbTransaction transaction, ProvisionTenantCommand request, CancellationToken ct)
    {
        var planCode = SubscriptionPlanCatalog.CodeOrAsGiven(
            string.IsNullOrWhiteSpace(request.PlanCode) ? request.PlanName : request.PlanCode);
        var codes = await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT DISTINCT m.ModuleCode
            FROM SubscriptionPlanVersionModules m
            INNER JOIN SubscriptionPlanVersions v ON v.Id = m.PlanVersionId
            WHERE v.PlanCode = @PlanCode AND v.Status = N'Published' AND m.IsAddOn = 0
            """, new { PlanCode = planCode }, transaction: transaction, cancellationToken: ct));
        return TenantModuleCatalog.WithProductRules(codes).ToList();
    }

    private static async Task SeedDefaultGeneralSettingsAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        int tenantId,
        ProvisionTenantCommand request,
        string? companyPhone,
        CancellationToken ct)
    {
        var defaults = new List<(string Key, string? Value)>
        {
            ("CompanyName", request.Name.Trim()),
            ("DefaultCurrency", request.CurrencyCode ?? AppConstants.DefaultCurrency),
            ("Timezone", request.TimeZone),
            ("Language", "en-PK"),
        };
        // The company's own phone number: its administrators see and change it under Settings → General.
        if (companyPhone is not null)
            defaults.Add((TenantCompanyRecord.PhoneSettingKey, companyPhone));

        foreach (var (key, value) in defaults)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO PlatformSettings (TenantId, Category, [Key], Value, DataType)
                VALUES (@TenantId, N'General', @Key, @Value, N'string');
                """, new { TenantId = tenantId, Key = key, Value = value },
                transaction: transaction,
                cancellationToken: ct));
        }
    }

    private static async Task SeedRolesAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, CancellationToken ct)
    {
        foreach (var (name, code) in DefaultRoles)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM Roles WHERE TenantId = @TenantId AND Code = @Code)
                INSERT INTO Roles (TenantId, Name, Code, IsSystem, IsActive, CreatedAt)
                VALUES (@TenantId, @Name, @Code, 1, 1, GETUTCDATE());
                """, new { TenantId = tenantId, Name = name, Code = code },
                transaction: transaction,
                cancellationToken: ct));
        }
    }

    private static async Task AssignAdminRoleAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, int adminUserId, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO UserRoles (UserId, RoleId)
            SELECT @UserId, r.Id
            FROM Roles r
            WHERE r.TenantId = @TenantId AND r.Code = 'TENANT_ADMIN'
              AND NOT EXISTS (SELECT 1 FROM UserRoles ur WHERE ur.UserId = @UserId AND ur.RoleId = r.Id);
            """, new { TenantId = tenantId, UserId = adminUserId },
            transaction: transaction,
            cancellationToken: ct));
    }

    private static async Task LinkAdminToOrganizationAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        int tenantId,
        int adminUserId,
        ProvisionTenantCommand request,
        CancellationToken ct)
    {
        var branchName = request.DefaultBranchName?.Trim() ?? "Main Operations Center";
        var headOffice = request.HeadOfficeName?.Trim() ?? "Head Office";

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO Branches (TenantId, BranchCode, Name, Address, City, Country, TimeZone, CurrencyCode, Status, IsGpsEnabled, IsActive, CreatedAt)
            VALUES (@TenantId, N'HQ-001', @Name, @HeadOffice, @City, @Country, @TimeZone, @Currency, 1, 1, 1, GETUTCDATE());
            """, new
        {
            TenantId = tenantId,
            Name = branchName,
            HeadOffice = headOffice,
            City = request.Country switch
            {
                "Pakistan" => "Karachi",
                "United Arab Emirates" => "Dubai",
                _ => null
            },
            request.Country,
            request.TimeZone,
            Currency = request.CurrencyCode ?? AppConstants.DefaultCurrency
        }, transaction: transaction, cancellationToken: ct));

        var departments = (request.DefaultDepartments ?? "Operations,Finance,Fleet,HR")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dept in departments)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM Departments WHERE TenantId = @TenantId AND Name = @Name)
                INSERT INTO Departments (TenantId, Name, IsActive, CreatedAt)
                VALUES (@TenantId, @Name, 1, GETUTCDATE());
                """, new { TenantId = tenantId, Name = dept },
                transaction: transaction,
                cancellationToken: ct));
        }

        var branchId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TOP 1 Id FROM Branches WHERE TenantId = @TenantId ORDER BY Id",
            new { TenantId = tenantId },
            transaction: transaction,
            cancellationToken: ct));

        var deptId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TOP 1 Id FROM Departments WHERE TenantId = @TenantId AND Name = N'Operations'",
            new { TenantId = tenantId },
            transaction: transaction,
            cancellationToken: ct));

        if (branchId.HasValue || deptId.HasValue)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE Users SET BranchId = COALESCE(@BranchId, BranchId), DepartmentId = COALESCE(@DeptId, DepartmentId)
                WHERE Id = @UserId
                """, new { UserId = adminUserId, BranchId = branchId, DeptId = deptId },
                transaction: transaction,
                cancellationToken: ct));
        }
    }
}
