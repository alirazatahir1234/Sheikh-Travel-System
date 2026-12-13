using System.Text.Json.Nodes;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.Ai;
using SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>
/// "BWY 217 kahan hai" failed because the model sent vehicleId=217 (the plate digits) and the
/// tool answered "Vehicle not found: Id=217". These cover the plate → id lookup, the error the
/// model now sees, local times, page vehicle and reply language.
/// </summary>
public class AiVehicleLookupTests
{
    private const int CallerTenant = 7;

    [Theory]
    [InlineData("BWY 217")]
    [InlineData("bwy-217")]
    [InlineData(" bwy_217 ")]
    [InlineData("BWY217")]
    public void Plates_compare_without_spaces_dashes_or_case(string typed)
        => AiVehicleResolver.NormalizePlate(typed).Should().Be("BWY217");

    [Fact]
    public async Task Named_vehicle_becomes_the_numeric_id_using_the_login_tenant()
    {
        var resolver = new Mock<IAiVehicleResolver>();
        resolver.Setup(r => r.ResolveAsync("BWY 217", CallerTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AiResolvedVehicle(2005, "BWY-217", "Hilux")]);

        // The model also tries to choose a tenant — the bridge strips it before resolving.
        var args = SheikhGoMcpBridge.BuildSafeArguments(CallerTenant, "get_live_positions",
            new Dictionary<string, object?> { ["vehicle"] = "BWY 217", ["tenantId"] = 99 });

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_live_positions", args, CallerTenant, resolver.Object, CancellationToken.None);

        error.Should().BeNull();
        args["vehicleId"].Should().Be(2005);
        args.Should().NotContainKey("vehicle");
        args["tenantId"].Should().Be(CallerTenant);
        resolver.Verify(r => r.ResolveAsync(It.IsAny<string>(), It.Is<int>(t => t != CallerTenant), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Plate_put_in_the_numeric_field_is_resolved_too()
    {
        var resolver = new Mock<IAiVehicleResolver>();
        resolver.Setup(r => r.ResolveAsync("BWY 217", CallerTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AiResolvedVehicle(2005, "BWY-217", null)]);
        var args = new Dictionary<string, object?> { ["vehicleId"] = "BWY 217" };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_vehicle_history", args, CallerTenant, resolver.Object, CancellationToken.None);

        error.Should().BeNull();
        args["vehicleId"].Should().Be(2005);
    }

    [Fact]
    public async Task Numeric_id_alone_is_passed_through_without_a_lookup()
    {
        var resolver = new Mock<IAiVehicleResolver>(MockBehavior.Strict);
        var args = new Dictionary<string, object?> { ["vehicleId"] = 2005L };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_live_positions", args, CallerTenant, resolver.Object, CancellationToken.None);

        error.Should().BeNull();
        args["vehicleId"].Should().Be(2005);
    }

    [Fact]
    public async Task No_match_tells_the_model_not_to_guess()
    {
        var resolver = new Mock<IAiVehicleResolver>();
        resolver.Setup(r => r.ResolveAsync(It.IsAny<string>(), CallerTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var args = new Dictionary<string, object?> { ["vehicle"] = "XYZ 999" };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_live_positions", args, CallerTenant, resolver.Object, CancellationToken.None);

        error.Should().Contain("No vehicle matches 'XYZ 999'");
        args.Should().NotContainKey("vehicleId");
    }

    [Theory]
    [InlineData("this vehicle")]
    [InlineData("This Vehicle.")]
    [InlineData("this gaari")]
    [InlineData("selected vehicle")]
    [InlineData("it")]
    [InlineData("is gaari")]
    public void Pointers_to_the_screen_are_not_plates(string text)
        => AiToolVehicleArguments.IsVehicleReference(text).Should().BeTrue();

    [Theory]
    [InlineData("BWY 217")]
    [InlineData("Hilux")]
    [InlineData("LEA-1")]
    [InlineData("")]
    [InlineData(null)]
    public void Real_plates_and_names_are_not_pointers(string? text)
        => AiToolVehicleArguments.IsVehicleReference(text).Should().BeFalse();

    [Fact]
    public async Task This_vehicle_uses_the_vehicle_selected_on_the_page_and_never_looks_it_up()
    {
        var resolver = new Mock<IAiVehicleResolver>(MockBehavior.Strict);
        var args = new Dictionary<string, object?> { ["vehicle"] = "this vehicle" };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_gps_trips", args, CallerTenant, resolver.Object, CancellationToken.None, pageVehicleId: 2005);

        error.Should().BeNull();
        args["vehicleId"].Should().Be(2005);
        args.Should().NotContainKey("vehicle");
    }

    [Fact]
    public async Task This_vehicle_without_a_page_vehicle_asks_for_the_plate_instead_of_no_match()
    {
        var resolver = new Mock<IAiVehicleResolver>(MockBehavior.Strict);
        var args = new Dictionary<string, object?> { ["vehicle"] = "this vehicle" };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_gps_trips", args, CallerTenant, resolver.Object, CancellationToken.None);

        error.Should().StartWith("Which vehicle?").And.NotContain("No vehicle matches");
        args.Should().NotContainKey("vehicleId");
    }

    [Fact]
    public async Task A_named_plate_still_wins_over_the_page_vehicle()
    {
        var resolver = new Mock<IAiVehicleResolver>();
        resolver.Setup(r => r.ResolveAsync("BWY 217", CallerTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AiResolvedVehicle(2005, "BWY-217", null)]);
        var args = new Dictionary<string, object?> { ["vehicle"] = "BWY 217" };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_gps_trips", args, CallerTenant, resolver.Object, CancellationToken.None, pageVehicleId: 9999);

        error.Should().BeNull();
        args["vehicleId"].Should().Be(2005);
    }

    [Fact]
    public async Task Several_matches_are_listed_so_the_model_asks_which_one()
    {
        var resolver = new Mock<IAiVehicleResolver>();
        resolver.Setup(r => r.ResolveAsync("Hilux", CallerTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AiResolvedVehicle(1, "LEA-1", "Hilux"), new AiResolvedVehicle(2, "LEB-2", "Hilux 2")]);
        var args = new Dictionary<string, object?> { ["vehicle"] = "Hilux" };

        var error = await AiToolVehicleArguments.ResolveAsync(
            "get_gps_trips", args, CallerTenant, resolver.Object, CancellationToken.None);

        error.Should().Contain("More than one vehicle").And.Contain("LEA-1").And.Contain("LEB-2").And.Contain("Ask the user");
    }

    [Fact]
    public void Vehicle_tools_get_an_optional_vehicle_argument_and_the_id_is_no_longer_required()
    {
        var schema = JsonNode.Parse("""
            {"type":"object","properties":{"tenantId":{"type":"integer"},"vehicleId":{"type":"integer"}},"required":["tenantId","vehicleId"]}
            """)!.AsObject();

        AiToolVehicleArguments.AugmentSchema("get_vehicle_history", schema);

        schema["properties"]!["vehicle"]!["type"]!.GetValue<string>().Should().Be("string");
        schema["required"]!.AsArray().Select(n => n!.GetValue<string>()).Should().NotContain("vehicleId");
    }

    [Fact]
    public void Resolver_sql_is_scoped_to_the_tenant()
    {
        var src = File.ReadAllText(Path.Combine(BackendRoot(),
            "SheikhTravelSystem.Infrastructure", "Services", "Ai", "Mcp", "AiVehicleResolver.cs"));

        src.Should().Contain("v.TenantId = @TenantId AND v.IsDeleted = 0");
        src.Should().Contain("d.TenantId = @TenantId", "tracker IMEI lookups must not reach another tenant's devices");
        src.Should().Contain("TenantId = tenantId", "the tenant parameter is the one the bridge passes from the login");
    }

    [Fact]
    public void Tool_error_now_carries_the_reason_to_the_model()
    {
        var text = AiMcpToolCallingLoop.BuildToolErrorForModel("Vehicle not found: Id=217, TenantId=1");
        text.Should().StartWith("TOOL_ERROR:").And.Contain("Vehicle not found: Id=217").And.Contain("Do not invent");
    }

    [Fact]
    public void Utc_tool_times_are_rewritten_to_pakistan_time()
    {
        var pkt = TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi");
        var json = """{"lastUpdate":"2026-11-30T11:40:29.000Z","note":"Zebra 2026 Z"}""";

        var local = AiToolTimestampLocalizer.Localize(json, pkt);

        local.Should().Contain("\"2026-11-30T16:40:29+05:00\"").And.Contain("Zebra 2026 Z");
    }

    [Fact]
    public void English_default_asks_for_the_users_own_language()
        => AiTurnPreferenceRules.BuildPromptBlock("en", null).Should()
            .Contain("same alphabet as the user's latest message")
            .And.Contain("Use Urdu script (اردو) only when the user wrote in Urdu script");

    [Fact]
    public void Page_vehicle_is_used_when_the_question_names_none()
    {
        var block = AiTurnPreferenceRules.BuildPromptBlock("en", "GPS tracking · History", 2005);
        block.Should().Contain("vehicle id 2005 selected");

        AiTurnPreferenceRules.BuildPromptBlock("en", null, 0).Should().NotContain("selected");
    }

    [Fact]
    public void Turn_preferences_keep_only_a_positive_page_vehicle()
    {
        var prefs = new AiTurnPreferences();
        prefs.Apply("en", "History", -3);
        prefs.PageVehicleId.Should().BeNull();
        prefs.Apply("en", "History", 2005);
        prefs.PageVehicleId.Should().Be(2005);
    }

    [Fact]
    public void Clock_block_gives_local_today_and_forbids_utc_labels()
    {
        var pkt = TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi");
        var block = AiTurnPreferenceRules.BuildClockBlock(new DateTime(2026, 11, 30, 16, 46, 0, DateTimeKind.Utc), pkt);

        block.Should().Contain("Now: 2026-11-30 21:46").And.Contain("UTC+05:00").And.Contain("never label them UTC");
    }

    private static string BackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(backend)) return backend;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Backend folder not found from test output directory.");
    }
}
