using SheikhTravelSystem.Application.Features.Vehicles.Queries;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Infrastructure.Services.Ai;
using SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;
using SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>
/// Backend GPS tools the model can call (alerts, stops, device health, day summary, nearest vehicle)
/// and the vehicle cards on the answer.
/// </summary>
public class GpsAssistantToolsTests
{
    private const int Tenant = 7;
    private static readonly TimeZoneInfo Karachi = TenantTimeZoneHelper_Karachi();

    // ---------- loop routing ----------

    [Fact]
    public async Task Loop_sends_backend_tool_names_to_the_router_and_the_rest_to_mcp()
    {
        var fake = new FakeTool("fake_gps_tool");
        var (router, _, _) = CreateRouter(fake);
        var bridge = new Mock<ISheikhGoMcpBridge>();
        bridge.SetupGet(b => b.IsEnabled).Returns(true);
        bridge.Setup(b => b.GetAllowlistedLlmToolsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new AiLlmToolDefinition("list_vehicles", "List", new { type = "object" }) });
        bridge.Setup(b => b.CallAsync(Tenant, "list_vehicles", It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new McpToolCallResult(true, "list_vehicles", """{"rows":[]}"""));

        var sentTools = new List<string>();
        var provider = new Mock<IAiProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("DeepInfra");
        var round = 0;
        provider.Setup(p => p.ChatAsync(It.IsAny<AiProviderChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AiProviderChatRequest r, CancellationToken _) =>
            {
                if (round++ > 0)
                    return Ok("done");
                sentTools.AddRange(r.Tools!.Select(t => t.Name));
                return OkTools(
                    new AiToolCallDto("c1", "fake_gps_tool", """{"vehicleId":2005,"tenantId":99}"""),
                    new AiToolCallDto("c2", "list_vehicles", "{}"));
            });

        var loop = new AiMcpToolCallingLoop(
            bridge.Object,
            Options.Create(new AiMcpBridgeOptions { Enabled = true, MaxToolRounds = 3, CallTimeoutMs = 5_000 }),
            new McpExecutionAmbient(),
            NullLogger<AiMcpToolCallingLoop>.Instance,
            router);

        var used = new List<string>();
        var result = await loop.RunAsync(provider.Object, Tenant, "m", "https://x",
            [new AiChatMessageDto("user", "q")], used);

        result!.SuccessfulToolCount.Should().Be(2);
        sentTools.Should().Contain(["list_vehicles", "fake_gps_tool"]);
        used.Should().Contain("tool:fake_gps_tool").And.Contain("mcp:list_vehicles");
        fake.Calls.Should().ContainSingle();
        fake.Calls[0].TenantId.Should().Be(Tenant, "the tenant comes from the login, never from the model's tenantId");
        bridge.Verify(b => b.CallAsync(It.IsAny<int>(), "fake_gps_tool", It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------- router: vehicle, scope, tenant, permission ----------

    [Fact]
    public async Task Router_resolves_a_plate_with_dashes_and_remembers_the_vehicle_for_the_card()
    {
        var fake = new FakeTool("fake_gps_tool");
        var (router, resolver, tracker) = CreateRouter(fake);
        resolver.Setup(r => r.ResolveAsync("bwy-217", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AiResolvedVehicle(2005, "BWY 217", null)]);

        var result = await router.CallAsync(Tenant, "fake_gps_tool", Args(("vehicle", "bwy-217")), default);

        result.Success.Should().BeTrue();
        fake.Calls.Single().VehicleId.Should().Be(2005);
        tracker.VehicleIds.Should().Equal(2005);
    }

    [Fact]
    public async Task Router_reports_no_match_and_several_matches_without_running_the_tool()
    {
        var fake = new FakeTool("fake_gps_tool");
        var (router, resolver, _) = CreateRouter(fake);
        resolver.Setup(r => r.ResolveAsync("XYZ 1", Tenant, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        resolver.Setup(r => r.ResolveAsync("BWY", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AiResolvedVehicle(2005, "BWY 217", null), new AiResolvedVehicle(2006, "BWY 218", null)]);

        var none = await router.CallAsync(Tenant, "fake_gps_tool", Args(("vehicle", "XYZ 1")), default);
        var many = await router.CallAsync(Tenant, "fake_gps_tool", Args(("vehicle", "BWY")), default);

        none.Error.Should().Contain("No vehicle matches 'XYZ 1'");
        many.Error.Should().Contain("More than one vehicle").And.Contain("BWY 218");
        fake.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Router_refuses_a_vehicle_outside_the_users_fleet_view()
    {
        var fake = new FakeTool("fake_gps_tool");
        var (router, _, tracker) = CreateRouter(fake);

        var result = await router.CallAsync(Tenant, "fake_gps_tool", Args(("vehicleId", 4444L)), default);

        result.Success.Should().BeFalse();
        result.Error.Should().Contain("not in your fleet view");
        fake.Calls.Should().BeEmpty();
        tracker.VehicleIds.Should().BeEmpty();
    }

    [Fact]
    public async Task Router_refuses_a_turn_for_another_tenant_than_the_login()
    {
        var fake = new FakeTool("fake_gps_tool");
        var (router, _, _) = CreateRouter(fake);

        var result = await router.CallAsync(Tenant + 1, "fake_gps_tool", Args(("vehicleId", 2005L)), default);

        result.Success.Should().BeFalse();
        fake.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Router_uses_the_page_vehicle_only_when_the_tool_needs_one()
    {
        var needs = new FakeTool("needs_vehicle", requiresVehicle: true);
        var optional = new FakeTool("optional_vehicle");
        var prefs = new AiTurnPreferences();
        prefs.Apply("en", "GPS tracking · History", 2005);
        var (router, _, _) = CreateRouter([needs, optional], prefs);

        (await router.CallAsync(Tenant, "needs_vehicle", Args(), default)).Success.Should().BeTrue();
        (await router.CallAsync(Tenant, "optional_vehicle", Args(), default)).Success.Should().BeTrue();

        needs.Calls.Single().VehicleId.Should().Be(2005);
        optional.Calls.Single().VehicleId.Should().BeNull("a fleet-wide question on a vehicle page stays fleet-wide");

        var (noPage, _, _) = CreateRouter([new FakeTool("needs_vehicle", requiresVehicle: true)], new AiTurnPreferences());
        (await noPage.CallAsync(Tenant, "needs_vehicle", Args(), default)).Error.Should().Contain("Which vehicle");
    }

    [Fact]
    public async Task Router_hides_and_refuses_tools_the_user_has_no_permission_for()
    {
        var fake = new FakeTool("fake_gps_tool");
        var (router, _, _) = CreateRouter([fake], permissions: []);

        router.GetDefinitions().Should().BeEmpty();
        var result = await router.CallAsync(Tenant, "fake_gps_tool", Args(("vehicleId", 2005L)), default);
        result.Error.Should().Contain("GPS.View");
        fake.Calls.Should().BeEmpty();
    }

    // ---------- tools ----------

    [Fact]
    public async Task Alerts_tool_counts_by_type_and_drops_command_noise()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetGpsAlertEventsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsAlertEventDto>>.SuccessResponse(
            [
                Event("ignition_on"), Event("ignition_on"), Event("ignitionOff"),
                Event("low_battery"), Event("command_result"), Event("online")
            ]));
        var tool = new VehicleAlertsTool(mediator.Object, Clock(), new AiTurnVehicleTracker());

        var result = await tool.ExecuteAsync(new AiToolExecutionContext(Tenant, 1, VehicleId: 2005), Args());

        result.Success.Should().BeTrue();
        var json = AiCallableToolRouter.Serialize(result);
        json.Should().Contain("\"total\":4");
        json.Should().Contain("\"type\":\"ignition_on\",\"label\":\"Ignition turned ON\",\"count\":2");
        json.Should().NotContain("command_result");
        mediator.Verify(m => m.Send(It.Is<GetGpsAlertEventsQuery>(q => q.VehicleId == 2005), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Stops_and_day_summary_add_up_idling_from_the_activity_report()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetVehicleActivityReportQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<VehicleActivityReportDto>.SuccessResponse(Report(
                Stop(30, idling: 5), Stop(45, idling: 0), Stop(10, idling: 7, ongoing: true))));
        mediator.Setup(m => m.Send(It.IsAny<GetGpsLiveFleetQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse([Live(2005)]));
        var user = new Mock<ICurrentUserService>();

        var stops = await new VehicleStopsTool(mediator.Object, Clock(), new AiTurnVehicleTracker())
            .ExecuteAsync(new AiToolExecutionContext(Tenant, 1, VehicleId: 2005), Args());
        var day = await new VehicleDaySummaryTool(mediator.Object, new AiFleetSnapshot(mediator.Object), Clock(), user.Object, new AiTurnVehicleTracker())
            .ExecuteAsync(new AiToolExecutionContext(Tenant, 1, VehicleId: 2005), Args());

        var stopsJson = AiCallableToolRouter.Serialize(stops);
        stopsJson.Should().Contain("\"totalIdlingMinutes\":12").And.Contain("\"left\":\"still there\"");
        var dayJson = AiCallableToolRouter.Serialize(day);
        dayJson.Should().Contain("\"idlingMinutes\":12").And.Contain("\"stops\":3");
        dayJson.Should().Contain("not reported by this tracker");
        dayJson.Should().Contain("\"alerts\":null", "a user without Gps.AlertView gets no alert count");
    }

    [Fact]
    public void Device_health_lists_the_problems_of_a_tracker()
    {
        var now = new DateTime(2026, 11, 30, 16, 40, 0, DateTimeKind.Utc);
        var offline = Live(1, lastUpdate: now.AddHours(-5)) with { AlarmType = "lowBattery" };
        var none = Live(2) with { HasGpsDevice = false, LastUpdated = null };

        var a = DeviceHealthTool.Describe(offline, Karachi, now, 30);
        var b = DeviceHealthTool.Describe(none, Karachi, now, 30);

        a.status.Should().Be(AiVehicleStatus.Offline);
        a.lastSeenAgo.Should().Be("5 h ago");
        a.problems.Should().Contain(p => p.StartsWith("offline")).And.Contain("alarm: lowBattery");
        b.problems.Should().Equal("no tracker");
    }

    [Fact]
    public async Task Nearest_vehicles_sort_by_straight_line_km_and_skip_vehicles_without_a_fix()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetGpsLiveFleetQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse(
            [
                Live(1, plate: "FAR 1", lat: 31.52, lng: 74.35),   // Lahore
                Live(2, plate: "NEAR 2", lat: 32.26, lng: 74.66),  // Pasrur
                Live(3, plate: "NOFIX 3") with { Latitude = null, Longitude = null }
            ]));
        var tracker = new AiTurnVehicleTracker();
        var tool = new NearestVehiclesTool(new AiFleetSnapshot(mediator.Object), null!, Mock.Of<IAiVehicleResolver>(),
            Clock(), tracker, Options.Create(new GpsSettings()));

        var result = await tool.ExecuteAsync(new AiToolExecutionContext(Tenant, 1),
            Args(("latitude", 32.2615), ("longitude", 74.6613), ("limit", 5L)));

        var json = AiCallableToolRouter.Serialize(result);
        json.IndexOf("NEAR 2", StringComparison.Ordinal).Should().BeLessThan(json.IndexOf("FAR 1", StringComparison.Ordinal));
        json.Should().NotContain("NOFIX 3");
        tracker.VehicleIds.Should().Equal(2, 1);
    }

    [Fact]
    public void Place_search_reads_only_the_callers_geofences()
    {
        AiPlaceSearch.GeofenceSql.Should().Contain("g.TenantId = @TenantId").And.Contain("g.IsDeleted = 0");
    }

    // ---------- clock ----------

    [Fact]
    public void Range_defaults_to_today_so_far_and_a_bare_date_means_that_whole_day()
    {
        var now = new DateTime(2026, 11, 30, 11, 40, 0, DateTimeKind.Utc); // 16:40 in Karachi

        var (todayFrom, todayTo) = AiToolClock.ResolveRange(null, null, Karachi, now);
        todayFrom.Should().Be(new DateTime(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc));
        todayTo.Should().Be(now);

        var (dayFrom, dayTo) = AiToolClock.ResolveRange("2026-11-28", "2026-11-28", Karachi, now);
        dayFrom.Should().Be(new DateTime(2026, 11, 27, 19, 0, 0, DateTimeKind.Utc));
        dayTo.Should().Be(new DateTime(2026, 11, 28, 18, 59, 59, DateTimeKind.Utc));

        var (_, futureTo) = AiToolClock.ResolveRange("2026-11-30", "2026-12-05", Karachi, now);
        futureTo.Should().Be(now, "a range never ends after now");
    }

    // ---------- cards ----------

    [Fact]
    public void Card_has_status_and_the_three_buttons_with_their_params()
    {
        var now = new DateTime(2026, 11, 30, 16, 40, 0, DateTimeKind.Utc);
        var from = new DateTime(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);
        var card = AiAnswerCardBuilder.Build(Live(2005, lastUpdate: now.AddMinutes(-3)), now, 30, from, now);

        card.Status.Should().Be(AiVehicleStatus.Parked);
        card.Plate.Should().Be("BWY 217");
        card.Actions.Select(a => a.Route).Should().Equal("/gps-tracking/live", "/gps-tracking/history", "/gps-tracking/alerts", "/trips/new");
        var playback = card.Actions.Single(a => a.Kind == "playback").QueryParams;
        playback.Should().Contain("vehicleId", "2005").And.Contain("preset", "custom")
            .And.Contain("from", "2026-11-29T19:00:00Z").And.Contain("to", "2026-11-30T16:40:00Z");
    }

    [Fact]
    public async Task Cards_are_capped_at_three_and_skip_vehicles_outside_the_fleet_view()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetGpsLiveFleetQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse([Live(1), Live(2), Live(4), Live(5)]));
        var tracker = new AiTurnVehicleTracker();
        foreach (var id in new[] { 1, 2, 3, 4, 5 })
            tracker.Add(id);
        var builder = new AiAnswerCardBuilder(tracker, new AiFleetSnapshot(mediator.Object), Clock(),
            TenantContext(), Options.Create(new GpsSettings()), NullLogger<AiAnswerCardBuilder>.Instance);

        var cards = await builder.BuildAsync(Tenant, default);
        cards!.Select(c => c.VehicleId).Should().Equal(1, 2);
        (await builder.BuildAsync(Tenant + 1, default)).Should().BeNull();
        (await new AiAnswerCardBuilder(new AiTurnVehicleTracker(), new AiFleetSnapshot(mediator.Object), Clock(),
            TenantContext(), Options.Create(new GpsSettings()), NullLogger<AiAnswerCardBuilder>.Instance)
            .BuildAsync(Tenant, default)).Should().BeNull("no vehicle lookup, no card");
    }

    [Fact]
    public void Card_carries_the_model_the_driver_and_an_assign_trip_button()
    {
        var now = new DateTime(2026, 12, 1, 5, 56, 0, DateTimeKind.Utc);
        var v = Live(2005, lastUpdate: now.AddMinutes(-1)) with { DriverId = 41, DriverName = " Ahmed Khan ", DriverPhone = "03001234567" };

        var card = AiAnswerCardBuilder.Build(v, now, 30, now.AddHours(-5), now, "Toyota Hiace 2022");

        card.Model.Should().Be("Toyota Hiace 2022");
        card.DriverId.Should().Be(41);
        card.DriverName.Should().Be("Ahmed Khan");
        card.DriverPhone.Should().Be("03001234567");
        var assign = card.Actions.Single(a => a.Kind == "assign_trip");
        assign.Label.Should().Be("Assign trip");
        assign.QueryParams.Should().Contain("vehicleId", "2005").And.Contain("driverId", "41");
    }

    [Fact]
    public void Card_without_a_driver_leaves_the_driver_out_of_assign_trip()
    {
        var now = DateTime.UtcNow;
        var card = AiAnswerCardBuilder.Build(Live(2005), now, 30, now.AddHours(-1), now);

        card.DriverName.Should().BeNull();
        card.DriverPhone.Should().BeNull();
        card.Model.Should().BeNull();
        card.Actions.Single(a => a.Kind == "assign_trip").QueryParams.Should().NotContainKey("driverId");
    }

    [Theory]
    [InlineData("Toyota", "Hiace", 2022, "Toyota Hiace 2022")]
    [InlineData("Toyota", "Toyota Hiace", 2022, "Toyota Hiace 2022")]
    [InlineData(null, "Hiace", null, "Hiace")]
    [InlineData(" Suzuki ", null, 2019, "Suzuki 2019")]
    [InlineData(null, " ", 0, null)]
    public void Model_label_joins_make_model_and_year(string? make, string? model, int? year, string? expected)
        => AiFleetSnapshot.ModelLabel(make, model, year).Should().Be(expected);

    [Fact]
    public async Task Model_is_read_with_the_login_tenant_and_only_for_vehicles_in_the_fleet_view()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetGpsLiveFleetQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse([Live(2005)]));
        mediator.Setup(m => m.Send(It.IsAny<GetVehicleByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<VehicleDto>.SuccessResponse(VehicleWithModel()));
        var fleet = new AiFleetSnapshot(mediator.Object);

        (await fleet.ModelLabelAsync(2005, default)).Should().Be("Toyota Hiace 2022");
        // Another tenant's vehicle is not on this caller's roster: nothing is read for it.
        (await fleet.ModelLabelAsync(9999, default)).Should().BeNull();

        mediator.Verify(m => m.Send(It.Is<GetVehicleByIdQuery>(q => q.Id == 9999), It.IsAny<CancellationToken>()), Times.Never);
        mediator.Verify(m => m.Send(It.Is<GetVehicleByIdQuery>(q => q.TenantId != null), It.IsAny<CancellationToken>()), Times.Never,
            "the tenant comes from the login, never from the AI turn");
    }

    [Fact]
    public async Task Builder_puts_the_model_on_the_card()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetGpsLiveFleetQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse([Live(2005)]));
        mediator.Setup(m => m.Send(It.IsAny<GetVehicleByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<VehicleDto>.SuccessResponse(VehicleWithModel()));
        var tracker = new AiTurnVehicleTracker();
        tracker.Add(2005);
        var builder = new AiAnswerCardBuilder(tracker, new AiFleetSnapshot(mediator.Object), Clock(),
            TenantContext(), Options.Create(new GpsSettings()), NullLogger<AiAnswerCardBuilder>.Instance);

        var cards = await builder.BuildAsync(Tenant, default);

        cards!.Single().Model.Should().Be("Toyota Hiace 2022");
    }

    // ---------- helpers ----------

    private static VehicleDto VehicleWithModel()
        => new(
            Id: 2005, Name: "Vehicle 2005", RegistrationNumber: "BWY 217",
            VehicleCode: null, VIN: null, Make: "Toyota", Model: "Hiace", Year: 2022,
            Color: null, VehicleType: "Van", SeatingCapacity: 14,
            FuelAverage: 10m, FuelType: SheikhTravelSystem.Domain.Enums.FuelType.Diesel, EngineNo: null, ChassisNo: null,
            CurrentMileage: 0m, InsuranceExpiryDate: null,
            GpsDeviceId: null, PurchaseDate: null, PurchasePrice: null, PurchaseCurrencyCode: null,
            BranchId: null, DepartmentId: null,
            Status: SheikhTravelSystem.Domain.Enums.VehicleStatus.Available, IsActive: true,
            CreatedAt: DateTime.UtcNow, UpdatedAt: null);

    private static (AiCallableToolRouter Router, Mock<IAiVehicleResolver> Resolver, AiTurnVehicleTracker Tracker)
        CreateRouter(FakeTool tool) => CreateRouter([tool]);

    private static (AiCallableToolRouter Router, Mock<IAiVehicleResolver> Resolver, AiTurnVehicleTracker Tracker) CreateRouter(
        IReadOnlyList<FakeTool> tools,
        AiTurnPreferences? prefs = null,
        string[]? permissions = null)
    {
        var granted = permissions ?? ["GPS.View"];
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(u => u.UserId).Returns(11);
        user.Setup(u => u.HasPermission(It.IsAny<string>())).Returns<string>(p => granted.Contains(p));

        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetGpsLiveFleetQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse([Live(2005), Live(2006)]));

        var resolver = new Mock<IAiVehicleResolver>();
        resolver.Setup(r => r.ResolveAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var tracker = new AiTurnVehicleTracker();

        var router = new AiCallableToolRouter(
            tools,
            user.Object,
            TenantContext(),
            prefs ?? new AiTurnPreferences(),
            resolver.Object,
            new AiFleetSnapshot(mediator.Object),
            tracker,
            Mock.Of<IMcpToolExecutionLogger>(),
            new McpExecutionAmbient(),
            NullLogger<AiCallableToolRouter>.Instance);
        return (router, resolver, tracker);
    }

    private static ITenantContext TenantContext()
    {
        var tc = new Mock<ITenantContext>();
        tc.SetupGet(t => t.TenantId).Returns(Tenant);
        return tc.Object;
    }

    private static AiToolClock Clock()
    {
        var tz = new Mock<ITenantTimeZoneResolver>();
        tz.SetupGet(t => t.DefaultTimeZoneId).Returns("Asia/Karachi");
        tz.Setup(t => t.GetTenantTimeZoneIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync("Asia/Karachi");
        return new AiToolClock(TenantContext(), tz.Object);
    }

    private static TimeZoneInfo TenantTimeZoneHelper_Karachi()
        => SheikhTravelSystem.Application.Features.GpsTracking.Services.TenantTimeZoneHelper.Resolve("Asia/Karachi", "Asia/Karachi");

    private static IReadOnlyDictionary<string, object?> Args(params (string Key, object? Value)[] pairs)
        => pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

    private static GpsLiveFleetVehicleDto Live(
        int id, string? plate = null, double? lat = 32.2615, double? lng = 74.6613, DateTime? lastUpdate = null)
        => new(id, $"Vehicle {id}", plate ?? (id == 2005 ? "BWY 217" : $"PLT {id}"), "Car", 1, null, null, null,
            HasGpsDevice: true, lat, lng, lastUpdate ?? DateTime.UtcNow.AddMinutes(-2), Speed: 0m, Ignition: false,
            Heading: null, FuelLevel: null, BatteryLevel: null, GsmSignal: null, TotalDistanceKm: null,
            Address: "Pasrur, Punjab", AlarmType: null, Temperature: null, FuelConsumptionRateLph: null,
            ObdFuelUsedLiters: null, ObdOdometerKm: null, BookingId: null, Imei: null, TrackerName: null, RelayOutput: null);

    private static GpsAlertEventDto Event(string type)
        => new() { VehicleId = 2005, RegistrationNumber = "BWY 217", EventType = type, Message = type, Timestamp = DateTime.UtcNow.AddHours(-1) };

    private static ReportStopDto Stop(int minutes, int idling, bool ongoing = false)
    {
        var arrived = DateTime.UtcNow.AddHours(-3);
        return new ReportStopDto(
            new ReportPlaceDto(32.26, 74.66, null, "Pasrur, Punjab"),
            arrived, arrived.AddMinutes(minutes), minutes, false, ongoing,
            idling > 0 ? new ReportIdlingDto(idling, arrived, arrived.AddMinutes(idling)) : null);
    }

    private static VehicleActivityReportDto Report(params ReportStopDto[] stops)
        => new(
            DateTime.UtcNow.AddDays(-1), DateTime.UtcNow, "Asia/Karachi", DateTime.UtcNow,
            new ReportVehicleDto(2005, "Vehicle 2005", "BWY 217", null, null, null, null),
            new ReportSummaryDto(42.4m, 42.4m, 95, 600, 3, 3m, 88m, null, 1, 80m, true, null, null,
                DateTime.UtcNow.AddHours(-10), DateTime.UtcNow.AddHours(-1), 500, 1, null, null, 5, 0.5m, 0, 5m),
            [], null!, null!, [], [], stops, [], [], 0, null);

    private static AiProviderChatResult Ok(string content) =>
        new(true, content, "DeepInfra", "m", PromptTokens: 1, CompletionTokens: 1);

    private static AiProviderChatResult OkTools(params AiToolCallDto[] calls) =>
        new(true, string.Empty, "DeepInfra", "m", PromptTokens: 1, CompletionTokens: 1, ToolCalls: calls);

    private sealed class FakeTool(string name, bool requiresVehicle = false) : IAiCallableTool
    {
        public List<AiToolExecutionContext> Calls { get; } = [];
        public string Name => name;
        public string Description => "fake";
        public object ParametersSchema => new { type = "object" };
        public string RequiredPermission => "GPS.View";
        public bool TakesVehicle => true;
        public bool RequiresVehicle => requiresVehicle;

        public Task<AiToolExecutionResult> ExecuteAsync(
            AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
        {
            Calls.Add(context);
            return Task.FromResult(new AiToolExecutionResult(Name, true, "ok", new { ok = true }));
        }
    }
}
