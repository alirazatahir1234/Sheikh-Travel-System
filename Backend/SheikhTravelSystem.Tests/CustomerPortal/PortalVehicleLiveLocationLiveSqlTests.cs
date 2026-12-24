using System.Data;
using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.CustomerPortal;

/// <summary>
/// The speed and position time on the customer portal's booking tracking, on a real SQL Server. Makes its
/// own throwaway database holding only the columns the query reads (no application migration runs) and
/// drops it afterwards. Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
public sealed class PortalVehicleLiveLocationLiveSqlTests : IAsyncLifetime
{
    private const int MyTenant = 1;
    private const int OtherTenant = 2;
    private const int MyVehicle = 10;
    private const int OtherVehicle = 20;
    private static readonly DateTime T0 = new(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _database = $"SheikhGoPortalLocation_{Guid.NewGuid():N}";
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

        // Column names and types as in GpsSchemaMigration, TenantSchemaMigration and GpsPositionQualityMigration.
        await ExecuteAsync("""
            CREATE TABLE Vehicles (Id INT PRIMARY KEY, TenantId INT NOT NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE VehicleCurrentLocation (
                VehicleId INT PRIMARY KEY, Latitude FLOAT NOT NULL, Longitude FLOAT NOT NULL,
                Speed DECIMAL(10,2) NULL, LastUpdate DATETIME2 NOT NULL);
            CREATE TABLE GpsPositions (
                Id BIGINT IDENTITY(1,1) PRIMARY KEY, TenantId INT NOT NULL, VehicleId INT NOT NULL,
                RecordedAt DATETIME2 NOT NULL, GpsQualityCode NVARCHAR(32) NULL);

            INSERT INTO Vehicles (Id, TenantId) VALUES (10, 1), (20, 2);
            """);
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

    private Task CurrentAsync(int vehicleId, DateTime lastUpdate, decimal? speed = 42.5m)
        => ExecuteAsync("""
            INSERT INTO VehicleCurrentLocation (VehicleId, Latitude, Longitude, Speed, LastUpdate)
            VALUES (@vehicleId, 31.50, 74.35, @speed, @lastUpdate)
            """, new { vehicleId, speed, lastUpdate });

    private Task FixAsync(int tenantId, int vehicleId, DateTime recordedAt, string? quality = null)
        => ExecuteAsync("""
            INSERT INTO GpsPositions (TenantId, VehicleId, RecordedAt, GpsQualityCode)
            VALUES (@tenantId, @vehicleId, @recordedAt, @quality)
            """, new { tenantId, vehicleId, recordedAt, quality });

    [TravelLiveSqlFact]
    public async Task Own_vehicle_returns_its_speed_and_the_time_of_its_newest_fix_in_utc()
    {
        await CurrentAsync(MyVehicle, T0);
        await FixAsync(MyTenant, MyVehicle, T0.AddMinutes(-1));
        await FixAsync(MyTenant, MyVehicle, T0);

        var live = await _repository.GetVehicleLiveLocationAsync(MyTenant, MyVehicle);

        live.Should().Be(new PortalVehicleLiveLocation(42.5m, T0));
        live!.UpdatedAt.Kind.Should().Be(DateTimeKind.Utc, "the portal would otherwise read it as local time");
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_vehicle_returns_nothing()
    {
        await CurrentAsync(OtherVehicle, T0);
        await FixAsync(OtherTenant, OtherVehicle, T0);

        (await _repository.GetVehicleLiveLocationAsync(MyTenant, OtherVehicle)).Should().BeNull();
        (await _repository.GetVehicleLiveLocationAsync(OtherTenant, OtherVehicle))
            .Should().NotBeNull("its own company sees it");
    }

    [TravelLiveSqlFact]
    public async Task A_vehicle_whose_only_fixes_belong_to_its_former_company_returns_nothing()
    {
        await CurrentAsync(MyVehicle, T0);
        await FixAsync(OtherTenant, MyVehicle, T0);

        (await _repository.GetVehicleLiveLocationAsync(MyTenant, MyVehicle)).Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task A_deleted_vehicle_returns_nothing()
    {
        await CurrentAsync(MyVehicle, T0);
        await FixAsync(MyTenant, MyVehicle, T0);
        await ExecuteAsync("UPDATE Vehicles SET IsDeleted = 1 WHERE Id = @MyVehicle", new { MyVehicle });

        (await _repository.GetVehicleLiveLocationAsync(MyTenant, MyVehicle)).Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task Keep_alives_do_not_make_an_old_position_look_new()
    {
        // The tracker stayed in contact for an hour without a new fix, and reported no speed.
        await CurrentAsync(MyVehicle, T0.AddHours(1), speed: null);
        await FixAsync(MyTenant, MyVehicle, T0);

        (await _repository.GetVehicleLiveLocationAsync(MyTenant, MyVehicle))
            .Should().Be(new PortalVehicleLiveLocation(null, T0));
    }

    [TravelLiveSqlFact]
    public async Task A_refused_jump_or_a_fix_stamped_in_the_future_does_not_set_the_time()
    {
        await CurrentAsync(MyVehicle, T0.AddMinutes(10));
        await FixAsync(MyTenant, MyVehicle, T0);
        await FixAsync(MyTenant, MyVehicle, T0.AddMinutes(5), "impossible_teleport");
        await FixAsync(MyTenant, MyVehicle, T0.AddYears(3));

        (await _repository.GetVehicleLiveLocationAsync(MyTenant, MyVehicle))!.UpdatedAt.Should().Be(T0);
    }
}
