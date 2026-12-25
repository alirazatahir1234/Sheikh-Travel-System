using FluentAssertions;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Tests.Common;

public class PlanVerticalCatalogTests
{
    [Fact]
    public void All_HasFiveVerticalsInOrder()
    {
        PlanVerticalCatalog.All.Select(v => v.Code).Should().Equal(
            PlanVerticalCatalog.FleetTrackingCode,
            PlanVerticalCatalog.VehicleRentalCode,
            PlanVerticalCatalog.TravelVisaCode,
            PlanVerticalCatalog.CargoLogisticsCode,
            PlanVerticalCatalog.EnterpriseCode);
    }

    [Fact]
    public void FleetTracking_HasGpsIncluded_AndRequired()
    {
        var v = PlanVerticalCatalog.TryResolve(PlanVerticalCatalog.FleetTrackingCode)!;
        v.IncludedModuleCodes.Should().Contain("GPS");
        v.IncludedModuleCodes.Should().Contain("FLEET");
        v.RequiredModuleCodes.Should().Contain("GPS");
    }

    [Fact]
    public void VehicleRental_DoesNotIncludeGpsByDefault_ButOffersItAsAddOn()
    {
        var v = PlanVerticalCatalog.TryResolve(PlanVerticalCatalog.VehicleRentalCode)!;
        v.IncludedModuleCodes.Should().NotContain("GPS");
        v.AddOnModuleCodes.Should().Contain("GPS");
        v.RequiredModuleCodes.Should().NotContain("GPS");
        v.RequiredModuleCodes.Should().Contain("RENTAL");
    }

    [Fact]
    public void TravelVisa_HasNoGps_Anywhere()
    {
        var v = PlanVerticalCatalog.TryResolve(PlanVerticalCatalog.TravelVisaCode)!;
        v.IncludedModuleCodes.Should().NotContain("GPS");
        v.AddOnModuleCodes.Should().NotContain("GPS");
        v.RequiredModuleCodes.Should().NotContain("GPS");
        v.RequiredModuleCodes.Should().Contain(TenantModuleCatalog.TravelAgencyModuleCode);
    }

    [Fact]
    public void Cargo_HasGpsAsOptionalAddOn()
    {
        var v = PlanVerticalCatalog.TryResolve(PlanVerticalCatalog.CargoLogisticsCode)!;
        v.IncludedModuleCodes.Should().NotContain("GPS");
        v.AddOnModuleCodes.Should().Contain("GPS");
        v.RequiredModuleCodes.Should().Contain(TenantModuleCatalog.CargoClearanceModuleCode);
    }

    [Fact]
    public void Enterprise_ComposesTheFourOtherVerticals()
    {
        var v = PlanVerticalCatalog.TryResolve(PlanVerticalCatalog.EnterpriseCode)!;
        v.IncludedVerticals.Should().BeEquivalentTo(
            PlanVerticalCatalog.FleetTrackingCode,
            PlanVerticalCatalog.VehicleRentalCode,
            PlanVerticalCatalog.TravelVisaCode,
            PlanVerticalCatalog.CargoLogisticsCode);
    }

    [Fact]
    public void RequiredModulesFor_FleetTracking_ReturnsGps()
    {
        PlanVerticalCatalog.RequiredModulesFor(PlanVerticalCatalog.FleetTrackingCode)
            .Should().BeEquivalentTo(["GPS"]);
    }

    [Fact]
    public void RequiredModulesFor_EnterpriseWithFleetAndCargo_UnionsBoth()
    {
        var required = PlanVerticalCatalog.RequiredModulesFor(
            PlanVerticalCatalog.EnterpriseCode,
            [PlanVerticalCatalog.FleetTrackingCode, PlanVerticalCatalog.CargoLogisticsCode]);

        required.Should().Contain("GPS");
        required.Should().Contain(TenantModuleCatalog.CargoClearanceModuleCode);
        required.Should().NotContain("RENTAL");
    }

    [Fact]
    public void RequiredModulesFor_UnknownVertical_IsEmpty()
    {
        PlanVerticalCatalog.RequiredModulesFor("DOES_NOT_EXIST").Should().BeEmpty();
        PlanVerticalCatalog.RequiredModulesFor(null).Should().BeEmpty();
    }

    [Fact]
    public void IsKnownVertical_AcceptsCaseInsensitiveMatch()
    {
        PlanVerticalCatalog.IsKnownVertical("fleet_tracking").Should().BeTrue();
        PlanVerticalCatalog.IsKnownVertical("Enterprise").Should().BeTrue();
        PlanVerticalCatalog.IsKnownVertical("NOT_A_VERTICAL").Should().BeFalse();
        PlanVerticalCatalog.IsKnownVertical("").Should().BeFalse();
    }
}
