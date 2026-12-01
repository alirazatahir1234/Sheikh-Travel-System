using System.Text.RegularExpressions;
using FluentAssertions;

namespace SheikhTravelSystem.Tests.Security;

/// <summary>
/// SG-25 maintenance v2: the workflow repository and its shared SQL resolve the tenant from ITenantContext
/// and filter every tenant-owned table on it. Source-level checks in the style of TenantScopingBatch*Tests.
/// </summary>
public class MaintenanceWorkflowTenantScopingTests
{
    private static readonly string[] TenantTables =
    [
        "Vehicles", "WorkOrders", "WorkOrderItems", "MaintenanceRequests", "MaintenanceAlerts", "Inspections",
        "VehicleMaintenanceSchedules", "MaintenancePrograms", "MaintenanceProgramTasks", "FuelLogs", "Drivers",
        "Workshops", "Branches", "AssignmentHistory", "PartUsage", "PlatformSettings", "TenantBranding"
    ];

    [Fact]
    public void Workflow_repository_takes_tenant_from_context_only()
    {
        var src = Read("MaintenanceWorkflowRepository.cs");
        Regex.Matches(src, @"tenantContext\.GetRequiredTenantId\(\)").Count.Should().BeGreaterThanOrEqualTo(12,
            "every public method resolves the tenant itself");
        src.Should().NotContain("body.TenantId").And.NotContain("request.TenantId");
    }

    [Fact]
    public void Workflow_dtos_never_carry_a_tenant_id()
    {
        Read("MaintenanceWorkflowDtos.cs").Should().NotContain("TenantId");
        Read("MaintenanceController.Workflow.cs").Should().NotContain("tenantId", because: "no route or query parameter may choose the tenant");
    }

    [Theory]
    [InlineData("MaintenanceWorkflowRepository.cs")]
    [InlineData("WorkOrderGateSql.cs")]
    public void Every_tenant_table_reference_is_filtered(string file)
    {
        var src = Read(file);
        foreach (var block in SqlBlocks(src))
        {
            foreach (var table in TenantTables)
            {
                foreach (Match m in Regex.Matches(block, $@"\b(?:FROM|JOIN)\s+(?:dbo\.)?{table}\s+(\w+)"))
                {
                    var alias = m.Groups[1].Value;
                    var unaliased = alias is "WHERE" or "ON" or "SET";
                    var scoped = (unaliased ? block.Contains("TenantId = @TenantId") : block.Contains($"{alias}.TenantId = @TenantId"))
                                 // Maintenance/legacy rows reach the tenant through an inner join on a filtered vehicle.
                                 || (table == "Vehicles" && block.Contains("v.TenantId = @TenantId"));
                    scoped.Should().BeTrue($"{file}: '{table} {alias}' in a SQL block must be filtered on TenantId:\n{block}");
                }
            }
        }
    }

    [Fact]
    public void Inserts_write_the_tenant_id()
    {
        var src = Read("MaintenanceWorkflowRepository.cs");
        foreach (Match m in Regex.Matches(src, @"INSERT INTO (\w+)\s*\(([^)]*)\)"))
            m.Groups[2].Value.Should().Contain("TenantId", $"INSERT INTO {m.Groups[1].Value} must write TenantId");
    }

    [Fact]
    public void Updates_are_scoped_to_the_tenant()
    {
        foreach (var file in new[] { "MaintenanceWorkflowRepository.cs", "WorkOrderGateSql.cs" })
        {
            foreach (var block in SqlBlocks(Read(file)).Where(b => b.TrimStart().StartsWith("UPDATE", StringComparison.Ordinal)))
                block.Should().Contain("TenantId = @TenantId", $"{file}: every UPDATE is tenant-scoped:\n{block}");
        }
    }

    private static IEnumerable<string> SqlBlocks(string src) =>
        Regex.Matches(src, "\"\"\"(.*?)\"\"\"", RegexOptions.Singleline).Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(src, "\"(UPDATE [^\"]+|SELECT [^\"]+)\"").Select(m => m.Groups[1].Value));

    private static string Read(string fileName)
    {
        var root = FindBackendRoot();
        var path = Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        return File.ReadAllText(path);
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(backend)) return backend;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Backend folder not found from test output directory.");
    }
}
