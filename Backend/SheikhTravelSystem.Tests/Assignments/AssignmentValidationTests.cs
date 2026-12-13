using SheikhTravelSystem.Application.Features.Assignments;

namespace SheikhTravelSystem.Tests.Assignments;

public class AssignmentValidationTests
{
    [Fact]
    public void ResolveInitialStatus_FutureStart_IsScheduled()
    {
        var future = DateTime.UtcNow.AddDays(2);
        Assert.Equal("Scheduled", AssignmentValidation.ResolveInitialStatus(future, requiresApproval: false));
    }

    [Fact]
    public void ResolveInitialStatus_PastStart_IsActive()
    {
        // The ERP "Create assignment" button must yield a stored Active row: vehicle detail, the driver
        // roster and the driver app only read stored Active assignments.
        var past = DateTime.UtcNow.AddHours(-1);
        Assert.Equal("Active", AssignmentValidation.ResolveInitialStatus(past, requiresApproval: false));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(48)]
    public void ResolveInitialStatus_RequiresApproval_IsPendingRegardlessOfStart(int hoursFromNow)
    {
        var start = DateTime.UtcNow.AddHours(hoursFromNow);
        Assert.Equal("PendingApproval", AssignmentValidation.ResolveInitialStatus(start, requiresApproval: true));
    }

    [Fact]
    public void ResolveApprovedStatus_PastStart_IsActive_FutureStart_IsScheduled()
    {
        Assert.Equal("Active", AssignmentValidation.ResolveApprovedStatus(DateTime.UtcNow.AddMinutes(-5)));
        Assert.Equal("Scheduled", AssignmentValidation.ResolveApprovedStatus(DateTime.UtcNow.AddMinutes(5)));
    }

    [Theory]
    [InlineData("Active", true)]
    [InlineData("Scheduled", true)]
    [InlineData("PendingApproval", true)]
    [InlineData("Completed", false)]
    [InlineData("Cancelled", false)]
    public void IsOpenStatus_MatchesExpected(string status, bool open)
    {
        Assert.Equal(open, AssignmentValidation.IsOpenStatus(status));
    }
}
