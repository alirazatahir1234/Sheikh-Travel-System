using System.Data;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// Switching a company off locks all its users out. It used to be one click with no reason and no
/// audit, and worked on SheikhGo's own company too.
/// </summary>
public class SetTenantActiveCommandTests
{
    private const int TenantId = 23;

    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<IDbConnectionFactory> _db = new();
    private readonly Mock<IDbConnection> _connection = new();
    private readonly Mock<IDbTransaction> _tx = new();
    private readonly Mock<IAuditEngine> _audit = new();
    private AuditEventWrite? _audited;

    public SetTenantActiveCommandTests()
    {
        _db.Setup(d => d.CreateConnection()).Returns(_connection.Object);
        _connection.SetupGet(c => c.State).Returns(ConnectionState.Open);
        _connection.Setup(c => c.BeginTransaction()).Returns(_tx.Object);
        _audit.Setup(a => a.RecordAsync(It.IsAny<AuditEventWrite>(), _connection.Object, _tx.Object, It.IsAny<CancellationToken>()))
            .Callback<AuditEventWrite, IDbConnection, IDbTransaction?, CancellationToken>((w, _, _, _) => _audited = w)
            .Returns(Task.CompletedTask);
        // X1: the archive guard runs before the transaction; return a non-archived row by default.
        _platform.Setup(p => p.GetTenantArchiveCheckAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantArchiveCheckRow { DeletedAt = null });
    }

    private SetTenantActiveCommandHandler Handler() => new(_platform.Object, _scope.Object, _db.Object, _audit.Object);

    private void CompanyIsCurrently(bool? isActive)
        => _platform.Setup(p => p.SetTenantActiveAsync(_connection.Object, _tx.Object, TenantId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(isActive);

    [Fact]
    public async Task Switching_off_writes_a_fail_closed_audit_row_with_the_reason_in_the_same_transaction()
    {
        CompanyIsCurrently(true);

        var result = await Handler().Handle(new SetTenantActiveCommand(TenantId, false, "  Unpaid since March  "), default);

        result.Success.Should().BeTrue();
        _audited.Should().NotBeNull();
        _audited!.EventKey.Should().Be(TenantAuditEventKeys.Deactivate);
        _audited.FailPolicy.Should().Be(AuditFailPolicy.FailClosed);
        _audited.TargetTenantId.Should().Be(TenantId);
        _audited.EntityId.Should().Be(TenantId);
        _audited.OldValues.Should().Contain("\"isActive\":true");
        _audited.NewValues.Should().Contain("\"isActive\":false").And.Contain("\"reason\":\"Unpaid since March\"");
        _tx.Verify(t => t.Commit(), Times.Once);
    }

    [Fact]
    public async Task Switching_on_uses_the_activate_key()
    {
        CompanyIsCurrently(false);

        await Handler().Handle(new SetTenantActiveCommand(TenantId, true, "Invoice paid"), default);

        _audited!.EventKey.Should().Be(TenantAuditEventKeys.Activate);
        _tx.Verify(t => t.Commit(), Times.Once);
    }

    [Fact]
    public async Task When_the_audit_row_cannot_be_written_the_change_is_rolled_back()
    {
        CompanyIsCurrently(true);
        _audit.Setup(a => a.RecordAsync(It.IsAny<AuditEventWrite>(), _connection.Object, _tx.Object, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("audit insert failed"));

        var act = () => Handler().Handle(new SetTenantActiveCommand(TenantId, false, "Unpaid"), default);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _tx.Verify(t => t.Commit(), Times.Never);
        _tx.Verify(t => t.Rollback(), Times.Once);
    }

    [Fact]
    public async Task SheikhGo_own_company_is_never_switched_off()
    {
        var result = await Handler().Handle(new SetTenantActiveCommand(PlatformTenant.Id, false, "Test"), default);

        result.Success.Should().BeFalse();
        result.Message.Should().Be(SetTenantActiveCommandHandler.PlatformCompanyRefused);
        _db.Verify(d => d.CreateConnection(), Times.Never);
    }

    [Fact]
    public async Task No_change_writes_no_audit_row()
    {
        CompanyIsCurrently(false);

        var result = await Handler().Handle(new SetTenantActiveCommand(TenantId, false, "Again"), default);

        result.Success.Should().BeTrue();
        _audited.Should().BeNull();
        _tx.Verify(t => t.Commit(), Times.Never);
    }

    [Fact]
    public async Task Unknown_company_is_not_found_and_rolled_back()
    {
        CompanyIsCurrently(null);

        var act = () => Handler().Handle(new SetTenantActiveCommand(TenantId, false, "Unpaid"), default);

        await act.Should().ThrowAsync<NotFoundException>();
        _tx.Verify(t => t.Rollback(), Times.Once);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("ok", false)]
    [InlineData("Unpaid invoice", true)]
    public void A_reason_is_required(string reason, bool valid)
        => new SetTenantActiveCommandValidator().Validate(new SetTenantActiveCommand(TenantId, false, reason)).IsValid.Should().Be(valid);

    [Fact]
    public void A_very_long_reason_is_refused()
        => new SetTenantActiveCommandValidator().Validate(new SetTenantActiveCommand(TenantId, false, new string('x', 481)))
            .IsValid.Should().BeFalse();
}
