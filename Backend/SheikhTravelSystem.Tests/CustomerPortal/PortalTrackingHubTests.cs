using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Authentication;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Tests.CustomerPortal;

/// <summary>
/// Which live-position groups each kind of token may join. A portal token carries the company id too, so the
/// hub must tell a customer apart from staff.
/// </summary>
public class PortalTrackingHubTests
{
    private const int Tenant = 3;
    private const string Phone = "03000000001";

    private readonly Mock<IGroupManager> _groups = new();
    private readonly Mock<IDbConnectionFactory> _db = new();
    private readonly Mock<ICustomerPortalRepository> _portal = new();

    private static ClaimsPrincipal Token(string role, params Claim[] more)
        => new(new ClaimsIdentity([new(ClaimTypes.Role, role), new("tenant_id", Tenant.ToString()), .. more], "test"));

    // The claims JwtTokenService.GeneratePortalAccessToken puts in a portal token.
    private static ClaimsPrincipal Customer()
        => Token("PortalCustomer", new("portal_phone", Phone), new("portal_customer_id", "7"));

    private TrackingHub Hub(ClaimsPrincipal user)
    {
        var context = new Mock<HubCallerContext>();
        context.SetupGet(c => c.User).Returns(user);
        context.SetupGet(c => c.ConnectionId).Returns("c1");
        return new TrackingHub(_db.Object, _portal.Object) { Context = context.Object, Groups = _groups.Object };
    }

    private void Booking(int id, BookingStatus status, DateTime pickup, bool owned = true)
    {
        _portal.Setup(r => r.CustomerOwnsBookingAsync(Tenant, id, Phone, 7, It.IsAny<CancellationToken>())).ReturnsAsync(owned);
        _portal.Setup(r => r.GetBookingStatusVehicleAsync(Tenant, id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(((int)status, (int?)10, pickup));
    }

    private void NothingJoined() => _groups.Verify(
        g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

    private void Joined(string group) => _groups.Verify(
        g => g.AddToGroupAsync("c1", group, It.IsAny<CancellationToken>()), Times.Once);

    [Fact]
    public async Task A_customer_cannot_join_the_companys_dispatchers_or_any_vehicle()
    {
        var hub = Hub(Customer());

        await hub.Invoking(h => h.JoinDispatcherGroup()).Should().ThrowAsync<HubException>();
        await hub.Invoking(h => h.JoinVehicleGroup(10)).Should().ThrowAsync<HubException>();
        await hub.Invoking(h => h.JoinCompanyDispatchers(Tenant, null)).Should().ThrowAsync<HubException>();

        NothingJoined();
    }

    [Fact]
    public async Task A_real_portal_token_is_recognised_as_a_customer()
    {
        const string secret = "unit-test-signing-key-that-is-long-enough-0123456789";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:Secret"] = secret, ["JwtSettings:Issuer"] = "test", ["JwtSettings:Audience"] = "test"
        }).Build();
        var token = new JwtTokenService(config).GeneratePortalAccessToken(Phone, "Sample Customer", Tenant, 7);

        // Read back by the same default handler the API's bearer authentication uses.
        var read = await new JwtBearerOptions().TokenHandlers.Single().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "test", ValidAudience = "test",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret))
        });
        read.IsValid.Should().BeTrue();
        var customer = new ClaimsPrincipal(read.ClaimsIdentity);
        Booking(5, BookingStatus.Started, DateTime.UtcNow);

        await Hub(customer).Invoking(h => h.JoinDispatcherGroup()).Should().ThrowAsync<HubException>();
        await Hub(customer).Invoking(h => h.JoinVehicleGroup(10)).Should().ThrowAsync<HubException>();
        NothingJoined();
        await Hub(customer).JoinBookingGroup(5);
        Joined(TrackingHub.BookingGroup(Tenant, 5));
    }

    [Theory]
    [InlineData(BookingStatus.Confirmed, 1)]
    [InlineData(BookingStatus.Started, -20)]
    public async Task A_customer_follows_their_own_booking_around_pickup_and_during_the_trip(BookingStatus status, int hoursToPickup)
    {
        Booking(5, status, DateTime.UtcNow.AddHours(hoursToPickup));

        await Hub(Customer()).JoinBookingGroup(5);

        Joined(TrackingHub.BookingGroup(Tenant, 5));
    }

    [Fact]
    public async Task A_customer_cannot_follow_someone_elses_booking_or_their_own_before_the_window()
    {
        Booking(5, BookingStatus.Confirmed, DateTime.UtcNow.AddDays(7));
        Booking(6, BookingStatus.Started, DateTime.UtcNow, owned: false);
        Booking(8, BookingStatus.Completed, DateTime.UtcNow);
        var hub = Hub(Customer());

        foreach (var bookingId in new[] { 5, 6, 8 })
            await hub.Invoking(h => h.JoinBookingGroup(bookingId)).Should().ThrowAsync<HubException>();

        NothingJoined();
    }

    [Theory]
    [InlineData("TENANT_ADMIN")]
    [InlineData("Driver")]
    public async Task Staff_and_drivers_keep_their_access(string role)
    {
        var hub = Hub(Token(role, new Claim("userId", "4")));

        await hub.JoinDispatcherGroup();
        Joined(TrackingHub.DispatcherGroup(Tenant));

        // Past the customer check they reach the company lookup, unchanged.
        _db.Setup(d => d.CreateConnection()).Throws(new InvalidOperationException("company lookup"));
        await hub.Invoking(h => h.JoinVehicleGroup(10)).Should().ThrowAsync<InvalidOperationException>().WithMessage("company lookup");
        await hub.Invoking(h => h.JoinBookingGroup(5)).Should().ThrowAsync<InvalidOperationException>().WithMessage("company lookup");
        _portal.VerifyNoOtherCalls();
    }
}
