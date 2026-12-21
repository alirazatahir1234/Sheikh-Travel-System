using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.Tenants;

namespace SheikhTravelSystem.Tests;

public class TenantPurgePlannerTests
{
    private static PurgeTableInfo T(string name, bool hasTenantId = true, bool hasTrigger = false) =>
        new("dbo", name, hasTenantId, hasTrigger);

    private static PurgeForeignKey FK(string child, string childCol, string parent, string parentCol = "Id",
        bool nullable = false, int cols = 1) =>
        new("FK_" + child + "_" + parent, "dbo", child, childCol, nullable, "dbo", parent, parentCol, cols);

    [Fact]
    public void Empty_schema_produces_empty_plan()
    {
        var plan = TenantPurgePlanner.Build([], []);
        plan.DeleteOrder.Should().BeEmpty();
        plan.Clears.Should().BeEmpty();
        plan.Checks.Should().BeEmpty();
        plan.StructuralBlockers.Should().BeEmpty();
    }

    [Fact]
    public void Single_tenant_table_produces_one_delete_step()
    {
        var plan = TenantPurgePlanner.Build([T("Vehicles")], []);
        plan.DeleteOrder.Should().ContainSingle(s => s.TableKey == "dbo.Vehicles");
        plan.DeleteOrder[0].Where.Should().Contain("TenantId");
    }

    [Fact]
    public void Kept_tables_are_excluded_from_delete_order()
    {
        var tables = new[] { T("Vehicles"), T("AuditEvents"), T("Tenants"), T("TenantSubscriptions") };
        var plan = TenantPurgePlanner.Build(tables, []);
        plan.DeleteOrder.Select(s => s.TableKey).Should().NotContain("dbo.AuditEvents");
        plan.DeleteOrder.Select(s => s.TableKey).Should().NotContain("dbo.Tenants");
        plan.DeleteOrder.Select(s => s.TableKey).Should().NotContain("dbo.TenantSubscriptions");
    }

    [Fact]
    public void Tables_with_delete_triggers_are_excluded()
    {
        var tables = new[] { T("Vehicles"), T("SpecialTable", hasTrigger: true) };
        var plan = TenantPurgePlanner.Build(tables, []);
        plan.DeleteOrder.Select(s => s.TableKey).Should().NotContain("dbo.SpecialTable");
    }

    [Fact]
    public void KeptTenantTables_lists_kept_tables_that_have_TenantId()
    {
        var tables = new[] { T("Vehicles"), T("AuditEvents") };
        var plan = TenantPurgePlanner.Build(tables, []);
        plan.KeptTenantTables.Should().Contain("dbo.AuditEvents");
    }

    [Fact]
    public void Children_deleted_before_parents()
    {
        var tables = new[] { T("Drivers"), T("DriverDocuments") };
        var fks = new[] { FK("DriverDocuments", "DriverId", "Drivers") };
        var plan = TenantPurgePlanner.Build(tables, fks);

        var order = plan.DeleteOrder.Select(s => s.TableKey).ToList();
        order.Should().Contain("dbo.DriverDocuments");
        order.Should().Contain("dbo.Drivers");
        order.IndexOf("dbo.DriverDocuments").Should().BeLessThan(order.IndexOf("dbo.Drivers"));
    }

    [Fact]
    public void Nullable_link_in_cycle_generates_clear_step()
    {
        var tables = new[] { T("A"), T("B") };
        var fks = new[]
        {
            FK("B", "AId", "A"),
            FK("A", "BId", "B", nullable: true)
        };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.Clears.Should().Contain(c => c.Column == "BId");
        plan.StructuralBlockers.Should().BeEmpty();
    }

    [Fact]
    public void Required_cycle_produces_structural_blocker()
    {
        var tables = new[] { T("X"), T("Y") };
        var fks = new[]
        {
            FK("X", "YId", "Y"),
            FK("Y", "XId", "X")
        };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.StructuralBlockers.Should().ContainSingle();
    }

    [Fact]
    public void Multi_column_fk_to_non_doomed_table_produces_structural_blocker()
    {
        var tables = new[] { T("Orders"), T("AuditEvents") };
        var fks = new[] { FK("AuditEvents", "EntityId", "Orders", cols: 2) };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.StructuralBlockers.Should().ContainSingle(s => s.Contains("multi-column"));
    }

    [Fact]
    public void Nullable_link_from_kept_table_to_doomed_table_generates_clear()
    {
        var tables = new[] { T("Drivers"), T("Trucks", hasTenantId: false) };
        var fks = new[] { FK("Trucks", "DriverId", "Drivers", nullable: true) };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.Clears.Should().Contain(c => c.Column == "DriverId");
    }

    [Fact]
    public void Required_link_from_kept_to_doomed_generates_blocker_check()
    {
        var tables = new[] { T("Drivers"), T("AuditRefs", hasTenantId: false, hasTrigger: true) };
        var fks = new[] { FK("AuditRefs", "DriverId", "Drivers") };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.Checks.Should().Contain(c => c.Message.Contains("AuditRefs"));
    }

    [Fact]
    public void Derived_table_without_TenantId_joins_through_FK()
    {
        var tables = new[] { T("Vehicles"), T("VehicleTags", hasTenantId: false) };
        var fks = new[] { FK("VehicleTags", "VehicleId", "Vehicles") };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.DeleteOrder.Select(s => s.TableKey).Should().Contain("dbo.VehicleTags");
    }

    [Fact]
    public void Cross_tenant_blocker_check_for_shared_FK_target()
    {
        var tables = new[] { T("Users"), T("Documents") };
        var fks = new[] { FK("Documents", "CreatedByUserId", "Users") };
        var plan = TenantPurgePlanner.Build(tables, fks);
        plan.Checks.Should().Contain(c => c.Message.Contains("another company"));
    }
}
