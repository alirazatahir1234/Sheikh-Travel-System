using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Assignments;
using SheikhTravelSystem.Application.Features.Drivers.DTOs;
using SheikhTravelSystem.Application.Features.Drivers.Queries;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>
/// "Assign DPT897 to its company driver" in the AI assistant: routed to the assign action (not driver risk),
/// plan first with the Assignments screen's checks, written only on approve.
/// </summary>
public class AssignVehicleToDriverToolTests
{
    private const int Tenant = 7;
    private static readonly AiResolvedVehicle Dpt897 = new(8084, "DPT897", "Every");

    // ── Reading the request ──────────────────────────────────────────────

    [Theory]
    [InlineData("Assign DPT897 to its company driver", "DPT897", null)]
    [InlineData("Assign driver Ahmed to DPT897", "DPT897", "Ahmed")]
    [InlineData("Assign DPT897 to driver Ahmed Khan please", "DPT897", "Ahmed Khan")]
    [InlineData("Assign BWY 217 to Ali.", "BWY 217", "Ali")]
    [InlineData("assign the vehicle DPT897 to an available driver", "DPT897", null)]
    [InlineData("DPT897 ko Ahmed ko assign karo", "DPT897", "Ahmed")]
    [InlineData("DPT897 ko company driver ko assign kar do", "DPT897", null)]
    [InlineData("Assign Ahmed to DPT897", "DPT897", "Ahmed")]
    [InlineData("Reassign DPT897 to Bilal", "DPT897", "Bilal")]
    public void Parser_reads_vehicle_and_driver(string message, string vehicle, string? driver)
    {
        var r = AssignVehicleRequestParser.Parse(message);

        r.VehicleText.Should().Be(vehicle);
        r.DriverText.Should().Be(driver);
        r.VehicleId.Should().BeNull();
        r.DriverId.Should().BeNull();
    }

    [Fact]
    public void Parser_reads_the_ids_in_a_tapped_choice()
    {
        var r = AssignVehicleRequestParser.Parse("Assign vehicle #8084 to driver #12");

        r.VehicleId.Should().Be(8084);
        r.DriverId.Should().Be(12);
        r.VehicleText.Should().BeNull();
        r.DriverText.Should().BeNull();
    }

    [Theory]
    [InlineData("Assign DPT897 to its company driver", true)]
    [InlineData("Reassign DPT897 to Ali", true)]
    [InlineData("Which vehicles are unassigned?", false)]
    [InlineData("Show assignments for this week", false)]
    [InlineData("Who is assigned to DPT897?", false)]
    public void Only_the_word_assign_makes_an_assign_request(string message, bool expected)
        => AssignVehicleRequestParser.IsAssignRequest(message).Should().Be(expected);

    // ── Routing in the tool engine ───────────────────────────────────────

    [Fact]
    public async Task Your_sentence_runs_the_assign_action_not_driver_risk()
    {
        var predictions = new Mock<IAiPredictionService>();
        var assign = FakeTool(AssignVehicleToDriverTool.ToolName, "write");
        JsonElement? seenArgs = null;
        assign.Setup(t => t.ExecuteAsync(It.IsAny<AiToolExecutionContext>(), It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()))
            .Callback<AiToolExecutionContext, JsonElement?, CancellationToken>((_, a, _) => seenArgs = a)
            .ReturnsAsync(new AiToolExecutionResult(AssignVehicleToDriverTool.ToolName, true, "plan"));

        var engine = Engine(new GetDriverRiskTool(predictions.Object), assign.Object);
        var results = await engine.SelectAndExecuteAsync(WriteCtx(), "Assign DPT897 to its company driver");

        results.Select(r => r.ToolName).Should().Equal(AssignVehicleToDriverTool.ToolName);
        predictions.Verify(p => p.GetPredictionsAsync(It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        seenArgs!.Value.GetProperty("vehicleText").GetString().Should().Be("DPT897");
        seenArgs.Value.GetProperty("driverText").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Driver_risk_questions_still_run_driver_risk()
    {
        var predictions = new Mock<IAiPredictionService>();
        predictions.Setup(p => p.GetPredictionsAsync(Tenant, "Driver", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<AiPredictionDto>());
        var assign = FakeTool(AssignVehicleToDriverTool.ToolName, "write");

        var engine = Engine(new GetDriverRiskTool(predictions.Object), assign.Object);
        var results = await engine.SelectAndExecuteAsync(WriteCtx(), "Summarize driver risk this week");

        results.Select(r => r.ToolName).Should().Equal("GetDriverRisk");
    }

    [Fact]
    public async Task The_word_driver_alone_no_longer_starts_driver_risk()
    {
        var predictions = new Mock<IAiPredictionService>();
        var engine = Engine(new GetDriverRiskTool(predictions.Object));

        var results = await engine.SelectAndExecuteAsync(WriteCtx(), "Which driver is on DPT897");

        results.Select(r => r.ToolName).Should().NotContain("GetDriverRisk");
    }

    [Fact]
    public async Task Assign_with_booking_keeps_the_booking_action()
    {
        var booking = FakeTool("AssignDriver", "write");
        var vehicle = FakeTool(AssignVehicleToDriverTool.ToolName, "write");

        var engine = Engine(booking.Object, vehicle.Object);
        var results = await engine.SelectAndExecuteAsync(WriteCtx(), "assign driver 5 to booking 45");

        results.Select(r => r.ToolName).Should().Equal("AssignDriver");
        vehicle.Verify(t => t.ExecuteAsync(It.IsAny<AiToolExecutionContext>(), It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Without_AI_write_permission_the_user_is_told_so()
    {
        var assign = FakeTool(AssignVehicleToDriverTool.ToolName, "write");
        var engine = Engine(assign.Object);

        var results = await engine.SelectAndExecuteAsync(
            new AiToolExecutionContext(Tenant, 1, AllowWriteTools: true, CanExecuteWrite: false),
            "Assign DPT897 to Ahmed");

        results.Should().ContainSingle();
        results[0].Success.Should().BeTrue();
        results[0].Summary.Should().Contain("permission");
        assign.Verify(t => t.ExecuteAsync(It.IsAny<AiToolExecutionContext>(), It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── The tool: plan ───────────────────────────────────────────────────

    [Fact]
    public async Task One_driver_in_the_company_gets_a_plan_to_approve()
    {
        var h = new Harness();
        h.Drivers(Driver(12, "Ahmed Khan"));

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));

        result.Success.Should().BeTrue();
        result.PendingConfirmation.Should().BeTrue();
        result.Summary.Should().Contain("DPT897 (Every)").And.Contain("Ahmed Khan").And.Contain("permanent");
        var data = JsonSerializer.SerializeToElement(result.Data);
        data.GetProperty("vehicleId").GetInt32().Should().Be(8084);
        data.GetProperty("driverId").GetInt32().Should().Be(12);
        h.Mediator.Verify(m => m.Send(It.Is<ValidateAssignmentQuery>(q =>
            q.Body.VehicleId == 8084 && q.Body.DriverId == 12 && q.Body.AssignmentType == "Permanent"), It.IsAny<CancellationToken>()), Times.Once);
        h.Mediator.Verify(m => m.Send(It.IsAny<CreateAssignmentCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Several_drivers_are_offered_as_choices_without_a_plan()
    {
        var h = new Harness();
        h.Drivers(Driver(12, "Ahmed Khan"), Driver(13, "Bilal", plate: "ABC123"), Driver(14, "Old", active: false));

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));

        result.PendingConfirmation.Should().BeFalse();
        result.Summary.Should().Contain("Which driver").And.Contain("Ahmed Khan (ID 12)").And.Contain("now on ABC123");
        result.Summary.Should().NotContain("Old");
        h.Guided.Choices.Should().NotBeNull();
        h.Guided.Choices!.Select(c => c.Value).Should().Equal(
            "Assign vehicle #8084 to driver #12", "Assign vehicle #8084 to driver #13");
        h.Mediator.Verify(m => m.Send(It.IsAny<ValidateAssignmentQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_company_without_drivers_gets_told_to_add_one()
    {
        var h = new Harness();
        h.Drivers();

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));

        result.PendingConfirmation.Should().BeFalse();
        result.Summary.Should().Contain("no active drivers");
    }

    [Fact]
    public async Task A_named_driver_is_searched_by_name()
    {
        var h = new Harness();
        h.Drivers(Driver(12, "Ahmed Khan"), Driver(15, "Ahmed Khan Jr"));

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", "Ahmed Khan"));

        result.PendingConfirmation.Should().BeTrue();
        JsonSerializer.SerializeToElement(result.Data).GetProperty("driverId").GetInt32().Should().Be(12);
        h.Mediator.Verify(m => m.Send(It.Is<GetDriversQuery>(q => q.Q == "Ahmed Khan"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task An_unknown_plate_is_reported_and_no_driver_is_looked_up()
    {
        var h = new Harness();
        h.Vehicles.Setup(v => v.ResolveAsync("XYZ999", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<AiResolvedVehicle>());

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("XYZ999", null));

        result.PendingConfirmation.Should().BeFalse();
        result.Summary.Should().Contain("couldn't find vehicle \"XYZ999\"");
        h.Mediator.Verify(m => m.Send(It.IsAny<GetDriversQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Two_matching_vehicles_are_offered_as_choices()
    {
        var h = new Harness();
        h.Vehicles.Setup(v => v.ResolveAsync("Every", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Dpt897, new AiResolvedVehicle(8085, "DPT898", "Every") });

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("Every", "Ahmed"));

        result.PendingConfirmation.Should().BeFalse();
        h.Guided.Choices!.Select(c => c.Value).Should().Equal(
            "Assign vehicle #8084 to Ahmed", "Assign vehicle #8085 to Ahmed");
    }

    [Fact]
    public async Task A_blocking_check_stops_the_plan()
    {
        var h = new Harness();
        h.Drivers(Driver(12, "Ahmed Khan"));
        h.Validation(new AssignmentValidationIssueDto("DriverInvalid", "Driver license has expired.", "Error"));

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));

        result.PendingConfirmation.Should().BeFalse();
        result.Summary.Should().Contain("can't assign").And.Contain("Driver license has expired.");
    }

    [Fact]
    public async Task Warnings_are_shown_in_the_plan()
    {
        var h = new Harness();
        h.Drivers(Driver(12, "Ahmed Khan"));
        h.Validation(new AssignmentValidationIssueDto("DriverConflict",
            "Driver already has another active assignment. Continuing will complete it and transfer the driver.", "Warning"));

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));

        result.PendingConfirmation.Should().BeTrue();
        result.Summary.Should().Contain("Driver already has another active assignment");
    }

    [Fact]
    public async Task Without_Driver_Assign_nothing_is_looked_up_or_planned()
    {
        var h = new Harness(canAssign: false);

        var plan = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));
        var apply = await h.Tool.ExecuteAsync(ApplyCtx(), ApplyArgs());

        plan.PendingConfirmation.Should().BeFalse();
        plan.Summary.Should().Contain("Driver.Assign");
        apply.Success.Should().BeFalse();
        h.Mediator.VerifyNoOtherCalls();
        h.Vehicles.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_chat_pointed_at_another_company_is_refused()
    {
        var h = new Harness(workingTenant: 99);

        var result = await h.Tool.ExecuteAsync(PlanCtx(), Args("DPT897", null));

        result.PendingConfirmation.Should().BeFalse();
        result.Summary.Should().Contain("different company");
        h.Vehicles.VerifyNoOtherCalls();
    }

    // ── The tool: approve ────────────────────────────────────────────────

    [Fact]
    public async Task Approving_creates_the_planned_permanent_assignment()
    {
        var h = new Harness();
        h.Mediator.Setup(m => m.Send(It.IsAny<CreateAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<int>.SuccessResponse(501));

        var result = await h.Tool.ExecuteAsync(ApplyCtx(), ApplyArgs());

        result.Success.Should().BeTrue();
        result.Summary.Should().Contain("Assigned DPT897 (Every) to Ahmed Khan");
        h.Mediator.Verify(m => m.Send(It.Is<CreateAssignmentCommand>(c =>
            c.Body.VehicleId == 8084 && c.Body.DriverId == 12 && c.Body.AssignmentType == "Permanent"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_conflict_on_approve_is_reported_not_thrown()
    {
        var h = new Harness();
        h.Mediator.Setup(m => m.Send(It.IsAny<CreateAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("Driver is on an active trip."));

        var result = await h.Tool.ExecuteAsync(ApplyCtx(), ApplyArgs());

        result.Success.Should().BeFalse();
        result.Error.Should().Be("Driver is on an active trip.");
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private sealed class Harness
    {
        public Mock<IMediator> Mediator { get; } = new();
        public Mock<IAiVehicleResolver> Vehicles { get; } = new();
        public AiTurnGuidedFlow Guided { get; } = new();
        public AssignVehicleToDriverTool Tool { get; }

        public Harness(bool canAssign = true, int workingTenant = Tenant)
        {
            var user = new Mock<ICurrentUserService>();
            user.Setup(u => u.HasPermission(DriverPermissions.DriverAssign)).Returns(canAssign);
            var tenant = new Mock<ITenantContext>();
            tenant.SetupGet(t => t.TenantId).Returns(workingTenant);

            Vehicles.Setup(v => v.ResolveAsync("DPT897", Tenant, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { Dpt897 });
            Validation();

            Tool = new AssignVehicleToDriverTool(Mediator.Object, Vehicles.Object, user.Object, tenant.Object, Guided);
        }

        public void Drivers(params DriverListItemDto[] drivers)
            => Mediator.Setup(m => m.Send(It.IsAny<GetDriversQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ApiResponse<PagedResult<DriverListItemDto>>.SuccessResponse(new PagedResult<DriverListItemDto>
                {
                    Items = drivers.ToList(), TotalCount = drivers.Length, Page = 1, PageSize = 50
                }));

        public void Validation(params AssignmentValidationIssueDto[] issues)
            => Mediator.Setup(m => m.Send(It.IsAny<ValidateAssignmentQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ApiResponse<AssignmentValidationResultDto>.SuccessResponse(
                    new AssignmentValidationResultDto(!issues.Any(i => i.Severity == "Error"), issues)));
    }

    private static DriverListItemDto Driver(int id, string name, bool active = true, string? plate = null) => new(
        id, $"DRV-{id}", null, null, name, "03000000000", "LIC-1", DateTime.UtcNow.AddYears(1), false, false, null,
        DriverStatus.Available, active, "Verified", null, null, null, null, null, null,
        plate is null ? null : 99, null, plate, null, null, null, null, null, false, null, DateTime.UtcNow);

    private static AiToolExecutionContext WriteCtx()
        => new(Tenant, 1, AllowWriteTools: true, ConfirmWrite: false, CanExecuteWrite: true);

    private static AiToolExecutionContext PlanCtx() => WriteCtx();

    private static AiToolExecutionContext ApplyCtx()
        => new(Tenant, 1, AllowWriteTools: true, ConfirmWrite: true, CanExecuteWrite: true);

    private static JsonElement Args(string? vehicleText, string? driverText)
        => JsonSerializer.SerializeToElement(new { vehicleText, vehicleId = (int?)null, driverText, driverId = (int?)null });

    private static JsonElement ApplyArgs()
        => JsonSerializer.SerializeToElement(new { vehicleId = 8084, driverId = 12, vehicleLabel = "DPT897 (Every)", driverName = "Ahmed Khan" });

    private static Mock<IAiTool> FakeTool(string name, string kind)
    {
        var tool = new Mock<IAiTool>();
        tool.SetupGet(t => t.Name).Returns(name);
        tool.SetupGet(t => t.Kind).Returns(kind);
        tool.SetupGet(t => t.TriggerKeywords).Returns(name == "AssignDriver" ? ["assign driver"] : []);
        tool.Setup(t => t.ExecuteAsync(It.IsAny<AiToolExecutionContext>(), It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AiToolExecutionResult(name, true, name));
        return tool;
    }

    private static AiToolEngine Engine(params IAiTool[] tools)
        => new(tools, new AiEntityResolver(Mock.Of<IDbConnectionFactory>()), NullLogger<AiToolEngine>.Instance);
}
