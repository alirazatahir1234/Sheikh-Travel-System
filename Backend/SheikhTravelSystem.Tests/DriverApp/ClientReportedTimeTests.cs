using FluentAssertions;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;

namespace SheikhTravelSystem.Tests.DriverApp;

public class ClientReportedTimeTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Null_ReturnsNull()
        => ClientReportedTime.Resolve(null, Now, ClientReportedTime.MaxGpsFixAge).Should().BeNull();

    [Fact]
    public void OfflineFixFromThirtyMinutesAgo_IsKept()
    {
        var fix = Now.AddMinutes(-30);
        ClientReportedTime.Resolve(fix, Now, ClientReportedTime.MaxGpsFixAge).Should().Be(fix);
    }

    [Fact]
    public void OlderThanMaxAge_FallsBackToNull()
        => ClientReportedTime.Resolve(Now.AddHours(-25), Now, ClientReportedTime.MaxGpsFixAge)
            .Should().BeNull();

    [Fact]
    public void SmallFutureSkew_IsClampedToNow()
        => ClientReportedTime.Resolve(Now.AddSeconds(45), Now, ClientReportedTime.MaxGpsFixAge)
            .Should().Be(Now);

    [Fact]
    public void LargeFutureSkew_FallsBackToNull()
        => ClientReportedTime.Resolve(Now.AddMinutes(10), Now, ClientReportedTime.MaxGpsFixAge)
            .Should().BeNull();

    [Fact]
    public void UnspecifiedKind_IsTreatedAsUtc()
    {
        var unspecified = DateTime.SpecifyKind(Now.AddMinutes(-5), DateTimeKind.Unspecified);
        var resolved = ClientReportedTime.Resolve(unspecified, Now, ClientReportedTime.MaxAttendanceAge);
        resolved.Should().Be(Now.AddMinutes(-5));
        resolved!.Value.Kind.Should().Be(DateTimeKind.Utc);
    }
}
