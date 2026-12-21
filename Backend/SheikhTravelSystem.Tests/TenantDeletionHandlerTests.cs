using FluentAssertions;
using FluentValidation;
using SheikhTravelSystem.Application.Features.Tenants.ArchiveTenant;
using SheikhTravelSystem.Application.Features.Tenants.RestoreTenant;
using SheikhTravelSystem.Application.Features.Tenants.PurgeTenant;

namespace SheikhTravelSystem.Tests;

public class TenantDeletionHandlerTests
{
    // ── Archive Validator ─────────────────────────────────────────

    [Fact]
    public void Archive_valid_command_passes()
    {
        var v = new ArchiveTenantCommandValidator();
        v.Validate(new ArchiveTenantCommand(5, "Test Co", "No longer needed")).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, "Test Co", "reason")]
    [InlineData(-1, "Test Co", "reason")]
    public void Archive_invalid_tenantId_fails(int id, string name, string reason)
    {
        var v = new ArchiveTenantCommandValidator();
        v.Validate(new ArchiveTenantCommand(id, name, reason)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Archive_empty_confirmName_fails()
    {
        var v = new ArchiveTenantCommandValidator();
        v.Validate(new ArchiveTenantCommand(5, "", "reason")).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    public void Archive_short_reason_fails(string reason)
    {
        var v = new ArchiveTenantCommandValidator();
        v.Validate(new ArchiveTenantCommand(5, "Test Co", reason)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Archive_reason_over_480_chars_fails()
    {
        var long481 = new string('x', 481);
        var v = new ArchiveTenantCommandValidator();
        v.Validate(new ArchiveTenantCommand(5, "Test Co", long481)).IsValid.Should().BeFalse();
    }

    // ── Restore Validator ─────────────────────────────────────────

    [Fact]
    public void Restore_valid_command_passes()
    {
        var v = new RestoreTenantCommandValidator();
        v.Validate(new RestoreTenantCommand(5, "Bringing it back")).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Restore_invalid_tenantId_fails(int id)
    {
        var v = new RestoreTenantCommandValidator();
        v.Validate(new RestoreTenantCommand(id, "reason")).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    public void Restore_short_reason_fails(string reason)
    {
        var v = new RestoreTenantCommandValidator();
        v.Validate(new RestoreTenantCommand(5, reason)).IsValid.Should().BeFalse();
    }

    // ── Purge Validator ───────────────────────────────────────────

    [Fact]
    public void Purge_valid_command_passes()
    {
        var v = new PurgeTenantCommandValidator();
        v.Validate(new PurgeTenantCommand(5, "Test Co", "GDPR erasure request")).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, "Test Co", "reason")]
    [InlineData(-1, "Test Co", "reason")]
    public void Purge_invalid_tenantId_fails(int id, string name, string reason)
    {
        var v = new PurgeTenantCommandValidator();
        v.Validate(new PurgeTenantCommand(id, name, reason)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Purge_empty_confirmName_fails()
    {
        var v = new PurgeTenantCommandValidator();
        v.Validate(new PurgeTenantCommand(5, "", "reason")).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    public void Purge_short_reason_fails(string reason)
    {
        var v = new PurgeTenantCommandValidator();
        v.Validate(new PurgeTenantCommand(5, "Test Co", reason)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Purge_reason_over_480_chars_fails()
    {
        var long481 = new string('x', 481);
        var v = new PurgeTenantCommandValidator();
        v.Validate(new PurgeTenantCommand(5, "Test Co", long481)).IsValid.Should().BeFalse();
    }
}
