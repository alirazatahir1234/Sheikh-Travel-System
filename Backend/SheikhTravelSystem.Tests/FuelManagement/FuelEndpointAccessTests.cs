using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.Commands;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Application.Features.FuelManagement.Queries;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Infrastructure.Authentication;

namespace SheikhTravelSystem.Tests.FuelManagement;

/// <summary>
/// The fuel endpoints over HTTP: the real controller, the real permission policies and the real exception
/// middleware. Sensors and config used to answer 500 to everybody because their permissions had no policy.
/// </summary>
public class FuelEndpointAccessTests
{
    public static TheoryData<string, string, string> Endpoints => new()
    {
        { "GET", "/api/fuel/sensors", "FuelSensor.View" },
        { "POST", "/api/fuel/sensors", "FuelSensor.Manage" },
        { "PUT", "/api/fuel/sensors/7", "FuelSensor.Manage" },
        { "GET", "/api/fuel/config", "FuelConfig.Manage" },
        { "PUT", "/api/fuel/config", "FuelConfig.Manage" },
        { "GET", "/api/fuel/dashboard", "Fuel.View" },
        { "GET", "/api/fuel/fleet-status", "Fuel.View" },
        { "GET", "/api/fuel/vehicles/7/current", "Fuel.View" },
        { "GET", "/api/fuel/vehicles/7/history", "Fuel.View" },
        { "GET", "/api/fuel/refill-events", "Fuel.View" },
        { "GET", "/api/fuel/alerts", "Fuel.View" },
        { "GET", "/api/fuel/reports/consumption", "Fuel.View" },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Answers_200_to_a_user_who_holds_the_permission(string method, string path, string permission)
    {
        await using var api = await FuelApiHost.StartAsync(AnsweringSender());

        (await api.SendAsync(method, path, permission)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Answers_403_to_a_user_who_holds_every_fuel_permission_but_this_one(string method, string path, string permission)
    {
        var sender = new Mock<ISender>(MockBehavior.Strict);
        await using var api = await FuelApiHost.StartAsync(sender.Object);

        string[] others = ["Fuel.View", "Fuel.Create", "Fuel.Update", "FuelSensor.View", "FuelSensor.Manage", "FuelConfig.Manage"];
        var response = await api.SendAsync(method, path, others.Where(p => p != permission).ToArray());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        sender.VerifyNoOtherCalls();
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Answers_401_when_nobody_is_signed_in(string method, string path, string permission)
    {
        permission.Should().NotBeEmpty();
        await using var api = await FuelApiHost.StartAsync(new Mock<ISender>(MockBehavior.Strict).Object);

        (await api.SendAsync(method, path, signedIn: false)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Answers_402_when_the_company_did_not_buy_fleet()
    {
        var sender = new Mock<ISender>(MockBehavior.Strict);
        await using var api = await FuelApiHost.StartAsync(sender.Object, TenantModuleCatalog.CargoClearanceModuleCode);

        (await api.SendAsync("GET", "/api/fuel/dashboard", "Fuel.View")).StatusCode.Should().Be(HttpStatusCode.PaymentRequired);
        sender.VerifyNoOtherCalls();
    }

    private static ISender AnsweringSender()
    {
        var config = new FuelConfigDto(1, 1, 5m, 300, 5m, false, 2m, 90, 3, DateTime.UtcNow, null);
        var sender = new Mock<ISender>(MockBehavior.Strict);
        sender.Setup(s => s.Send(It.IsAny<GetFuelSensorsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<IReadOnlyList<FuelSensorDto>>.SuccessResponse([]));
        sender.Setup(s => s.Send(It.IsAny<RegisterFuelSensorCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<int>.SuccessResponse(7));
        sender.Setup(s => s.Send(It.Is<UpdateFuelSensorCommand>(c => c.Id == 7), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<bool>.SuccessResponse(true));
        sender.Setup(s => s.Send(It.IsAny<GetFuelConfigQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<FuelConfigDto>.SuccessResponse(config));
        sender.Setup(s => s.Send(It.IsAny<UpdateFuelConfigCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<FuelConfigDto>.SuccessResponse(config));
        sender.Setup(s => s.Send(It.IsAny<GetFuelDashboardQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<FuelDashboardDto>.SuccessResponse(new FuelDashboardDto(0, 0, 0, 0, 0, null, 0, 0)));
        sender.Setup(s => s.Send(It.IsAny<GetFleetFuelStatusQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<IReadOnlyList<VehicleFuelStatusDto>>.SuccessResponse([]));
        sender.Setup(s => s.Send(It.Is<GetVehicleFuelCurrentQuery>(q => q.VehicleId == 7), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<VehicleFuelStatusDto>.SuccessResponse(
                new VehicleFuelStatusDto(7, "Van", null, null, null, null, null, 0, null, null, null, null, null, "NoSensor")));
        sender.Setup(s => s.Send(It.Is<GetVehicleFuelHistoryQuery>(q => q.VehicleId == 7), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<IReadOnlyList<FuelReadingDto>>.SuccessResponse([]));
        sender.Setup(s => s.Send(It.IsAny<GetFuelRefillEventsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<IReadOnlyList<FuelRefillEventDto>>.SuccessResponse([]));
        sender.Setup(s => s.Send(It.IsAny<GetFuelTheftAlertsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<IReadOnlyList<FuelTheftAlertDto>>.SuccessResponse([]));
        sender.Setup(s => s.Send(It.IsAny<GetFuelConsumptionReportQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<IReadOnlyList<FuelConsumptionRecordDto>>.SuccessResponse([]));
        return sender.Object;
    }
}

/// <summary>
/// A small API on a free local port with the real controllers, policies and exception middleware. The caller
/// chooses what answers MediatR requests; sign-in is a test header that carries the permission claims, and the
/// company of the caller has bought <c>licensedModule</c>.
/// </summary>
internal sealed class FuelApiHost : IAsyncDisposable
{
    private const string PermissionsHeader = "X-Test-Permissions";

    private readonly WebApplication _app;
    private readonly HttpClient _client;

    private FuelApiHost(WebApplication app)
    {
        _app = app;
        _client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.Single()) };
    }

    public static async Task<FuelApiHost> StartAsync(ISender sender, string licensedModule = TenantModuleCatalog.FleetModuleCode)
    {
        // Empty builder: reads no appsettings file, so no real connection string can be picked up.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddLogging();
        builder.Services.AddRouting();
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(FuelManagementController).Assembly)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(null, allowIntegerValues: true)));
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderSignIn>("Test", null);
        builder.Services.AddAuthorization(PermissionPolicyRegistration.AddPermissionPolicies);
        builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        builder.Services.AddSingleton(sender);

        // RequireProduct on the controller asks for the caller's company and what it has bought.
        var modules = TenantModuleCatalog.WithProductRules([licensedModule]);
        var tenant = new Mock<ITenantContext>();
        tenant.SetupGet(t => t.TenantId).Returns(1);
        var entitlements = new Mock<IEntitlementService>();
        entitlements.Setup(e => e.GetAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new Entitlements(
            1, SubscriptionStatus.Active, AccessLevel.Full, modules, modules, new Dictionary<string, LimitUsage>(),
            null, null, true, "Test plan", 1, "v"));
        builder.Services.AddSingleton(tenant.Object);
        builder.Services.AddSingleton(entitlements.Object);

        var app = builder.Build();
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return new FuelApiHost(app);
    }

    public Task<HttpResponseMessage> SendAsync(string method, string path, params string[] permissions)
        => SendAsync(method, path, signedIn: true, permissions);

    public Task<HttpResponseMessage> SendAsync(string method, string path, bool signedIn, params string[] permissions)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (signedIn) request.Headers.Add(PermissionsHeader, string.Join(' ', permissions));
        if (method != "GET")
            request.Content = JsonContent.Create(new { vehicleId = 1, sensorType = "Analog", tankCapacityLiters = 60, refillThresholdLiters = 6 });
        return _client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private sealed class HeaderSignIn(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(PermissionsHeader, out var header))
                return Task.FromResult(AuthenticateResult.NoResult());

            var claims = header.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => new Claim("permission", p));
            var user = new ClaimsPrincipal(new ClaimsIdentity(claims.Append(new Claim("sub", "42")), Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(user, Scheme.Name)));
        }
    }
}
