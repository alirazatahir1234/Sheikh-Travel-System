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

    [Fact]
    public void VerifyStatusCallbackSignature_UsesDistinctScopeFromDtmf()
    {
        var dtmfSig = GuardianVoiceSecurity.ComputeCallbackSignature(42, "unit-test-key");
        var statusSig = GuardianVoiceSecurity.ComputeStatusCallbackSignature(42, "unit-test-key");

        GuardianVoiceSecurity.VerifyStatusCallbackSignature(42, statusSig, "unit-test-key").Should().BeTrue();
        GuardianVoiceSecurity.VerifyStatusCallbackSignature(42, dtmfSig, "unit-test-key").Should().BeFalse();
    }

    [Fact]
    public void VerifyTwilioRequestSignature_ValidatesSortedFormParamsAndRejectsTampering()
    {
        const string url = "https://example.test/api/guardian-ai/voice/dtmf?alertId=42&sig=abc";
        const string key = "unit-test-key";
        var form = new Dictionary<string, string>
        {
            ["Digits"] = "2",
            ["CallSid"] = "CA0000000000"
        };

        var header = GuardianVoiceSecurity.ComputeTwilioRequestSignature(url, form, key);

        GuardianVoiceSecurity.VerifyTwilioRequestSignature(url, form, header, key).Should().BeTrue();
        GuardianVoiceSecurity.VerifyTwilioRequestSignature(url, new Dictionary<string, string> { ["Digits"] = "1", ["CallSid"] = "CA0000000000" }, header, key).Should().BeFalse();
        GuardianVoiceSecurity.VerifyTwilioRequestSignature(url + "x", form, header, key).Should().BeFalse();
        GuardianVoiceSecurity.VerifyTwilioRequestSignature(url, form, header, "wrong-key").Should().BeFalse();
        GuardianVoiceSecurity.VerifyTwilioRequestSignature(url, form, null, key).Should().BeFalse();
    }
}
