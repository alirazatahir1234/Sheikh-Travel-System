using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Maintenance.LiveSql;

/// <summary>A driver reports on a vehicle assigned to them in their own company only.</summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class DriverIssueLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private async Task<(TenantSeed Company, int VehicleId, int DriverId)> CompanyAsync(string prefix)
    {
        var t = await fixture.CreateTenantAsync($"{prefix}-{Guid.NewGuid():N}"[..24], enableTravel: false);
        await using var db = fixture.OpenDb();
        var vehicleId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (Name, RegistrationNumber, TenantId, BranchId, CurrentMileage, Status)
            OUTPUT INSERTED.Id VALUES (N'Hiace', @Plate, @TenantId, @BranchId, 52000, 2);
            """, new { Plate = $"LES-{Random.Shared.Next(1000, 9999)}", t.TenantId, t.BranchId });
        var required = (await db.QueryAsync<(string Name, string Type)>("""
            SELECT c.name, t.name FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID('Drivers') AND c.is_nullable = 0 AND c.is_identity = 0 AND c.is_computed = 0 AND c.default_object_id = 0
            """)).ToList();
        var p = new DynamicParameters();
        p.Add("TenantId", t.TenantId); p.Add("FullName", "Kashif Butt");
        foreach (var (name, type) in required.Where(r => r.Name is not ("TenantId" or "FullName")))
            p.Add(name, type switch { "int" or "bigint" => 1, "bit" => false, "decimal" => 0m, "date" or "datetime2" or "datetime" => DateTime.UtcNow, _ => $"d-{Guid.NewGuid():N}"[..12] });
        var driverId = await db.ExecuteScalarAsync<int>(
            $"INSERT INTO Drivers ({string.Join(", ", p.ParameterNames)}) OUTPUT INSERTED.Id VALUES ({string.Join(", ", p.ParameterNames.Select(n => "@" + n))})", p);
        await db.ExecuteAsync("""
            INSERT INTO AssignmentHistory (TenantId, VehicleId, DriverId, Status, StartAt, IsDeleted)
            VALUES (@TenantId, @VehicleId, @DriverId, N'Active', SYSUTCDATETIME(), 0)
            """, new { t.TenantId, VehicleId = vehicleId, DriverId = driverId });
        return (t, vehicleId, driverId);
    }

    [TravelLiveSqlFact]
    public async Task A_driver_reports_on_their_own_vehicle_and_never_on_another_companys()
    {
        var (a, vehicleA, driverA) = await CompanyAsync("di-a");
        var (b, _, driverB) = await CompanyAsync("di-b");
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("""
                INSERT INTO VehicleSignalDaily (TenantId, VehicleId, Day, Signal, MinValue, MaxValue, LastValue, Samples, LastAt)
                VALUES (@TenantId, @VehicleId, CAST(SYSUTCDATETIME() AS DATE), N'CoolantTemp', 90, 108, 108, 3, SYSUTCDATETIME())
                """, new { a.TenantId, VehicleId = vehicleA });

        using var s = fixture.Open(a);
        var repo = s.Get<IDriverIssueRepository>();

        var mine = await repo.FindDriverVehicleAsync(a.TenantId, driverA, null, DateTime.UtcNow);
        mine.Should().NotBeNull();
        mine!.VehicleId.Should().Be(vehicleA);
        mine.Live.CoolantC.Should().Be(108m);

        (await repo.FindDriverVehicleAsync(b.TenantId, driverB, vehicleA, DateTime.UtcNow)).Should().BeNull("another company's vehicle");
        (await repo.FindDriverVehicleAsync(a.TenantId, driverB, vehicleA, DateTime.UtcNow)).Should().BeNull("not this driver's vehicle");
        (await repo.FindDriverVehicleAsync(b.TenantId, driverA, null, DateTime.UtcNow)).Should().BeNull("the driver's assignments live in company A");
    }
}
