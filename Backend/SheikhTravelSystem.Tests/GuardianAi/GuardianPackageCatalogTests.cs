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

    [Theory]
    [InlineData("Enterprise Fleet", GuardianPackageCatalog.Enterprise)]
    [InlineData("Growth Pro", GuardianPackageCatalog.Advanced)]
    [InlineData("Starter Basic", GuardianPackageCatalog.Basic)]
    [InlineData(null, null)]
    public void EntitlementService_InferFromPlanName_MapsExpectedTier(string? planName, string? expectedKey)
    {
        SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianEntitlementService
            .InferFromPlanName(planName)?.Key.Should().Be(expectedKey);
    }
}
