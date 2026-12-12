using System.Data;
using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.Notifications;
using SheikhTravelSystem.Tests.Security.Sg01;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// The alert-SMS lookups must return nothing for another company's vehicle or user: a wrong match here
/// would send one company's vehicle position to another company's phone.
/// Runs the real SQL against a Development SQL Server. READ-ONLY (SELECT only). Opt-in, like the other
/// live-SQL tests (see <see cref="Sg01GpsIngestFactsLiveSqlTests"/>): without
/// SHEIKHGO_SG01_SQL_CONNECTION these are reported as SKIPPED, never as passed.
/// </summary>
public class AlertSmsTenantIsolationLiveSqlTests
{
    private const int NoSuchCompany = int.MaxValue - 7;

    private static string ConnectionString()
    {
        var cs = Environment.GetEnvironmentVariable(Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName);
        if (string.IsNullOrWhiteSpace(cs))
            Assert.Fail($"{Sg01GpsIngestFactsLiveSqlTests.RequireEnvName}=1 but {Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName} is not set.");
        return cs!;
    }

    [LiveSqlFact]
    public async Task UserPhones_are_returned_for_the_users_own_company_only()
    {
        var factory = new Factory(ConnectionString());
        using var connection = factory.CreateConnection();
        var user = await connection.QueryFirstOrDefaultAsync<(int Id, int TenantId)>(
            "SELECT TOP 1 Id, TenantId FROM Users WHERE IsDeleted = 0 AND TenantId IS NOT NULL AND Phone IS NOT NULL AND Phone <> '' ORDER BY Id");
        user.Id.Should().BeGreaterThan(0, "the live check needs one user with a phone number");

        var resolver = new NotificationRecipientResolver(factory);

        (await resolver.GetUserPhonesAsync([user.Id], user.TenantId)).Should().ContainKey(user.Id);
        (await resolver.GetUserPhonesAsync([user.Id], NoSuchCompany)).Should().BeEmpty();

        var otherCompany = await connection.ExecuteScalarAsync<int?>(
            "SELECT TOP 1 Id FROM Tenants WHERE Id <> @TenantId ORDER BY Id", new { user.TenantId });
        if (otherCompany is int other)
            (await resolver.GetUserPhonesAsync([user.Id], other)).Should().BeEmpty();
    }

    [LiveSqlFact]
    public async Task OwnerPhone_of_another_companys_vehicle_is_not_returned()
    {
        var factory = new Factory(ConnectionString());
        using var connection = factory.CreateConnection();
        var hasProfiles = await connection.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        var resolver = new NotificationRecipientResolver(factory);

        var vehicle = await connection.QueryFirstOrDefaultAsync<(int Id, int TenantId)>(
            "SELECT TOP 1 Id, TenantId FROM Vehicles WHERE IsDeleted = 0 AND TenantId IS NOT NULL ORDER BY Id");
        vehicle.Id.Should().BeGreaterThan(0, "the live check needs one vehicle");
        (await resolver.ResolveVehicleOwnerPhoneAsync(vehicle.Id, NoSuchCompany)).Should().BeNull();

        if (!hasProfiles)
            return;

        var profile = await connection.QueryFirstOrDefaultAsync<(int VehicleId, int TenantId)>(
            """
            SELECT TOP 1 VehicleId, TenantId FROM dbo.VehicleSecurityProfiles
            WHERE IsDeleted = 0 AND OwnerPhone IS NOT NULL AND OwnerPhone <> '' ORDER BY Id
            """);
        if (profile.VehicleId <= 0)
            return;

        (await resolver.ResolveVehicleOwnerPhoneAsync(profile.VehicleId, profile.TenantId)).Should().NotBeNullOrWhiteSpace();
        (await resolver.ResolveVehicleOwnerPhoneAsync(profile.VehicleId, NoSuchCompany)).Should().BeNull();
    }

    [LiveSqlFact]
    public async Task Sms_text_is_written_for_the_vehicles_own_company_only()
    {
        var factory = new Factory(ConnectionString());
        using var connection = factory.CreateConnection();
        var vehicle = await connection.QueryFirstOrDefaultAsync<(int Id, int TenantId)>(
            "SELECT TOP 1 Id, TenantId FROM Vehicles WHERE IsDeleted = 0 AND TenantId IS NOT NULL ORDER BY Id");
        vehicle.Id.Should().BeGreaterThan(0, "the live check needs one vehicle");

        var zones = new Mock<ITenantTimeZoneResolver>();
        zones.Setup(z => z.GetTenantTimeZoneAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeZoneInfo.Utc);
        var writer = new AlertSmsWriter(factory, zones.Object);
        var at = new DateTime(2026, 12, 12, 9, 32, 0, DateTimeKind.Utc);

        var own = await writer.ComposeForVehicleAsync(vehicle.TenantId, vehicle.Id, "Ignition ON", at);
        own.Should().StartWith("SheikhGo: ").And.Contain("Ignition ON 09:32 12-Dec.");
        own!.Length.Should().BeLessOrEqualTo(160);

        (await writer.ComposeForVehicleAsync(NoSuchCompany, vehicle.Id, "Ignition ON", at))
            .Should().BeNull("another company must never get this vehicle's plate or position");
    }

    private sealed class Factory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => new SqlConnection(connectionString);
    }
}
