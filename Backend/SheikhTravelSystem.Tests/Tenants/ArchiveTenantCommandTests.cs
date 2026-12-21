using System.Data;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants.ArchiveTenant;

namespace SheikhTravelSystem.Tests.Tenants;

public class ArchiveTenantCommandTests
{
    private const int TargetTenant = 42;
    private const int HeaderTenant = 10;
    private const string CompanyName = "Test Fleet Co";

    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<ICurrentUserService> _user = new();
    private readonly Mock<IDbConnectionFactory> _db = new();
    private readonly Mock<IDbConnection> _connection = new();
    private readonly Mock<IDbTransaction> _tx = new();
    private readonly Mock<IAuditEngine> _audit = new();
    private AuditEventWrite? _audited;

    public ArchiveTenantCommandTests()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(true);
        _scope.SetupGet(s => s.TenantId).Returns(HeaderTenant);
        _user.SetupGet(u => u.UserId).Returns(1);
        _db.Setup(d => d.CreateConnection()).Returns(_connection.Object);
        _connection.SetupGet(c => c.State).Returns(ConnectionState.Open);
        _connection.Setup(c => c.BeginTransaction()).Returns(_tx.Object);
        _audit.Setup(a => a.RecordAsync(It.IsAny<AuditEventWrite>(), _connection.Object, _tx.Object, It.IsAny<CancellationToken>()))
            .Callback<AuditEventWrite, IDbConnection, IDbTransaction?, CancellationToken>((w, _, _, _) => _audited = w)
            .Returns(Task.CompletedTask);

        _platform.Setup(p => p.GetTenantDetailRowAsync(TargetTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeDetail(TargetTenant, CompanyName));
        _platform.Setup(p => p.GetTenantDeletionProtectionFactsAsync(TargetTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionProtectionFacts());
    }

    private static TenantDetailDto MakeDetail(int id, string name) => new(
        id, name, "slug", null, null, null, "SharedDatabase", "Active", true, null,
        DateTime.UtcNow, null, null, null, null, null, null, null,
        null, null, null, null, null, 0, 0, 0, null);

    private ArchiveTenantCommandHandler Handler() => new(_platform.Object, _scope.Object, _user.Object, _db.Object, _audit.Object);

    [Fact]
    public async Task Rejects_platform_company()
    {
        var result = await Handler().Handle(new ArchiveTenantCommand(PlatformTenant.Id, "SheikhGo", "test"), default);
        result.Success.Should().BeFalse();
        result.Message.Should().Contain("platform");
    }

    [Fact]
    public async Task Rejects_header_company()
    {
        _platform.Setup(p => p.GetTenantDetailRowAsync(HeaderTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeDetail(HeaderTenant, "Header Co"));

        var result = await Handler().Handle(new ArchiveTenantCommand(HeaderTenant, "Header Co", "test"), default);
        result.Success.Should().BeFalse();
        result.Message.Should().Contain("Switch");
    }

    [Fact]
    public async Task Rejects_name_mismatch()
    {
        var result = await Handler().Handle(new ArchiveTenantCommand(TargetTenant, "Wrong Name", "clean up"), default);
        result.Success.Should().BeFalse();
        result.Message.Should().Contain("name");
    }

    [Fact]
    public async Task Rejects_protected_company()
    {
        _platform.Setup(p => p.GetTenantDeletionProtectionFactsAsync(TargetTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionProtectionFacts
            {
                SubscriptionStatus = "Active",
                SubscriptionAmount = 1000m,
            });

        var result = await Handler().Handle(new ArchiveTenantCommand(TargetTenant, CompanyName, "clean up"), default);
        result.Success.Should().BeFalse();
        result.Message.Should().Contain("subscription");
    }

    [Fact]
    public async Task Throws_forbidden_without_permission()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(false);

        var act = () => Handler().Handle(new ArchiveTenantCommand(TargetTenant, CompanyName, "test"), default);
        await act.Should().ThrowAsync<ForbiddenException>();
    }
}
