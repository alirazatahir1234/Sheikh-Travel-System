using FluentAssertions;
using SheikhTravelSystem.Application.Features.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianPackageCatalogTests
{
    [Fact]
    public void Catalog_ContainsBasicAdvancedAndEnterpriseTiers()
    {
        GuardianPackageCatalog.All.Should().HaveCount(3);
        GuardianPackageCatalog.Find(GuardianPackageCatalog.Basic)!.IncludesAiRiskScoring.Should().BeFalse();
        GuardianPackageCatalog.Find(GuardianPackageCatalog.Advanced)!.IncludesTheftIncidentManagement.Should().BeTrue();
        GuardianPackageCatalog.Find(GuardianPackageCatalog.Advanced)!.IncludesSafeRemoteImmobilization.Should().BeFalse();
        GuardianPackageCatalog.Find(GuardianPackageCatalog.Enterprise)!.IncludesSafeRemoteImmobilization.Should().BeTrue();
        GuardianPackageCatalog.Find(GuardianPackageCatalog.Enterprise)!.IncludesSecurityOperationsCenter.Should().BeTrue();
    }
}
