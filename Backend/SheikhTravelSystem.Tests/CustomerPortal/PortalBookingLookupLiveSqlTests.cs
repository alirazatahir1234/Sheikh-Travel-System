using System.Data;
using System.Security.Claims;
using Dapper;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CustomerPortal.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Infrastructure.SignalR;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.CustomerPortal;

/// <summary>
/// Portal booking tracking and cancel, run through their real handlers on a real SQL Server. Both start with
/// a booking lookup that used to come back empty for a booking that exists, which no mocked test can show.
/// Makes its own throwaway database (no application migration runs) and drops it afterwards.
/// Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
public sealed class PortalBookingLookupLiveSqlTests : IAsyncLifetime
{
    private const int MyTenant = 1;
    private const int OtherTenant = 2;
    private const string MyPhone = "03000000001";
    private const string OtherPhone = "03000000002";
    private static readonly DateTime FixTime = new(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _database = $"SheikhGoPortalBooking_{Guid.NewGuid():N}";
    private readonly string? _server = Environment.GetEnvironmentVariable(TravelLiveSqlFactAttribute.ConnectionEnv);
    private CustomerPortalRepository _repository = null!;

    private sealed class Factory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => new SqlConnection(connectionString);
    }

    private string ConnectionString => new SqlConnectionStringBuilder(_server) { InitialCatalog = _database }.ConnectionString;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_server)) return;

        await using (var server = new SqlConnection(_server))
            await server.ExecuteAsync($"CREATE DATABASE [{_database}]");

        // Only the columns the portal queries read, typed as in CompleteSchema.sql and the GPS migrations.
        await ExecuteAsync("""
            CREATE TABLE Customers (Id INT PRIMARY KEY, TenantId INT NOT NULL, Phone NVARCHAR(20) NOT NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE Drivers (Id INT PRIMARY KEY, TenantId INT NOT NULL, Phone NVARCHAR(20) NULL);
            CREATE TABLE Vehicles (Id INT PRIMARY KEY, TenantId INT NOT NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE Bookings (
                Id INT PRIMARY KEY, TenantId INT NOT NULL, CustomerId INT NOT NULL, VehicleId INT NULL, DriverId INT NULL,
                PickupTime DATETIME2 NOT NULL, Status INT NOT NULL, UpdatedAt DATETIME2 NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE VehicleCurrentLocation (
                VehicleId INT PRIMARY KEY, Speed DECIMAL(10,2) NULL, LastUpdate DATETIME2 NOT NULL);
            CREATE TABLE GpsPositions (
                Id BIGINT IDENTITY(1,1) PRIMARY KEY, TenantId INT NOT NULL, VehicleId INT NOT NULL,
                RecordedAt DATETIME2 NOT NULL, GpsQualityCode NVARCHAR(32) NULL);

            INSERT INTO Customers (Id, TenantId, Phone) VALUES (1, 1, @MyPhone), (2, 2, @OtherPhone);
            INSERT INTO Drivers (Id, TenantId, Phone) VALUES (7, 1, N'03001234567');
            INSERT INTO Vehicles (Id, TenantId) VALUES (10, 1), (20, 2);
            INSERT INTO VehicleCurrentLocation (VehicleId, Speed, LastUpdate) VALUES (10, 42.5, @FixTime);
            INSERT INTO GpsPositions (TenantId, VehicleId, RecordedAt) VALUES (1, 10, @FixTime);
            """, new { MyPhone, OtherPhone, FixTime });
        _repository = new CustomerPortalRepository(new Factory(ConnectionString));
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_server)) return;

        SqlConnection.ClearAllPools();
        await using var server = new SqlConnection(_server);
        await server.ExecuteAsync(
            $"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]");
    }

    private async Task ExecuteAsync(string sql, object? args = null)
    {
        await using var db = new SqlConnection(ConnectionString);
        await db.ExecuteAsync(sql, args);
    }

    private async Task<BookingStatus> StatusAsync(int bookingId)
    {
        await using var db = new SqlConnection(ConnectionString);
        return (BookingStatus)await db.ExecuteScalarAsync<int>("SELECT Status FROM Bookings WHERE Id = @bookingId", new { bookingId });
    }

    private Task BookingAsync(int id, int tenantId, BookingStatus status, int? vehicleId, DateTime? pickup = null)
        => ExecuteAsync("""
            INSERT INTO Bookings (Id, TenantId, CustomerId, VehicleId, DriverId, PickupTime, Status)
            VALUES (@id, @tenantId, @tenantId, @vehicleId, 7, @pickup, @status)
            """, new { id, tenantId, vehicleId, pickup = pickup ?? DateTime.UtcNow.AddHours(5), status = (int)status });

    private static ITenantContext Tenant(int tenantId)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(tenantId);
        return tenant.Object;
    }

    private Task<ApiResponse<bool>> CancelAsync(int tenantId, int bookingId, string phone)
        => new CancelPortalBookingCommandHandler(_repository, Tenant(tenantId))
            .Handle(new CancelPortalBookingCommand(bookingId, phone), CancellationToken.None);

    [TravelLiveSqlFact]
    public async Task Tracking_loads_for_the_customers_own_started_booking()
    {
        await BookingAsync(5, MyTenant, BookingStatus.Started, vehicleId: 10);
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.Is<GetGpsEtaQuery>(q => q.BookingId == 5), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<GpsEtaDto>.SuccessResponse(
                new GpsEtaDto(5, 10, "Sample van", 3.2, 5, 31.50, 74.35, 31.52, 74.36)));

        var result = await new GetPortalBookingTrackingQueryHandler(_repository, Tenant(MyTenant), sender.Object)
            .Handle(new GetPortalBookingTrackingQuery(5, MyPhone), CancellationToken.None);

        result.Success.Should().BeTrue(result.Message);
        result.Data!.TrackingAvailable.Should().BeTrue();
        result.Data.BookingStatus.Should().Be(BookingStatus.Started);
        result.Data.SpeedKmh.Should().Be(42.5m);
        result.Data.LastUpdatedUtc.Should().Be(FixTime);
        result.Data.LastUpdatedUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        result.Data.DriverPhoneMasked.Should().Be("*******4567");
    }

    [TravelLiveSqlFact]
    public async Task Status_vehicle_and_pickup_come_back_for_the_companys_own_booking_only()
    {
        var pickup = new DateTime(2026, 12, 30, 9, 30, 0);
        await BookingAsync(5, MyTenant, BookingStatus.Confirmed, vehicleId: 10, pickup);
        await BookingAsync(6, MyTenant, BookingStatus.Pending, vehicleId: null, pickup);
        await BookingAsync(8, OtherTenant, BookingStatus.Started, vehicleId: 20, pickup);

        (await _repository.GetBookingStatusVehicleAsync(MyTenant, 5)).Should().Be(((int)BookingStatus.Confirmed, (int?)10, pickup));
        (await _repository.GetBookingStatusVehicleAsync(MyTenant, 6)).Should().Be(((int)BookingStatus.Pending, (int?)null, pickup));
        (await _repository.GetBookingStatusVehicleAsync(MyTenant, 8)).Should().BeNull("it is another company's booking");
        (await _repository.GetBookingStatusVehicleAsync(MyTenant, 999)).Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task Status_and_pickup_come_back_for_the_companys_own_booking_only()
    {
        var pickup = new DateTime(2026, 12, 30, 9, 30, 0);
        await BookingAsync(5, MyTenant, BookingStatus.Confirmed, vehicleId: 10, pickup);
        await BookingAsync(8, OtherTenant, BookingStatus.Confirmed, vehicleId: 20, pickup);
        await ExecuteAsync("""
            INSERT INTO Bookings (Id, TenantId, CustomerId, PickupTime, Status, IsDeleted) VALUES (9, 1, 1, @pickup, 2, 1)
            """, new { pickup });

        (await _repository.GetBookingStatusPickupAsync(MyTenant, 5)).Should().Be(((int)BookingStatus.Confirmed, pickup));
        (await _repository.GetBookingStatusPickupAsync(MyTenant, 8)).Should().BeNull("it is another company's booking");
        (await _repository.GetBookingStatusPickupAsync(MyTenant, 9)).Should().BeNull("it is deleted");
    }

    [TravelLiveSqlFact]
    public async Task A_customer_can_cancel_their_own_upcoming_booking()
    {
        await BookingAsync(5, MyTenant, BookingStatus.Confirmed, vehicleId: 10);

        (await CancelAsync(MyTenant, 5, MyPhone)).Success.Should().BeTrue();

        (await StatusAsync(5)).Should().Be(BookingStatus.Cancelled);
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_booking_a_started_one_and_a_past_one_are_not_cancelled()
    {
        await BookingAsync(5, MyTenant, BookingStatus.Started, vehicleId: 10);
        await BookingAsync(6, MyTenant, BookingStatus.Confirmed, vehicleId: 10, DateTime.UtcNow.AddHours(-2));
        await BookingAsync(8, OtherTenant, BookingStatus.Confirmed, vehicleId: 20);

        (await CancelAsync(MyTenant, 5, MyPhone)).Message.Should().Be("This booking can no longer be cancelled online.");
        (await CancelAsync(MyTenant, 6, MyPhone)).Message.Should().Be("Pickup time has passed; contact support to cancel.");
        (await CancelAsync(MyTenant, 8, OtherPhone)).Success.Should().BeFalse();

        (await StatusAsync(5)).Should().Be(BookingStatus.Started);
        (await StatusAsync(6)).Should().Be(BookingStatus.Confirmed);
        (await StatusAsync(8)).Should().Be(BookingStatus.Confirmed);
    }

    [TravelLiveSqlFact]
    public async Task Live_updates_reach_staff_for_their_company_and_a_customer_for_their_own_booking()
    {
        await BookingAsync(5, MyTenant, BookingStatus.Started, vehicleId: 10);
        await ExecuteAsync("""
            INSERT INTO Customers (Id, TenantId, Phone) VALUES (3, 1, N'03000000003');
            INSERT INTO Bookings (Id, TenantId, CustomerId, VehicleId, PickupTime, Status) VALUES (6, 1, 3, 10, SYSUTCDATETIME(), 3);
            """);
        var joined = new List<string>();
        var staff = Hub(joined, new Claim(ClaimTypes.Role, "Driver"));
        var customer = Hub(joined, new Claim(ClaimTypes.Role, "PortalCustomer"), new Claim("portal_phone", MyPhone));

        await staff.JoinVehicleGroup(10);
        await staff.JoinBookingGroup(6);
        await customer.JoinBookingGroup(5);
        await staff.Invoking(h => h.JoinVehicleGroup(20)).Should().ThrowAsync<HubException>("it is another company's vehicle");
        await customer.Invoking(h => h.JoinBookingGroup(6)).Should().ThrowAsync<HubException>("it is another customer's booking");
        await customer.Invoking(h => h.JoinVehicleGroup(10)).Should().ThrowAsync<HubException>();

        joined.Should().Equal(
            TrackingHub.VehicleGroup(MyTenant, 10), TrackingHub.BookingGroup(MyTenant, 6), TrackingHub.BookingGroup(MyTenant, 5));
    }

    private TrackingHub Hub(List<string> joined, params Claim[] claims)
    {
        var context = new Mock<HubCallerContext>();
        context.SetupGet(c => c.User).Returns(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("tenant_id", MyTenant.ToString()), .. claims], "test")));
        context.SetupGet(c => c.ConnectionId).Returns("c1");
        var groups = new Mock<IGroupManager>();
        groups.Setup(g => g.AddToGroupAsync("c1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string _, string group, CancellationToken _) => joined.Add(group)).Returns(Task.CompletedTask);
        return new TrackingHub(new Factory(ConnectionString), _repository) { Context = context.Object, Groups = groups.Object };
    }
}
