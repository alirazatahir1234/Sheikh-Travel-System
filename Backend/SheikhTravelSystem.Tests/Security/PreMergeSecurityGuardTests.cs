using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Persistence;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;

namespace SheikhTravelSystem.Tests.Security;

/// <summary>Guards added in the pre-merge security review of fix/guardian-ai-alerting.</summary>
public class PreMergeSecurityGuardTests
{
    [Fact]
    public void ImeiOwnership_BlocksOtherCompanies_ButNotCompanyLessOrDeletedRows()
    {
        var sql = GpsDeviceImeiOwnership.OtherCompanySql;
        sql.Should().Contain("IsDeleted = 0");
        sql.Should().Contain("TenantId IS NOT NULL");
        sql.Should().Contain("TenantId <> @TenantId");
    }

    [Fact]
    public void ImeiOneCompanyIndex_RunsAfterPerCompanyIndex()
    {
        var names = DatabaseMigrationRegistry.All.Select(m => m.Name).ToList();
        names.Should().Contain("GpsDeviceImeiOneCompanyMigration");
        names.IndexOf("GpsDeviceImeiOneCompanyMigration")
            .Should().BeGreaterThan(names.IndexOf("GpsDeviceImeiTenantScopeMigration"));
    }

    [Fact]
    public void RefreshGraceWindow_IsShort()
    {
        SheikhTravelSystem.Infrastructure.Authentication.AuthSessionService.RefreshGraceSeconds
            .Should().BeInRange(1, 300);
    }

    [Fact]
    public void RefreshGraceWindowColumn_MigrationIsRegistered()
    {
        DatabaseMigrationRegistry.All.Select(m => m.Name)
            .Should().Contain("AuthSessionRefreshGraceWindowMigration");
    }
}
