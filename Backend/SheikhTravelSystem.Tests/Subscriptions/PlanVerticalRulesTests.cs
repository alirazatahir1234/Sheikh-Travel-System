using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.AddOverride;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Application.Features.Subscriptions.SavePlanVersion;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>A plan made for one kind of business stays that kind; plans without one are left alone.</summary>
public class PlanVerticalRulesTests
{
    private readonly Mock<ISubscriptionRepository> _repository = new();
    private readonly Mock<ISubscriptionRequestContext> _context = new();

    public PlanVerticalRulesTests()
    {
        _context.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);
        _context.Setup(c => c.Actor).Returns(new SubscriptionActor("User", 1, "Admin"));
        _context.Setup(c => c.Has(It.IsAny<string>())).Returns(true);
    }

    private SubscriptionOperations Operations() => new(_repository.Object, Mock.Of<IEntitlementService>(),
        Mock.Of<ISubscriptionModuleSync>(), Mock.Of<IAuditEngine>(), _context.Object);

    public static TheoryData<string> Codes() => new(PlanVerticalCatalog.All.Select(v => v.Code));

    [Theory, MemberData(nameof(Codes))]
    public void Every_vertical_can_be_saved_with_its_own_starting_modules(string code)
    {
        var vertical = PlanVerticalCatalog.TryResolve(code)!;
        vertical.IncludedModuleCodes.Concat(vertical.AddOnModuleCodes)
            .Should().OnlyContain(m => SubscriptionLabels.AssignableModules.Contains(m, StringComparer.OrdinalIgnoreCase));
        PlanVerticalRules.Problem(code, TenantModuleCatalog.WithProductRules(vertical.IncludedModuleCodes)).Should().BeNull();
        PlanVerticalRules.Problem(code, TenantModuleCatalog.WithProductRules(vertical.IncludedModuleCodes.Concat(vertical.AddOnModuleCodes)))
            .Should().BeNull("an add-on may be moved into the plan");
    }

    [Theory]
    [InlineData("Standard")]
    [InlineData("Anything typed by hand")]
    [InlineData("")]
    [InlineData(null)]
    public void Existing_plans_that_mix_products_can_still_be_saved(string? planGroup)
    {
        PlanVerticalRules.Problem(planGroup, ["GPS", "FLEET", "RENTAL", "TRAVEL", "BOOKINGS", "CARGO_CLEARANCE"]).Should().BeNull();
        PlanVerticalRules.RequiredFor(planGroup).Should().BeEmpty();
    }

    [Fact]
    public void A_plan_cannot_include_another_business_or_leave_its_own_out()
    {
        PlanVerticalRules.Problem("FLEET_TRACKING", ["GPS", "FLEET", "RENTAL"]).Should().Contain("RENTAL");
        PlanVerticalRules.Problem("TRAVEL_VISA", ["TRAVEL_AGENCY", "GPS", "ALERT_SOS"]).Should().Contain("ALERT_SOS, GPS");
        PlanVerticalRules.Problem("RENTAL", ["FLEET", "CRM"]).Should().Contain("must include RENTAL");
        PlanVerticalRules.Problem("ENTERPRISE", ["CARGO_CLEARANCE"]).Should().BeNull();
    }

    private static PlanVersionDraft Draft(string planGroup, params string[] modules) => new(
        "PerUnit", "PKR", 1_000m, 0m, 0m, true, false, true, 1, 0m, 14, 7, 14, 7, 7, 30, 90, [-7, 0], planGroup, false, false, null,
        modules, [], []);

    [Fact]
    public async Task Saving_a_plan_of_the_wrong_kind_writes_nothing()
    {
        var handler = new SavePlanVersionCommandHandler(_repository.Object, Operations());
        var save = () => handler.Handle(new SavePlanVersionCommand(7, null, null, null, Draft("CARGO", "CARGO_CLEARANCE", "RENTAL")), default);

        await save.Should().ThrowAsync<SubscriptionRuleException>().WithMessage("*RENTAL*");
        _repository.Verify(r => r.SaveDraftVersionAsync(It.IsAny<int>(), It.IsAny<PlanVersionDraft>(), It.IsAny<SubscriptionActor>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void CompanyOn(string planGroup)
    {
        var state = SubscriptionDecisionsTests.State(SubscriptionStatus.Active, dueOn: null) with { TenantId = 1, PlanVersionId = 5, PlanName = "Tracker" };
        _repository.Setup(r => r.EnsureAsync(1, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _repository.Setup(r => r.GetEntitlementDataAsync(1, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntitlementData(state, [new("DASHBOARD", false), new("ACCESS", false), new("GPS", false), new("FLEET", false)],
                [], [], new UsageCounts(0, 0, 0, 0, 0), null, null, 0m, null));
        _repository.Setup(r => r.GetPlanVersionDetailAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(new PlanVersionDto(5, "TRACKER", "Tracker", null, 1, "Published",
            "PerUnit", "PKR", 1_000m, 0m, 0m, true, false, true, 1, 0m, 14, 7, 14, 7, 7, 30, 90, [-7, 0], planGroup, false, false, null,
            ["GPS", "FLEET"], [], [], 1, null, null, null));
    }

    [Theory]
    [InlineData("FLEET_TRACKING", false)]
    [InlineData("Standard", true)]
    public async Task Gps_can_be_taken_from_a_company_unless_its_plan_is_a_tracking_plan(string planGroup, bool allowed)
    {
        CompanyOn(planGroup);
        var problem = await new SubscriptionModuleChoice(_repository.Object, Operations())
            .ApplyAsync(1, ["DASHBOARD", "ACCESS", "FLEET"], "Not needed", planModulesOnly: true, default);
        (problem is null).Should().Be(allowed);

        var remove = () => new AddSubscriptionOverrideCommandHandler(_repository.Object, Operations())
            .Handle(new AddSubscriptionOverrideCommand(1, OverrideRecord.KindRemoveModule, "GPS", null, null, "Not needed"), default);
        if (allowed) await remove.Should().NotThrowAsync();
        else await remove.Should().ThrowAsync<SubscriptionRuleException>().WithMessage("*Tracker*");
    }
}
