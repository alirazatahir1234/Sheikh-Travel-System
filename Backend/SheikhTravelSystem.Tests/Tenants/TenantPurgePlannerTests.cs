using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Infrastructure.Services.Tenants;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>Permanent delete plan, built from a small fake schema.</summary>
public class TenantPurgePlannerTests
{
    private static PurgeTableInfo T(string name, bool tenantId = true, bool deleteTrigger = false) =>
        new("dbo", name, tenantId, deleteTrigger);

    private static PurgeForeignKey Fk(string child, string column, string parent, bool nullable = false, int columns = 1) =>
        new($"FK_{child}_{parent}_{column}", "dbo", child, column, nullable, "dbo", parent, "Id", columns);

    private static readonly PurgeTableInfo[] Tables =
    [
        T("Tenants", tenantId: false),
        T("Users"), T("Vehicles"), T("Trips"), T("GpsPositions"),
        T("UserRoles", tenantId: false),               // no TenantId; cannot exist without its user
        T("PlatformMenus", tenantId: false),           // global, optional link to a user
        T("TenantInvoices"),                           // kept: SheikhGo billing
        T("AuditEvents", deleteTrigger: true),         // kept: append-only
        T("CustomAppendOnly", deleteTrigger: true)     // kept: any table with a delete trigger
    ];

    private static readonly PurgeForeignKey[] Fks =
    [
        Fk("Users", "TenantId", "Tenants"),
        Fk("Vehicles", "TenantId", "Tenants"),
        Fk("Trips", "VehicleId", "Vehicles"),
        Fk("Trips", "DriverUserId", "Users", nullable: true),
        Fk("GpsPositions", "VehicleId", "Vehicles"),
        Fk("GpsPositions", "TripId", "Trips", nullable: true),
        Fk("UserRoles", "UserId", "Users"),
        Fk("PlatformMenus", "CreatedByUserId", "Users", nullable: true),
        Fk("TenantInvoices", "CreatedByUserId", "Users", nullable: true),
        Fk("Users", "ManagerUserId", "Users", nullable: true),
        Fk("AuditEvents", "TenantId", "Tenants")
    ];

    private static TenantPurgePlan Plan() => TenantPurgePlanner.Build(Tables, Fks);

    private static List<string> Order(TenantPurgePlan plan) => plan.DeleteOrder.Select(s => s.TableKey["dbo.".Length..]).ToList();

    [Fact]
    public void Kept_tables_are_never_deleted_from()
    {
        var order = Order(Plan());

        order.Should().NotContain(["Tenants", "TenantInvoices", "AuditEvents", "CustomAppendOnly", "PlatformMenus"]);
        Plan().KeptTenantTables.Should().Contain(["dbo.TenantInvoices", "dbo.AuditEvents", "dbo.CustomAppendOnly"]);
    }

    [Fact]
    public void Every_tenant_table_is_filtered_on_the_company_id_only()
    {
        foreach (var step in Plan().DeleteOrder.Where(s => s.TableKey != "dbo.UserRoles"))
            step.Where.Should().Be("[TenantId] = @TenantId");
    }

    [Fact]
    public void A_table_without_TenantId_goes_through_its_required_link()
    {
        var step = Plan().DeleteOrder.Single(s => s.TableKey == "dbo.UserRoles");

        step.Where.Should().Be("([UserId] IN (SELECT [Id] FROM [dbo].[Users] WHERE [TenantId] = @TenantId))");
    }

    [Fact]
    public void Children_are_deleted_before_the_rows_they_point_at()
    {
        var order = Order(Plan());

        order.IndexOf("GpsPositions").Should().BeLessThan(order.IndexOf("Trips"));
        order.IndexOf("GpsPositions").Should().BeLessThan(order.IndexOf("Vehicles"));
        order.IndexOf("Trips").Should().BeLessThan(order.IndexOf("Vehicles"));
        order.IndexOf("Trips").Should().BeLessThan(order.IndexOf("Users"));
        order.IndexOf("UserRoles").Should().BeLessThan(order.IndexOf("Users"));
    }

    [Fact]
    public void Optional_links_from_rows_that_stay_are_emptied()
    {
        var clears = Plan().Clears;

        clears.Should().Contain(c => c.TableKey == "dbo.TenantInvoices" && c.Column == "CreatedByUserId");
        clears.Should().Contain(c => c.TableKey == "dbo.PlatformMenus" && c.Column == "CreatedByUserId");
        // Optional links between rows that both go are not touched (no wasted updates on big tables)…
        clears.Should().NotContain(c => c.TableKey == "dbo.GpsPositions");
        // …except a link to the same table, which batches could otherwise trip over.
        clears.Should().Contain(c => c.TableKey == "dbo.Users" && c.Column == "ManagerUserId");
    }

    [Fact]
    public void Another_companys_rows_pointing_in_are_a_blocker_not_a_change()
    {
        var check = Plan().Checks.First(c => c.Message.StartsWith("rows in Trips"));

        check.CountSql.Should().Contain("([TenantId] IS NULL OR [TenantId] <> @TenantId)");
        Plan().Clears.Should().NotContain(c => c.TableKey == "dbo.Trips");
    }

    [Fact]
    public void A_required_link_from_a_kept_table_is_a_blocker()
    {
        var plan = TenantPurgePlanner.Build(Tables, [.. Fks, Fk("TenantInvoices", "VehicleId", "Vehicles")]);

        plan.Checks.Should().Contain(c => c.Message.Contains("TenantInvoices (kept)"));
    }

    [Fact]
    public void A_circle_of_required_links_is_reported_instead_of_guessed()
    {
        var plan = TenantPurgePlanner.Build(
            [T("A"), T("B")],
            [Fk("A", "BId", "B"), Fk("B", "AId", "A")]);

        plan.StructuralBlockers.Should().ContainSingle().Which.Should().Contain("A").And.Contain("B");
    }

    [Fact]
    public void A_circle_with_an_optional_link_is_broken_by_emptying_that_link()
    {
        var plan = TenantPurgePlanner.Build(
            [T("A"), T("B")],
            [Fk("A", "BId", "B", nullable: true), Fk("B", "AId", "A")]);

        plan.StructuralBlockers.Should().BeEmpty();
        plan.Clears.Should().ContainSingle(c => c.TableKey == "dbo.A" && c.Column == "BId");
        Order(plan).Should().Equal("B", "A");
    }

    [Fact]
    public void Names_are_bracket_quoted()
    {
        TenantPurgePlanner.Quote("dbo", "Odd]Name").Should().Be("[dbo].[Odd]]Name]");
    }

    // ---- protections ------------------------------------------------------------------------

    private static TenantDeletionProtectionFacts Facts(string? status = null, decimal amount = 0, int unpaid = 0) =>
        new(status, amount, unpaid, unpaid * 100m, "PKR");

    [Fact]
    public void The_platform_company_is_always_protected() =>
        TenantDeletionRules.WhyProtected(PlatformTenant.Id, Facts()).Should().NotBeNull();

    [Theory]
    [InlineData("Active")]
    [InlineData("PastDue")]
    [InlineData("Restricted")]
    [InlineData("Suspended")]
    public void A_running_paid_subscription_is_protected(string status) =>
        TenantDeletionRules.WhyProtected(7, Facts(status, amount: 5000)).Should().Contain("paid subscription");

    [Theory]
    [InlineData("Trial", 5000)]
    [InlineData("Cancelled", 5000)]
    [InlineData("Expired", 5000)]
    [InlineData("Active", 0)]
    [InlineData(null, 0)]
    public void Trial_ended_or_free_subscriptions_are_not_protected(string? status, int amount) =>
        TenantDeletionRules.WhyProtected(7, Facts(status, amount)).Should().BeNull();

    [Fact]
    public void Unpaid_invoices_are_protected() =>
        TenantDeletionRules.WhyProtected(7, Facts("Cancelled", 0, unpaid: 2)).Should().Contain("2 unpaid invoice");

    // ---- GPS ingestion ------------------------------------------------------------------------

    [Fact]
    public void Gps_positions_for_an_archived_company_are_rejected_even_from_Traccar()
    {
        var decision = GpsIngestScopePolicy.Decide(
            GpsIngestCaller.TrustedSystem, null, new GpsIngestFacts(7, true, true, true, true, TenantArchived: true));

        decision.Allowed.Should().BeFalse();
    }
}
