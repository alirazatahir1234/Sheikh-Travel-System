using FluentAssertions;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Tests.Maintenance;

public class MaintenanceWorkflowRulesTests
{
    private static readonly DateTime Today = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(10, 0, 100.0)]
    [InlineData(10, 2, 80.0)]
    [InlineData(3, 1, 66.7)]
    [InlineData(2, 5, 0.0)]
    public void Pm_compliance_is_share_of_schedules_not_overdue(int active, int overdue, double? expected)
    {
        MaintenanceWorkflowRules.CompliancePct(active, overdue).Should().Be(expected.HasValue ? (decimal)expected.Value : null);
    }

    [Fact]
    public void Health_score_is_the_worst_component_not_the_average()
    {
        MaintenanceWorkflowRules.HealthScore(90, 22, null, 70).Should().Be(22);
        MaintenanceWorkflowRules.HealthScore(null, null).Should().BeNull();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, 100)]
    [InlineData(78, 22)]
    [InlineData(130, 0)]
    public void Remaining_percent_is_the_complement_of_progress(int? progress, int? expected)
    {
        MaintenanceWorkflowRules.RemainingPct(progress).Should().Be(expected);
    }

    [Fact]
    public void Severity_rank_orders_critical_first()
    {
        var ordered = new[] { "Low", "Critical", "Medium", "High" }
            .OrderByDescending(MaintenanceWorkflowRules.SeverityRank).ToArray();
        ordered.Should().Equal("Critical", "High", "Medium", "Low");
    }

    [Theory]
    [InlineData("Critical", "Critical")]
    [InlineData("Error", "High")]
    [InlineData("Warning", "Medium")]
    [InlineData("Info", "Low")]
    public void Alert_severity_maps_to_queue_severity(string alert, string expected)
    {
        MaintenanceWorkflowRules.AlertSeverity(alert).Should().Be(expected);
    }

    [Fact]
    public void A_prediction_is_never_more_than_high()
    {
        MaintenanceWorkflowRules.PredictionSeverity("Critical").Should().Be("High");
        MaintenanceWorkflowRules.PredictionSeverity("Warning").Should().Be("Medium");
    }

    [Theory]
    [InlineData("Engine oil & filter", PredictiveMaintenanceHelper.CategoryOil)]
    [InlineData("Tyre rotation", PredictiveMaintenanceHelper.CategoryTire)]
    [InlineData("Tire Replacement", PredictiveMaintenanceHelper.CategoryTire)]
    [InlineData("Brake inspection", null)]
    public void Schedule_names_map_to_prediction_categories(string name, string? expected)
    {
        MaintenanceWorkflowRules.PredictionCategoryFor(name).Should().Be(expected);
    }

    [Fact]
    public void Schedule_remaining_percent_by_mileage_and_by_date()
    {
        // 5,000 km interval, due at 16,000, now 15,000 → 20% left
        MaintenanceWorkflowRules.ScheduleRemainingPct("Mileage", 5_000, null, 16_000m, 15_000m, Today).Should().Be(20);
        // overdue by mileage clamps to 0
        MaintenanceWorkflowRules.ScheduleRemainingPct("Mileage", 5_000, null, 16_000m, 16_410m, Today).Should().Be(0);
        // 180-day interval, 90 days left → 50%
        MaintenanceWorkflowRules.ScheduleRemainingPct("Days", 180, Today.AddDays(90), null, 0m, Today).Should().Be(50);
        // 6-month interval ≈ 180 days, 18 days left → 10%
        MaintenanceWorkflowRules.ScheduleRemainingPct("Months", 6, Today.AddDays(18), null, 0m, Today).Should().Be(10);
    }

    [Theory]
    [InlineData("Labor", true)]
    [InlineData("part", true)]
    [InlineData("Other", true)]
    [InlineData("Fuel", false)]
    [InlineData("", false)]
    public void Work_order_line_types(string type, bool valid)
    {
        MaintenanceWorkflowRules.IsValidItemType(type).Should().Be(valid);
    }

    [Fact]
    public void Service_names_on_a_work_order_split_for_pm_reset()
    {
        WorkOrderGateSql.SplitServiceNames("Engine oil & filter, Brake inspection;Tyre rotation")
            .Should().BeEquivalentTo("Engine oil & filter", "Brake inspection", "Tyre rotation");
        WorkOrderGateSql.SplitServiceNames(null).Should().BeEmpty();
    }
}
