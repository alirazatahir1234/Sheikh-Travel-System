using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianVoiceSecurityTests
{
    [Fact]
    public void VerifyCallbackSignature_ValidSignature_ReturnsTrue()
    {
        var sig = GuardianVoiceSecurity.ComputeCallbackSignature(42, "super-secret-token");
        GuardianVoiceSecurity.VerifyCallbackSignature(42, sig, "super-secret-token").Should().BeTrue();
    }

    [Fact]
    public void VerifyCallbackSignature_TamperedAlertIdOrSecret_ReturnsFalse()
    {
        var sig = GuardianVoiceSecurity.ComputeCallbackSignature(42, "super-secret-token");
        GuardianVoiceSecurity.VerifyCallbackSignature(43, sig, "super-secret-token").Should().BeFalse();
        GuardianVoiceSecurity.VerifyCallbackSignature(42, sig, "wrong-secret").Should().BeFalse();
        GuardianVoiceSecurity.VerifyCallbackSignature(42, "", "super-secret-token").Should().BeFalse();
        GuardianVoiceSecurity.VerifyCallbackSignature(42, sig, null).Should().BeFalse();
    }
}
