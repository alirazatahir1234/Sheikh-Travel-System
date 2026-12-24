using System.Data;
using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.WhatsApp.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.WhatsApp;

/// <summary>
/// The queries behind the customer tracking link on a real SQL Server. Makes its own throwaway
/// database holding only the columns they read (no application migration runs) and drops it afterwards.
/// Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
public sealed class PublicTrackingPositionLiveSqlTests : IAsyncLifetime
{
    private const int MyTenant = 1;
    private const int OtherTenant = 2;
    private static readonly DateTime T0 = new(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _database = $"SheikhGoTracking_{Guid.NewGuid():N}";
    private readonly string? _server = Environment.GetEnvironmentVariable(TravelLiveSqlFactAttribute.ConnectionEnv);
    private WhatsAppAutomationRepository _repository = null!;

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

        await ExecuteAsync("""
            CREATE TABLE Tenants (Id INT PRIMARY KEY, Name NVARCHAR(200) NOT NULL);
            CREATE TABLE PlatformSettings (
                Id INT IDENTITY(1,1) PRIMARY KEY, TenantId INT NOT NULL, Category NVARCHAR(64) NOT NULL,
                [Key] NVARCHAR(128) NOT NULL, Value NVARCHAR(MAX) NULL);
            CREATE TABLE Vehicles (
                Id INT PRIMARY KEY, TenantId INT NOT NULL, Name NVARCHAR(200) NOT NULL, Make NVARCHAR(100) NULL,
                Model NVARCHAR(100) NULL, RegistrationNumber NVARCHAR(50) NOT NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE Drivers (Id INT PRIMARY KEY, TenantId INT NOT NULL, FullName NVARCHAR(200) NOT NULL);
            CREATE TABLE Routes (Id INT PRIMARY KEY, TenantId INT NOT NULL, BasePrice DECIMAL(18,2) NOT NULL);
            CREATE TABLE Bookings (
                Id INT PRIMARY KEY, TenantId INT NOT NULL, RouteId INT NULL, TotalAmount DECIMAL(18,2) NOT NULL,
                IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE Trips (
                Id INT PRIMARY KEY, TenantId INT NOT NULL, TripNumber NVARCHAR(30) NOT NULL, BookingId INT NULL,
                RouteId INT NULL, TripType INT NOT NULL DEFAULT 2, PickupAddress NVARCHAR(500) NULL,
                PickupLatitude FLOAT NULL, PickupLongitude FLOAT NULL, DestinationAddress NVARCHAR(500) NULL,
                DestinationLatitude FLOAT NULL, DestinationLongitude FLOAT NULL, PlannedStart DATETIME2 NOT NULL,
                DriverId INT NULL, VehicleId INT NULL, Status INT NOT NULL, PlannedDistanceKm DECIMAL(18,2) NULL,
                ActualDistanceKm DECIMAL(18,2) NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE VehicleCurrentLocation (
                VehicleId INT PRIMARY KEY, Latitude FLOAT NOT NULL, Longitude FLOAT NOT NULL,
                Speed DECIMAL(10,2) NULL, Heading FLOAT NULL, LastUpdate DATETIME2 NOT NULL);
            CREATE TABLE GpsPositions (
                Id BIGINT IDENTITY(1,1) PRIMARY KEY, TenantId INT NOT NULL, VehicleId INT NOT NULL,
                RecordedAt DATETIME2 NOT NULL, GpsQualityCode NVARCHAR(32) NULL);

            INSERT INTO Tenants (Id, Name) VALUES (1, N'Sample Transport'), (2, N'Other Transport');
            INSERT INTO Vehicles (Id, TenantId, Name, Make, Model, RegistrationNumber) VALUES
                (10, 1, N'Own van', N'Own', N'Van', N'OWN-001'), (20, 2, N'Other van', N'Other', N'Van', N'OTHER-002');
            INSERT INTO Drivers (Id, TenantId, FullName) VALUES (30, 1, N'Own Driver'), (40, 2, N'Foreign Driver');
            INSERT INTO Trips (Id, TenantId, TripNumber, DriverId, VehicleId, Status, PlannedStart) VALUES
                (77, 1, N'TRP-77', 30, 10, 5, '2026-12-24T08:00:00'),
                (78, 1, N'TRP-78', 40, 20, 5, '2026-12-24T08:00:00');
            """);
        _repository = new WhatsAppAutomationRepository(new Factory(ConnectionString));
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

    private Task CurrentAsync(int vehicleId, double lat, DateTime lastUpdate, decimal? speed = 42.5m)
        => ExecuteAsync("""
            INSERT INTO VehicleCurrentLocation (VehicleId, Latitude, Longitude, Speed, Heading, LastUpdate)
            VALUES (@vehicleId, @lat, 74.35, @speed, 90, @lastUpdate)
            """, new { vehicleId, lat, speed, lastUpdate });

    private Task FixAsync(int tenantId, int vehicleId, DateTime recordedAt, string? quality = null)
        => ExecuteAsync("""
            INSERT INTO GpsPositions (TenantId, VehicleId, RecordedAt, GpsQualityCode)
            VALUES (@tenantId, @vehicleId, @recordedAt, @quality)
            """, new { tenantId, vehicleId, recordedAt, quality });

    [TravelLiveSqlFact]
    public async Task The_stored_position_comes_back_with_the_time_of_its_fix_in_utc()
    {
        await CurrentAsync(10, 31.50, T0);
        await FixAsync(MyTenant, 10, T0.AddMinutes(-1));
        await FixAsync(MyTenant, 10, T0);

        var position = await _repository.GetLastVehiclePositionAsync(MyTenant, 10);

        position.Should().Be(new TrackingPositionDto(31.50, 74.35, 90, 42.5, T0));
        position!.FixTime.Kind.Should().Be(DateTimeKind.Utc, "the page would otherwise read it as local time");
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_vehicle_returns_nothing()
    {
        await CurrentAsync(20, 31.50, T0);
        await FixAsync(OtherTenant, 20, T0);

        (await _repository.GetLastVehiclePositionAsync(MyTenant, 20)).Should().BeNull();
        (await _repository.GetLastVehiclePositionAsync(OtherTenant, 20)).Should().NotBeNull("its own company sees it");
    }

    [TravelLiveSqlFact]
    public async Task A_position_recorded_for_the_vehicles_former_company_returns_nothing()
    {
        await CurrentAsync(10, 31.50, T0);
        await FixAsync(OtherTenant, 10, T0);

        (await _repository.GetLastVehiclePositionAsync(MyTenant, 10)).Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task A_deleted_vehicle_returns_nothing()
    {
        await CurrentAsync(10, 31.50, T0);
        await FixAsync(MyTenant, 10, T0);
        await ExecuteAsync("UPDATE Vehicles SET IsDeleted = 1 WHERE Id = 10");

        (await _repository.GetLastVehiclePositionAsync(MyTenant, 10)).Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task Keep_alives_do_not_make_an_old_position_look_new()
    {
        // The tracker stayed in contact for an hour without a new fix.
        await CurrentAsync(10, 31.50, T0.AddHours(1), speed: null);
        await FixAsync(MyTenant, 10, T0);

        var position = await _repository.GetLastVehiclePositionAsync(MyTenant, 10);

        position!.FixTime.Should().Be(T0);
        position.SpeedKmh.Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task A_refused_jump_or_a_fix_stamped_in_the_future_does_not_set_the_time()
    {
        await CurrentAsync(10, 31.50, T0.AddMinutes(10));
        await FixAsync(MyTenant, 10, T0);
        await FixAsync(MyTenant, 10, T0.AddMinutes(5), "impossible_teleport");
        await FixAsync(MyTenant, 10, T0.AddYears(3));

        (await _repository.GetLastVehiclePositionAsync(MyTenant, 10))!.FixTime.Should().Be(T0);
    }

    [TravelLiveSqlFact]
    public async Task A_trip_shows_its_own_companys_vehicle_and_driver()
    {
        var trip = await _repository.GetTripSnapshotAsync(MyTenant, 77);

        trip!.PlateNumber.Should().Be("OWN-001");
        trip.VehicleDescription.Should().Be("Own Van");
        trip.DriverFirstName.Should().Be("Own");
    }

    [TravelLiveSqlFact]
    public async Task A_trip_pointing_at_another_companys_vehicle_and_driver_shows_neither()
    {
        var trip = await _repository.GetTripSnapshotAsync(MyTenant, 78);

        trip.Should().NotBeNull("the trip itself is this company's");
        trip!.TripNumber.Should().Be("TRP-78");
        trip.PlateNumber.Should().BeNull();
        trip.VehicleDescription.Should().BeNullOrEmpty();
        trip.DriverFirstName.Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task The_company_name_and_phone_are_the_links_own_company()
    {
        await ExecuteAsync("""
            INSERT INTO PlatformSettings (TenantId, Category, [Key], Value) VALUES
                (1, N'General', N'Phone', N' 0420000001 '),
                (2, N'General', N'Phone', N'  ');
            """);

        (await _repository.GetTrackingBrandAsync(MyTenant)).Should().Be(new TrackingBrandDto("Sample Transport", "0420000001"));
        (await _repository.GetTrackingBrandAsync(OtherTenant)).Should().Be(
            new TrackingBrandDto("Other Transport", null), "a blank phone is no phone, and no other company's phone");
    }
}
