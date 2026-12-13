namespace SheikhTravelSystem.Tests.Assignments;

/// <summary>
/// Guards the fix for "Create assignment shows in the grid but the vehicle says no driver assigned":
/// every current-driver lookup reads stored Active rows only, so a created row must become Active,
/// approval must activate a row whose start has passed, and Scheduled rows must flip to Active on time.
/// </summary>
public class AssignmentActivationRegressionTests
{
    [Fact]
    public void CreateAsync_DerivesStatusFromApprovalFlag_NotAssignmentType()
    {
        var repo = ReadBackendFile("SheikhTravelSystem.Infrastructure", "Persistence", "Repositories", "AssignmentRepository.cs");
        Assert.Contains("AssignmentValidation.ResolveInitialStatus(startAt, body.RequiresApproval)", repo);
        Assert.DoesNotContain("ResolveInitialStatus(startAt, body.AssignmentType", repo);
    }

    [Fact]
    public void ApproveAsync_ActivatesWhenStartHasPassed()
    {
        var repo = ReadBackendFile("SheikhTravelSystem.Infrastructure", "Persistence", "Repositories", "AssignmentRepository.cs");
        Assert.Contains("AssignmentValidation.ResolveApprovedStatus(", repo);
        Assert.DoesNotContain("var newStatus = \"Scheduled\";", repo);
    }

    [Fact]
    public void ActivateDueScheduledAssignments_OnlyTouchesScheduledRowsWhoseStartArrived()
    {
        var ops = ReadBackendFile("SheikhTravelSystem.Infrastructure", "Persistence", "Repositories", "Sql", "DriverAssignmentOps.cs");
        var start = ops.IndexOf("ActivateDueScheduledAssignmentsAsync", StringComparison.Ordinal);
        Assert.True(start > 0, "activation op missing");
        var body = ops[start..ops.IndexOf("EnsureVehicleAvailableForDriverAsync", start, StringComparison.Ordinal)];

        Assert.Contains("UPDATE AssignmentHistory SET Status = N'Active'", body);
        Assert.Contains("Status = N'Scheduled' AND StartAt <= GETUTCDATE()", body);
        Assert.Contains("INSERT INTO FleetAssignmentChangelog", body);
        Assert.Contains("N'Activated'", body);
        Assert.DoesNotContain("PendingApproval", body);
    }

    [Fact]
    public void ActivationHostedService_IsRegistered_AndRunsEveryMinute()
    {
        var di = ReadBackendFile("SheikhTravelSystem.Infrastructure", "DependencyInjection.cs");
        Assert.Contains("services.AddHostedService<AssignmentActivationHostedService>();", di);
        Assert.Equal(TimeSpan.FromMinutes(1), Infrastructure.Services.AssignmentActivationHostedService.Interval);
    }

    private static string ReadBackendFile(params string[] parts)
    {
        var path = Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", ".." }.Concat(parts).ToArray());
        return File.ReadAllText(Path.GetFullPath(path));
    }
}
