using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianImmobilizationPolicyTests
{
    private static readonly DateTime SentAt = new(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(200, "Sent")]
    [InlineData(201, "Sent")]
    [InlineData(202, "QueuedOffline")]
    [InlineData(400, "Failed")]
    [InlineData(500, "Failed")]
    [InlineData(null, "Failed")]
    public void MapSendResponse_MapsTraccarStatusCodes(int? code, string expected)
        => GuardianImmobilizationPolicy.MapSendResponse(code).Should().Be(expected);

    [Theory]
    [InlineData(null, "Executed")]
    [InlineData("", "Executed")]
    [InlineData("OK", "Executed")]
    [InlineData("RELAY=1 OK", "Executed")]
    [InlineData("Relay fail", "DeviceRejected")]
    [InlineData("ERROR", "DeviceRejected")]
    [InlineData("Command not supported", "DeviceRejected")]
    [InlineData("Unsupported", "DeviceRejected")]
    [InlineData("Invalid password", "DeviceRejected")]
    public void ClassifyDeviceResult_ReadsFailureMarkers(string? text, string expected)
        => GuardianImmobilizationPolicy.ClassifyDeviceResult(text).Should().Be(expected);

    [Fact]
    public void EvaluateAckTimeout_SentCommand_FlagsAfterFiveMinutes()
    {
        GuardianImmobilizationPolicy.EvaluateAckTimeout("Sent", SentAt, SentAt.AddMinutes(4)).Should().BeNull();
        GuardianImmobilizationPolicy.EvaluateAckTimeout("Sent", SentAt, SentAt.AddMinutes(6)).Should().Be("NoAck");
    }

    [Fact]
    public void EvaluateAckTimeout_OfflineQueuedCommand_GetsThirtyMinutes()
    {
        GuardianImmobilizationPolicy.EvaluateAckTimeout("QueuedOffline", SentAt, SentAt.AddMinutes(20)).Should().BeNull();
        GuardianImmobilizationPolicy.EvaluateAckTimeout("QueuedOffline", SentAt, SentAt.AddMinutes(31)).Should().Be("NoAck");
    }

    [Theory]
    [InlineData("Executed")]
    [InlineData("Confirmed")]
    [InlineData("Queued")]
    [InlineData("NoAck")]
    public void EvaluateAckTimeout_IgnoresStatusesNotWaitingForTheDevice(string status)
        => GuardianImmobilizationPolicy.EvaluateAckTimeout(status, SentAt, SentAt.AddHours(2)).Should().BeNull();

    [Fact]
    public void EvaluateAckTimeout_WithoutSendTime_NeverFlags()
        => GuardianImmobilizationPolicy.EvaluateAckTimeout("Sent", null, SentAt.AddHours(2)).Should().BeNull();

    [Fact]
    public void EvaluateBlockedConfirmation_EngineStop_NeedsBlockedTrueAfterSend()
    {
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineStop", true, SentAt.AddMinutes(1), SentAt).Should().BeTrue();
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineStop", false, SentAt.AddMinutes(1), SentAt).Should().BeFalse();
    }

    [Fact]
    public void EvaluateBlockedConfirmation_EngineResume_NeedsBlockedFalse()
    {
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineResume", false, SentAt.AddMinutes(1), SentAt).Should().BeTrue();
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineResume", true, SentAt.AddMinutes(1), SentAt).Should().BeFalse();
    }

    [Fact]
    public void EvaluateBlockedConfirmation_RejectsMissingAttribute_PositionsBeforeSend_AndStaleOnes()
    {
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineStop", null, SentAt.AddMinutes(1), SentAt).Should().BeFalse();
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineStop", true, SentAt.AddMinutes(-1), SentAt).Should().BeFalse();
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineStop", true, SentAt.AddHours(7), SentAt).Should().BeFalse();
        GuardianImmobilizationPolicy.EvaluateBlockedConfirmation("engineStop", true, SentAt.AddMinutes(1), null).Should().BeFalse();
    }

    [Theory]
    [InlineData("NoAck", true)]
    [InlineData("Failed", true)]
    [InlineData("DeviceRejected", true)]
    [InlineData("Sent", false)]
    [InlineData("Executed", false)]
    [InlineData("PendingApproval", false)]
    public void CanRetry_OnlyFromTerminalDeviceFailures(string status, bool expected)
        => GuardianImmobilizationPolicy.CanRetry(status).Should().Be(expected);

    [Fact]
    public void BuildStateMessage_NamesVehicleAndDirection()
    {
        GuardianImmobilizationPolicy.BuildStateMessage("engineStop", "ABC-123", "Confirmed", null)
            .Should().Be("Engine stop on ABC-123 is confirmed: the tracker reports the engine blocked.");
        GuardianImmobilizationPolicy.BuildStateMessage("engineResume", null, "NoAck", null)
            .Should().StartWith("Engine resume on the vehicle got no acknowledgement");
        GuardianImmobilizationPolicy.BuildStateMessage("engineStop", "ABC-123", "DeviceRejected", "Relay fail")
            .Should().Be("Engine stop on ABC-123 was rejected by the tracker: Relay fail");
    }
}
