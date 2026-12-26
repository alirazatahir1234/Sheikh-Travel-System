using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>
/// Chunk B.4 contract tests: GPS and every per-vertical required module stay non-toggleable
/// for their vertical (replaces the universal <c>CoreModuleCodes = [GPS]</c>). These tests cover
/// the pure <see cref="PlanVerticalCatalog.RequiredModulesFor"/> lookup; the handler-side guards
/// in <c>SubscriptionModuleChoice</c> and <c>AddSubscriptionOverrideCommand</c> consult it.
/// </summary>
public class VerticalRequiredModuleTests
{
    [Fact]
    public void FleetTrackingPlan_RequiresGps()
    {
        var required = PlanVerticalCatalog.RequiredModulesFor(PlanVerticalCatalog.FleetTrackingCode);
        required.Should().Contain("GPS");
    }

    [Fact]
    public void VehicleRentalPlan_DoesNotRequireGps_GpsStaysOptionalAddOn()
    {
        // The rental vertical ships GPS in its IncludedModuleCodes by default but doesn't REQUIRE
        // it — a rental operator who doesn't want tracking can switch it off.
        var required = PlanVerticalCatalog.RequiredModulesFor(PlanVerticalCatalog.VehicleRentalCode);
        required.Should().NotContain("GPS");
    }

    [Fact]
    public void CargoAndTravelPlans_DoNotRequireGps()
    {
        PlanVerticalCatalog.RequiredModulesFor(PlanVerticalCatalog.CargoLogisticsCode)
            .Should().NotContain("GPS");
        PlanVerticalCatalog.RequiredModulesFor(PlanVerticalCatalog.TravelVisaCode)
            .Should().NotContain("GPS");
    }

    [Fact]
    public void EnterprisePlan_ComposingFleet_RequiresGps_Transitively()
    {
        var required = PlanVerticalCatalog.RequiredModulesFor(
            PlanVerticalCatalog.EnterpriseCode,
            includedVerticals: [PlanVerticalCatalog.FleetTrackingCode, PlanVerticalCatalog.VehicleRentalCode]);
        required.Should().Contain("GPS");
    }

    [Fact]
    public void EnterprisePlan_WithoutFleet_DoesNotRequireGps()
    {
        var required = PlanVerticalCatalog.RequiredModulesFor(
            PlanVerticalCatalog.EnterpriseCode,
            includedVerticals: [PlanVerticalCatalog.VehicleRentalCode, PlanVerticalCatalog.CargoLogisticsCode]);
        required.Should().NotContain("GPS");
    }

    [Theory]
    [InlineData("Standard")]  // Legacy "Standard" plan group → Fleet Tracking.
    [InlineData("Fleet")]     // Legacy "Fleet" plan group → Fleet Tracking.
    public void LegacyPlanGroup_ResolvesToFleetTracking_WhichRequiresGps(string legacyGroup)
    {
        var vertical = PlanVerticalCatalog.ResolveByCodeOrLegacyGroup(legacyGroup);
        vertical.Should().NotBeNull();
        vertical!.Code.Should().Be(PlanVerticalCatalog.FleetTrackingCode);
        PlanVerticalCatalog.RequiredModulesFor(vertical.Code).Should().Contain("GPS");
    }

    [Fact]
    public void UnknownPlanGroup_ReturnsEmptyRequired_PermissiveForPreCatalogPlans()
    {
        var required = PlanVerticalCatalog.RequiredModulesFor("SomeOldCustomLabel");
        required.Should().BeEmpty();
    }
}
