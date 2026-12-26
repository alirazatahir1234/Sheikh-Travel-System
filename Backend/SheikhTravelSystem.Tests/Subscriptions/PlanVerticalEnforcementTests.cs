using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

public class PlanVerticalEnforcementTests
{
    [Fact]
    public void FleetTrackingPlan_RejectsRentalModule()
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.FleetTrackingCode,
            modules: ["DASHBOARD", "ACCESS", "GPS", "FLEET", "RENTAL"],
            addOnModules: null,
            includedVerticals: null);

        result.IsValid.Should().BeFalse();
        result.OffendingModules.Should().ContainSingle().Which.Should().Be("RENTAL");
    }

    [Fact]
    public void CargoPlan_RejectsTravelAgencyAddOn()
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.CargoLogisticsCode,
            modules: ["DASHBOARD", "ACCESS", "CARGO_CLEARANCE"],
            addOnModules: ["TRAVEL_AGENCY"],
            includedVerticals: null);

        result.IsValid.Should().BeFalse();
        result.OffendingModules.Should().Contain("TRAVEL_AGENCY");
    }

    [Fact]
    public void FleetTrackingPlan_AllowsSharedAndPlatformModules()
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.FleetTrackingCode,
            modules: ["DASHBOARD", "ACCESS", "GPS", "FLEET", "CRM", "FINANCE", "ANALYTICS", "AI"],
            addOnModules: null,
            includedVerticals: null);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void FleetTrackingPlan_AllowsAlertChildModules()
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.FleetTrackingCode,
            modules: ["DASHBOARD", "ACCESS", "GPS", "ALERT_SOS", "ALERT_OFFLINE", "ALERT_IGNITION_ON"],
            addOnModules: null,
            includedVerticals: null);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void EnterprisePlan_WithoutIncludedVerticals_FallsBackToCatalogDefault_AllowsAllOwned()
    {
        // Enterprise's catalog entry includes all four sub-verticals by default, so an unmigrated
        // draft (null IncludedVerticals) must still accept modules from every vertical.
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.EnterpriseCode,
            modules: ["DASHBOARD", "GPS", "RENTAL", "TRAVEL_AGENCY", "CARGO_CLEARANCE"],
            addOnModules: null,
            includedVerticals: null);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void EnterprisePlan_WithOnlyFleetAndRentalPicked_RejectsCargoModule()
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.EnterpriseCode,
            modules: ["DASHBOARD", "GPS", "RENTAL", "CARGO_CLEARANCE"],
            addOnModules: null,
            includedVerticals: [PlanVerticalCatalog.FleetTrackingCode, PlanVerticalCatalog.VehicleRentalCode]);

        result.IsValid.Should().BeFalse();
        result.OffendingModules.Should().Contain("CARGO_CLEARANCE");
    }

    [Theory]
    [InlineData("Standard", "RENTAL")]
    [InlineData("Rental", "GPS")]
    public void LegacyPlanGroup_IsResolvedAndEnforced(string legacyGroup, string offender)
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: legacyGroup,
            modules: ["DASHBOARD", "ACCESS", offender],
            addOnModules: null,
            includedVerticals: null);

        // "Standard" aliases to Fleet Tracking, "Rental" to Vehicle Rental — the cross-vertical
        // module still trips the guard.
        if (legacyGroup == "Rental" && offender == "GPS")
        {
            // Rental's included list carries GPS as a legacy default (GPS optional on rentals),
            // so it's still classed as Fleet Tracking-owned and should trip.
            result.IsValid.Should().BeFalse();
        }
        else
        {
            result.IsValid.Should().BeFalse();
            result.OffendingModules.Should().Contain(offender);
        }
    }

    [Fact]
    public void UnknownPlanGroup_IsPermissive()
    {
        // A pre-catalog draft with an unmapped PlanGroup must not be blocked — upgrade path.
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: "SomeOldCustomLabel",
            modules: ["DASHBOARD", "GPS", "RENTAL", "CARGO_CLEARANCE"],
            addOnModules: null,
            includedVerticals: null);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void ErrorMessage_NamesEveryOffender_DistinctAndSorted()
    {
        var result = PlanVerticalEnforcement.Validate(
            verticalCodeOrLegacyGroup: PlanVerticalCatalog.FleetTrackingCode,
            modules: ["DASHBOARD", "GPS", "RENTAL", "CARGO_CLEARANCE", "RENTAL"],
            addOnModules: ["TRAVEL_AGENCY"],
            includedVerticals: null);

        result.IsValid.Should().BeFalse();
        result.OffendingModules.Should().BeEquivalentTo(
            new[] { "CARGO_CLEARANCE", "RENTAL", "TRAVEL_AGENCY" },
            opts => opts.WithStrictOrdering());
        result.ErrorMessage.Should().Contain("Fleet Tracking")
            .And.Contain("CARGO_CLEARANCE")
            .And.Contain("RENTAL")
            .And.Contain("TRAVEL_AGENCY");
    }
}
