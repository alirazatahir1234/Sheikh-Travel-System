using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions.LiveSql;

/// <summary>
/// Runs the real data migration on the throwaway database against a company shaped like the
/// design's example: an "Expired" label, a deactivated tenant, three paid monthly invoices, one
/// unpaid invoice eleven days past due, a module outside its plan and a hand-set user limit.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class SubscriptionMigrationLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly DateOnly Today = SubscriptionClock.Today(DateTimeOffset.UtcNow, null);

    private static DateTime Utc(DateOnly date) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private sealed class InvoiceRow
    {
        public string InvoiceNumber { get; set; } = string.Empty;
        public string LegacyNumber { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public decimal AmountPaid { get; set; }
        public DateTime DueOn { get; set; }
    }

    private sealed class OverrideRow
    {
        public string Kind { get; set; } = string.Empty;
        public string Key { get; set; } = string.Empty;
        public int? Value { get; set; }
        public DateTime? ExpiresOn { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    private async Task<int> SeedLegacyCompanyAsync(SqlConnection db, string slug)
    {
        var tenantId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Tenants (Name, Slug, IsActive, EnabledModulesJson, SubscriptionPlan, CreatedAt)
            OUTPUT INSERTED.Id VALUES (@Name, @Slug, 0, N'[]', N'Enterprise', GETUTCDATE());
            """, new { Name = $"Legacy {slug}", Slug = slug });

        await db.ExecuteAsync("""
            INSERT INTO TenantSubscriptions (
                TenantId, PlanName, SubscriptionCode, Status, BillingCycle, AutoRenew, MonthlyAmount, CurrencyCode,
                SubscriptionStartDate, SubscriptionEndDate, PaidThroughUtc, MaxUsers, MaxGpsDevices, FeaturesLocked)
            VALUES (@TenantId, N'Enterprise', N'ENTERPRISE', N'Expired', N'Yearly', 1, 2380000, N'PKR',
                    @Start, @End, @PaidThrough, 50, 500, 1);
            """, new
        {
            TenantId = tenantId,
            Start = Utc(Today.AddDays(-172)),
            End = Utc(Today.AddDays(365)),
            PaidThrough = Utc(Today.AddDays(-111))
        });

        // Three paid monthly invoices from before periods were recorded.
        for (var i = 0; i < 3; i++)
        {
            var issued = Utc(Today.AddDays(-233 + i * 30));
            var invoiceId = await db.ExecuteScalarAsync<int>("""
                INSERT INTO TenantInvoices (TenantId, InvoiceNumber, PlanName, Amount, CurrencyCode, Status, IssuedDate, DueDate, PaidDate)
                OUTPUT INSERTED.Id
                VALUES (@TenantId, @Number, N'Enterprise', 25000, N'PKR', N'Paid', @Issued, DATEADD(day, 14, @Issued), DATEADD(day, 3, @Issued));
                """, new { TenantId = tenantId, Number = $"INV-{tenantId:D4}-L{i}", Issued = issued });
            await db.ExecuteAsync("""
                INSERT INTO TenantBillingHistory (TenantId, InvoiceId, Amount, CurrencyCode, PaymentMethod, Status, Reference, PaidAt)
                VALUES (@TenantId, @InvoiceId, 25000, N'PKR', N'Bank Transfer', N'Completed', @Ref, DATEADD(day, 3, @Issued));
                """, new { TenantId = tenantId, InvoiceId = invoiceId, Ref = $"PAY-{invoiceId:D6}", Issued = issued });
        }

        // The open invoice: issued 25 days ago, due 11 days ago, for the month that started 19 days ago.
        var periodStart = Today.AddDays(-19);
        await db.ExecuteAsync("""
            INSERT INTO TenantInvoices (
                TenantId, InvoiceNumber, PlanName, Amount, CurrencyCode, Status, IssuedDate, DueDate,
                BillingPeriodStart, BillingPeriodEnd)
            VALUES (@TenantId, @Number, N'Enterprise', 165000, N'PKR', N'Overdue', @Issued, @Due, @PeriodStart, @PeriodEnd);
            """, new
        {
            TenantId = tenantId,
            Number = $"SUB-{tenantId:D4}-LEGACY",
            Issued = Utc(Today.AddDays(-25)).AddHours(5),
            Due = Utc(Today.AddDays(-11)).AddHours(5),
            PeriodStart = Utc(periodStart),
            PeriodEnd = Utc(periodStart.AddMonths(1))
        });

        // What the old job wrote when it switched the company off.
        await db.ExecuteAsync("""
            INSERT INTO TenantBillingHistory (TenantId, InvoiceId, Amount, CurrencyCode, PaymentMethod, Status, Reference, PaidAt)
            VALUES (@TenantId, NULL, 0, N'USD', N'System', N'SubscriptionExpired', N'EXPIRED-LEGACY', GETUTCDATE());
            """, new { TenantId = tenantId });

        // Modules: everything in the plan except CRM (switched off), plus TravelNexus (outside the plan).
        var enterprise = SubscriptionPlanVersionSeed.All.Single(e => e.PlanCode == "ENTERPRISE" && e.Version == 2);
        var installed = enterprise.Modules.Where(m => m != "CRM").Append(TenantModuleCatalog.TravelAgencyModuleCode);
        await db.ExecuteAsync("""
            INSERT INTO TenantModules (TenantId, ModuleId)
            SELECT @TenantId, m.Id FROM Modules m WHERE m.ModuleCode IN @Codes;
            """, new { TenantId = tenantId, Codes = installed.ToArray() });

        for (var i = 0; i < 2; i++)
        {
            await db.ExecuteAsync("""
                INSERT INTO GpsDevices (UniqueId, Name, TenantId, IsDeleted) VALUES (@UniqueId, @Name, @TenantId, 0);
                """, new { UniqueId = $"86{tenantId:D6}{i:D7}", Name = $"Tracker {i}", TenantId = tenantId });
        }

        return tenantId;
    }

    private Task MigrateAsync() => SubscriptionManagementMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);

    [TravelLiveSqlFact]
    public async Task An_existing_company_is_mapped_to_the_new_model()
    {
        using var db = fixture.OpenDb();
        var tenantId = await SeedLegacyCompanyAsync(db, $"sub-mig-{Guid.NewGuid():N}"[..20]);

        await MigrateAsync();

        var enterpriseV2 = await db.ExecuteScalarAsync<int>(
            "SELECT Id FROM SubscriptionPlanVersions WHERE PlanCode = N'ENTERPRISE' AND Version = 2");

        var sub = await db.QuerySingleAsync("""
            SELECT Status, PlanVersionId, BillingCycle, UnitPrice, MinUnits, LicensedUnits, MonthlyAmount,
                   CurrentPeriodStart, CurrentPeriodEnd, PaidThrough, IsManualHold, CancelAtPeriodEnd,
                   CAST(FeaturesLocked AS INT) AS FeaturesLocked, TimeZoneId
            FROM TenantSubscriptions WHERE TenantId = @TenantId
            """, new { TenantId = tenantId });

        ((string)sub.Status).Should().Be("Restricted", "the unpaid invoice is 11 days past due: grace of 7 is over");
        ((int)sub.PlanVersionId).Should().Be(enterpriseV2);
        ((string)sub.BillingCycle).Should().Be("Monthly", "the invoiced period is one month, whatever the old label said");
        ((decimal)sub.UnitPrice).Should().Be(5500m);
        ((int)sub.MinUnits).Should().Be(30);
        ((int)sub.LicensedUnits).Should().Be(30);
        ((decimal)sub.MonthlyAmount).Should().Be(165000m);
        DateOnly.FromDateTime((DateTime)sub.CurrentPeriodStart).Should().Be(Today.AddDays(-19));
        DateOnly.FromDateTime((DateTime)sub.CurrentPeriodEnd).Should().Be(Today.AddDays(-19).AddMonths(1).AddDays(-1));
        DateOnly.FromDateTime((DateTime)sub.PaidThrough).Should().Be(Today.AddDays(-20));
        ((bool)sub.IsManualHold).Should().BeFalse();
        ((int)sub.FeaturesLocked).Should().Be(0);
        ((string)sub.TimeZoneId).Should().Be("Asia/Karachi");

        var tenantActive = await db.ExecuteScalarAsync<bool>("SELECT IsActive FROM Tenants WHERE Id = @TenantId", new { TenantId = tenantId });
        tenantActive.Should().BeTrue("the status decides access now; the owner must be able to reach billing");

        var invoices = (await db.QueryAsync<InvoiceRow>("""
            SELECT InvoiceNumber, LegacyNumber, Status, AmountPaid, DueOn
            FROM TenantInvoices WHERE TenantId = @TenantId ORDER BY IssuedDate
            """, new { TenantId = tenantId })).ToList();
        invoices.Should().HaveCount(4);
        invoices.Should().OnlyContain(i => i.InvoiceNumber.StartsWith("INV-") && i.InvoiceNumber.Length == 15);
        invoices.Should().OnlyContain(i => i.LegacyNumber.Contains(tenantId.ToString("D4")));
        invoices.Take(3).Should().OnlyContain(i => i.Status == "Paid" && i.AmountPaid == 25000m);
        invoices[3].Status.Should().Be("Open");
        invoices[3].AmountPaid.Should().Be(0m);
        DateOnly.FromDateTime(invoices[3].DueOn).Should().Be(Today.AddDays(-11));

        var payments = (await db.QueryAsync<string>(
            "SELECT Kind FROM TenantBillingHistory WHERE TenantId = @TenantId ORDER BY Id", new { TenantId = tenantId })).ToList();
        payments.Should().Equal("Payment", "Payment", "Payment", "LegacyEvent");

        var events = (await db.QueryAsync<string>(
            "SELECT EventType FROM SubscriptionEvents WHERE TenantId = @TenantId ORDER BY Id", new { TenantId = tenantId })).ToList();
        events.Should().Contain("Migrated").And.Contain("LegacyExpired");

        var overrides = (await db.QueryAsync<OverrideRow>("""
            SELECT Kind, [Key], Value, ExpiresOn, Status, Reason FROM SubscriptionOverrides WHERE TenantId = @TenantId
            """, new { TenantId = tenantId })).ToList();
        var added = overrides.Single(o => o.Kind == "AddModule");
        added.Key.Should().Be(TenantModuleCatalog.TravelAgencyModuleCode);
        added.Reason.Should().Be(SubscriptionManagementMigration.MigratedOverrideReason);
        added.ExpiresOn.Should().NotBeNull("a module outside the plan must end on a date");
        overrides.Single(o => o.Kind == "RemoveModule").Key.Should().Be("CRM");
        var limit = overrides.Single(o => o.Kind == "Limit");
        limit.Key.Should().Be(EntitlementResolver.LimitUsers);
        limit.Value.Should().Be(50);
        overrides.Should().OnlyContain(o => o.Status == "Active");

        var licences = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM DeviceLicences WHERE TenantId = @TenantId AND Status = N'Active'", new { TenantId = tenantId });
        licences.Should().Be(2);

        var review = await db.QuerySingleAsync(
            "SELECT OldStatus, NewStatus, RecurringAmount, SuspendsOn FROM SubscriptionMigrationReview WHERE TenantId = @TenantId",
            new { TenantId = tenantId });
        ((string)review.OldStatus).Should().Be("Expired");
        ((string)review.NewStatus).Should().Be("Restricted");
        ((decimal)review.RecurringAmount).Should().Be(165000m);
        DateOnly.FromDateTime((DateTime)review.SuspendsOn).Should().Be(Today.AddDays(4));
    }

    [TravelLiveSqlFact]
    public async Task Running_the_migration_again_changes_nothing()
    {
        using var db = fixture.OpenDb();
        var tenantId = await SeedLegacyCompanyAsync(db, $"sub-idem-{Guid.NewGuid():N}"[..20]);
        await MigrateAsync();

        async Task<(string Numbers, int Overrides, int Events, int Licences, int Versions)> SnapshotAsync()
        {
            var numbers = string.Join("|", await db.QueryAsync<string>(
                "SELECT InvoiceNumber FROM TenantInvoices WHERE TenantId = @TenantId ORDER BY Id", new { TenantId = tenantId }));
            return (
                numbers,
                await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM SubscriptionOverrides WHERE TenantId = @TenantId", new { TenantId = tenantId }),
                await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM SubscriptionEvents WHERE TenantId = @TenantId", new { TenantId = tenantId }),
                await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM DeviceLicences WHERE TenantId = @TenantId", new { TenantId = tenantId }),
                await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM SubscriptionPlanVersions"));
        }

        var before = await SnapshotAsync();
        await MigrateAsync();
        var after = await SnapshotAsync();

        after.Should().Be(before);
    }

    [TravelLiveSqlFact]
    public async Task Plan_versions_permissions_and_platform_roles_are_seeded()
    {
        using var db = fixture.OpenDb();

        var versions = (await db.QueryAsync<(string PlanCode, int Version, string Status, string CurrencyCode, decimal UnitPriceMonthly, int MinUnits)>(
            "SELECT PlanCode, Version, Status, CurrencyCode, UnitPriceMonthly, MinUnits FROM SubscriptionPlanVersions WHERE PlanCode IN (N'STARTER', N'PRO', N'ENTERPRISE') ORDER BY PlanCode, Version")).ToList();
        versions.Should().HaveCount(6);
        versions.Should().Contain(("ENTERPRISE", 2, "Published", "PKR", 5500m, 30));
        versions.Should().Contain(("STARTER", 1, "Archived", "USD", 6m, 1));

        var proModules = (await db.QueryAsync<(string ModuleCode, bool IsAddOn)>("""
            SELECT m.ModuleCode, m.IsAddOn
            FROM SubscriptionPlanVersionModules m
            INNER JOIN SubscriptionPlanVersions v ON v.Id = m.PlanVersionId
            WHERE v.PlanCode = N'PRO' AND v.Version = 2
            """)).ToList();
        proModules.Should().Contain(("RENTAL", false)).And.Contain(("FINANCE", true));

        var codes = (await db.QueryAsync<string>(
            "SELECT PermissionCode FROM Permissions WHERE PermissionCode LIKE N'Platform.Subscriptions.%' OR PermissionCode LIKE N'Tenant.Billing.%'")).ToList();
        codes.Should().Contain([SubscriptionPermissions.View, SubscriptionPermissions.Terminate, SubscriptionPermissions.TenantBillingView]);

        var financeCodes = (await db.QueryAsync<string>("""
            SELECT p.PermissionCode
            FROM Roles r
            INNER JOIN RolePermissions rp ON rp.RoleId = r.Id
            INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE r.TenantId = @PlatformTenant AND r.Code = @Role
            """, new { PlatformTenant = PlatformTenant.Id, Role = SubscriptionPermissions.RolePlatformFinance })).ToList();
        financeCodes.Should().BeEquivalentTo(SubscriptionPermissions.PlatformFinance);
        financeCodes.Should().NotContain(SubscriptionPermissions.Suspend, "finance records money; it does not suspend");
    }

    [TravelLiveSqlFact]
    public async Task The_platform_menu_says_Subscriptions_and_Plan_catalog_and_both_need_the_view_permission()
    {
        using var db = fixture.OpenDb();

        var menus = (await db.QueryAsync<MenuRow>(
            "SELECT Name, Route, PermissionCode, IsActive FROM PlatformMenus WHERE Route LIKE N'/platform/subscription%' OR Route = N'/platform/plans'"))
            .ToList();

        menus.Should().NotContain(m => m.Route == "/platform/subscription-management", "the old Plans entry was renamed, not kept beside the new one");
        menus.Should().ContainSingle(m => m.Route == "/platform/subscriptions")
            .Which.Should().Match<MenuRow>(m => m.Name == "Subscriptions" && m.PermissionCode == SubscriptionPermissions.View && m.IsActive);
        menus.Should().ContainSingle(m => m.Route == "/platform/plans")
            .Which.Should().Match<MenuRow>(m => m.Name == "Plan catalog" && m.PermissionCode == SubscriptionPermissions.View && m.IsActive);
    }

    private sealed class MenuRow
    {
        public string Name { get; set; } = string.Empty;
        public string? Route { get; set; }
        public string? PermissionCode { get; set; }
        public bool IsActive { get; set; }
    }

    [TravelLiveSqlFact]
    public async Task The_event_log_cannot_be_rewritten()
    {
        using var db = fixture.OpenDb();
        var tenantId = await SeedLegacyCompanyAsync(db, $"sub-log-{Guid.NewGuid():N}"[..20]);
        await MigrateAsync();

        var update = () => db.ExecuteAsync(
            "UPDATE SubscriptionEvents SET Summary = N'changed' WHERE TenantId = @TenantId", new { TenantId = tenantId });
        var delete = () => db.ExecuteAsync(
            "DELETE FROM SubscriptionEvents WHERE TenantId = @TenantId", new { TenantId = tenantId });

        (await update.Should().ThrowAsync<SqlException>()).WithMessage("*append-only*");
        (await delete.Should().ThrowAsync<SqlException>()).WithMessage("*append-only*");
    }
}
