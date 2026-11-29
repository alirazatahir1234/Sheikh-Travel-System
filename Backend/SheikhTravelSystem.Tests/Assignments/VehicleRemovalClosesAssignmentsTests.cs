using System.Text.RegularExpressions;

namespace SheikhTravelSystem.Tests.Assignments;

/// <summary>
/// A deleted or retired vehicle left its Active assignment open (QA: ASN-001005 active on a vehicle the
/// lists no longer show, its driver counted as "on two vehicles"). Delete and retire now close them.
/// </summary>
public class VehicleRemovalClosesAssignmentsTests
{
    [Fact]
    public void Close_helper_completes_open_rows_of_one_vehicle_in_one_tenant_with_a_changelog_row()
    {
        var ops = Read("Sql", "DriverAssignmentOps.cs");
        var body = Method(ops, "CloseOpenAssignmentsForVehicleAsync");

        Assert.Contains("INSERT INTO FleetAssignmentChangelog", body);
        Assert.Contains("UPDATE AssignmentHistory SET Status = N'Completed', EndAt = GETUTCDATE()", body);
        Assert.Equal(2, Regex.Matches(body, @"TenantId = @TenantId AND VehicleId = @VehicleId AND IsDeleted = 0").Count);
        Assert.Equal(2, Regex.Matches(body, @"Status IN \(N'Active', N'Scheduled'\)").Count);
        Assert.Equal(2, Regex.Matches(body, @"transaction: transaction").Count);
    }

    [Theory]
    [InlineData("SoftDeleteAsync", "Vehicle deleted")]
    [InlineData("ChangeStatusAsync", "Vehicle retired")]
    [InlineData("ToggleStatusAsync", "Vehicle retired")]
    public void Vehicle_removal_paths_close_open_assignments_in_their_transaction(string method, string reason)
    {
        var body = Regex.Replace(Method(Read("VehicleRepository.cs"), method), @"\s+", " ");

        Assert.Contains($"CloseOpenAssignmentsForVehicleAsync( connection, tenantId, id, \"{reason}\", transaction, cancellationToken)", body);
        Assert.Contains("transaction.Commit()", body);
    }

    private static string Method(string source, string name)
    {
        var start = source.IndexOf($" {name}(", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{name} not found");
        var next = source.IndexOf("\n    public ", start + 1, StringComparison.Ordinal);
        return next < 0 ? source[start..] : source[start..next];
    }

    private static string Read(params string[] parts)
    {
        var path = Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", "..",
            "SheikhTravelSystem.Infrastructure", "Persistence", "Repositories" }.Concat(parts).ToArray());
        return File.ReadAllText(Path.GetFullPath(path));
    }
}
