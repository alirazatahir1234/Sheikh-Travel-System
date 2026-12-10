using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Tests.Tenants;

public class TenantDeletionHandlerTests
{
    private const int CompanyId = 7;
    private readonly Mock<IPlatformRepository> _repo = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<ICurrentUserService> _user = new();

    public TenantDeletionHandlerTests()
    {
        _scope.SetupGet(s => s.TenantId).Returns(PlatformTenant.Id);
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(true);
        _user.SetupGet(u => u.UserId).Returns(42);
        _repo.Setup(r => r.GetTenantDetailRowAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Detail("Acme Fleet"));
        _repo.Setup(r => r.SoftDeleteTenantAsync(CompanyId, 42, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repo.Setup(r => r.GetTenantDeletionProtectionFactsAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionProtectionFacts("Cancelled", 0, 0, 0, null));
    }

    private Task<ApiResponse<bool>> Delete(int id, string? name) =>
        new DeleteTenantCommandHandler(_repo.Object, _scope.Object, _user.Object)
            .Handle(new DeleteTenantCommand(id, name), CancellationToken.None);

    private void VerifyNothingDeleted() => _repo.Verify(
        r => r.SoftDeleteTenantAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task Delete_MarksTheCompany_WhenTheNameMatches()
    {
        var result = await Delete(CompanyId, "  acme fleet ");

        result.Success.Should().BeTrue();
        _repo.Verify(r => r.SoftDeleteTenantAsync(CompanyId, 42, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Acme")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Delete_IsRefused_WhenTheNameDoesNotMatch(string? name)
    {
        var result = await Delete(CompanyId, name);

        result.Success.Should().BeFalse();
        VerifyNothingDeleted();
    }

    [Fact]
    public async Task Delete_IsRefused_ForThePlatformCompany()
    {
        var result = await Delete(PlatformTenant.Id, "anything");

        result.Success.Should().BeFalse();
        VerifyNothingDeleted();
    }

    [Fact]
    public async Task Delete_IsRefused_ForTheCompanyBeingWorkedIn()
    {
        _scope.SetupGet(s => s.TenantId).Returns(CompanyId);

        var result = await Delete(CompanyId, "Acme Fleet");

        result.Success.Should().BeFalse();
        VerifyNothingDeleted();
    }

    [Fact]
    public async Task Delete_IsForbidden_ForANonPlatformUser()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(false);

        await FluentActions.Invoking(() => Delete(CompanyId, "Acme Fleet"))
            .Should().ThrowAsync<ForbiddenException>();
        VerifyNothingDeleted();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restore_ReportsWhetherTheCompanyWasDeleted(bool wasDeleted)
    {
        _repo.Setup(r => r.RestoreTenantAsync(CompanyId, It.IsAny<CancellationToken>())).ReturnsAsync(wasDeleted);

        var result = await new RestoreTenantCommandHandler(_repo.Object, _scope.Object)
            .Handle(new RestoreTenantCommand(CompanyId), CancellationToken.None);

        result.Success.Should().Be(wasDeleted);
    }

    [Fact]
    public async Task Restore_IsForbidden_ForANonPlatformUser()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(false);

        await FluentActions.Invoking(() => new RestoreTenantCommandHandler(_repo.Object, _scope.Object)
                .Handle(new RestoreTenantCommand(CompanyId), CancellationToken.None))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Archive_IsRefused_ForACompanyWithUnpaidInvoices()
    {
        _repo.Setup(r => r.GetTenantDeletionProtectionFactsAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionProtectionFacts("Cancelled", 0, 1, 250, "PKR"));

        var result = await Delete(CompanyId, "Acme Fleet");

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("unpaid invoice");
        VerifyNothingDeleted();
    }

    [Fact]
    public async Task Archive_IsRefused_ForACompanyOnARunningPaidPlan()
    {
        _repo.Setup(r => r.GetTenantDeletionProtectionFactsAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionProtectionFacts("Active", 9000, 0, 0, null));

        var result = await Delete(CompanyId, "Acme Fleet");

        result.Success.Should().BeFalse();
        VerifyNothingDeleted();
    }

    // ---- permanent delete -------------------------------------------------------------------

    private readonly Mock<ITenantPurgeService> _purge = new();

    private void ArrangePurge(DateTime? deletedAt, DateTime? requestedAt = null, DateTime? purgedAt = null, string? error = null)
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsDelete)).Returns(true);
        _repo.Setup(r => r.GetTenantDeletionStatusAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionStatusRow(CompanyId, "Acme Fleet", deletedAt, requestedAt, purgedAt, error));
        _repo.Setup(r => r.RequestTenantPurgeAsync(CompanyId, 42, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _purge.Setup(p => p.PreviewAsync(CompanyId, It.IsAny<CancellationToken>())).ReturnsAsync(Preview());
    }

    private static TenantPurgePreviewDto Preview(params string[] blockers) =>
        new(CompanyId, "Acme Fleet", TenantDeletionState.Archived, 10, [], [], [], blockers, null, null);

    private Task<ApiResponse<bool>> Purge(int id, string? name) =>
        new PurgeTenantCommandHandler(_repo.Object, _scope.Object, _user.Object, _purge.Object)
            .Handle(new PurgeTenantCommand(id, name), CancellationToken.None);

    private void VerifyNotRequested() => _repo.Verify(
        r => r.RequestTenantPurgeAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task Purge_StartsAndWakesTheWorker_ForAnArchivedCompany()
    {
        ArrangePurge(DateTime.UtcNow);

        var result = await Purge(CompanyId, "acme fleet");

        result.Success.Should().BeTrue();
        _repo.Verify(r => r.RequestTenantPurgeAsync(CompanyId, 42, It.IsAny<CancellationToken>()), Times.Once);
        _purge.Verify(p => p.Wake(), Times.Once);
    }

    [Fact]
    public async Task Purge_CanBeTriedAgain_AfterAFailure()
    {
        ArrangePurge(DateTime.UtcNow, requestedAt: DateTime.UtcNow, error: "timeout");

        (await Purge(CompanyId, "Acme Fleet")).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Purge_IsRefused_WhenTheCompanyIsNotArchived()
    {
        ArrangePurge(deletedAt: null);

        (await Purge(CompanyId, "Acme Fleet")).Success.Should().BeFalse();
        VerifyNotRequested();
    }

    [Fact]
    public async Task Purge_IsRefused_WhenAlreadyRunningOrDone()
    {
        ArrangePurge(DateTime.UtcNow, requestedAt: DateTime.UtcNow);
        (await Purge(CompanyId, "Acme Fleet")).Success.Should().BeFalse();

        ArrangePurge(DateTime.UtcNow, requestedAt: DateTime.UtcNow, purgedAt: DateTime.UtcNow);
        (await Purge(CompanyId, "Acme Fleet")).Success.Should().BeFalse();
        VerifyNotRequested();
    }

    [Fact]
    public async Task Purge_IsRefused_WhenTheNameDoesNotMatch()
    {
        ArrangePurge(DateTime.UtcNow);

        (await Purge(CompanyId, "Acme")).Success.Should().BeFalse();
        VerifyNotRequested();
    }

    [Fact]
    public async Task Purge_IsRefused_WhenAProtectionAppearedAfterArchiving()
    {
        ArrangePurge(DateTime.UtcNow);
        _repo.Setup(r => r.GetTenantDeletionProtectionFactsAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDeletionProtectionFacts("Cancelled", 0, 1, 50, "PKR"));

        (await Purge(CompanyId, "Acme Fleet")).Success.Should().BeFalse();
        VerifyNotRequested();
    }

    [Fact]
    public async Task Purge_IsRefused_WhenThePreviewHasBlockers()
    {
        ArrangePurge(DateTime.UtcNow);
        _purge.Setup(p => p.PreviewAsync(CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Preview("3 rows in Trips belonging to another company point at this company's Vehicles."));

        var result = await Purge(CompanyId, "Acme Fleet");

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("another company");
        VerifyNotRequested();
    }

    [Fact]
    public async Task Purge_IsRefused_ForThePlatformCompany()
    {
        ArrangePurge(DateTime.UtcNow);

        (await Purge(PlatformTenant.Id, "anything")).Success.Should().BeFalse();
        VerifyNotRequested();
    }

    [Fact]
    public async Task Purge_IsForbidden_WithoutTheDeletePermission()
    {
        ArrangePurge(DateTime.UtcNow);
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsDelete)).Returns(false);

        await FluentActions.Invoking(() => Purge(CompanyId, "Acme Fleet")).Should().ThrowAsync<ForbiddenException>();
        VerifyNotRequested();
    }

    [Fact]
    public async Task Preview_IsRefused_ForACompanyThatIsNotArchived()
    {
        ArrangePurge(deletedAt: null);

        var result = await new GetTenantPurgePreviewQueryHandler(_repo.Object, _scope.Object, _purge.Object)
            .Handle(new GetTenantPurgePreviewQuery(CompanyId), CancellationToken.None);

        result.Success.Should().BeFalse();
        _purge.Verify(p => p.PreviewAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static TenantDetailDto Detail(string name)
    {
        // Only the name matters here; every other member is left at its default.
        var detail = (TenantDetailDto)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(TenantDetailDto));
        return detail with { Name = name };
    }
}
