using Dapper;
using FluentAssertions;
using MediatR;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Application.Features.CargoTransport.Commands;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.CargoTransport.Queries;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.CargoClearance;

/// <summary>
/// A company that buys only Cargo writes down its own vehicles and drivers. On a real SQL Server, with companies made
/// through Add Company on the real plans. Skipped without a throwaway server.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public sealed class CargoOwnVehiclesLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static int _serial;

    private CargoTransportRepository Repository => new(fixture.Factory);

    private static string Plate() => $"OWN-{Interlocked.Increment(ref _serial):0000}";
    private static CargoVehicleInput Vehicle(string plate, decimal kg = 5_000m, string? driver = "Sample Driver", string? phone = "0300 0000001")
        => new(plate, "Truck", kg, driver is null ? null : new CargoDriver(driver, phone));

    private async Task<TenantSeed> CompanyAsync(string plan)
    {
        var slug = $"own-{Guid.NewGuid():N}"[..14];
        using var session = fixture.Open(fixture.A);
        var id = (await session.Ok(new ProvisionTenantCommand
        {
            Name = $"Own vehicles {slug}", Slug = slug, PlanCode = plan, PlanName = plan, MaxGpsDevices = 5,
            MaxUsers = null, MaxVehicles = null, MaxDrivers = null, MaxBranches = null, BillingCycle = "Monthly",
            AdminFullName = "Sample Admin", AdminEmail = $"{slug}@live-sql.example", AdminPassword = "Live-Sql-Pass-1!",
            Country = "Pakistan", CurrencyCode = "PKR", TimeZone = "Asia/Karachi"
        })).TenantId;
        await using var db = fixture.OpenDb();
        return new TenantSeed(id, await db.ExecuteScalarAsync<int>("SELECT TOP 1 Id FROM Users WHERE TenantId = @id ORDER BY Id", new { id }), 0, slug);
    }

    private async Task<T> SendAsync<T>(TenantSeed company, IRequest<T> request)
    {
        using var session = fixture.Open(company);
        return await session.Send(request);
    }

    private Task<int> AddAsync(TenantSeed company, CargoVehicleInput vehicle) => SendAsync(company, new CreateCargoVehicleCommand(vehicle));
    private async Task<CargoVehicleDto?> ListedAsync(TenantSeed company, int id)
        => (await SendAsync(company, new GetCargoVehiclesQuery())).SingleOrDefault(v => v.VehicleId == id);

    private async Task<int> BiltyAsync(TenantSeed company, string to = "Karachi", decimal weight = 500m)
    {
        async Task<int> Party(string city) => (await SendAsync(company, new CreateCargoPartyCommand(
            $"Sample Party {Interlocked.Increment(ref _serial)}", "0300 0000000", city, null, null, null, null))).Id;
        return (await SendAsync(company, new CreateBiltyCommand(Guid.NewGuid(), new BiltyInput(
            await Party("Lahore"), await Party(to), "Sample goods", "crates", 3, weight, null, null, 1_000m, FreightTerm.ToPay)))).Id;
    }

    private Task<SavedLoad> LoadAsync(TenantSeed company, int vehicle, CargoDriver? driver, params int[] bilties)
        => SendAsync(company, new CreateCargoLoadCommand(Guid.NewGuid(), vehicle, bilties, null, driver));

    private static async Task<ConflictException> RefusedAsync(Func<Task> action)
        => (await FluentActions.Awaiting(action).Should().ThrowAsync<ConflictException>()).Which;

    private async Task<int> CountAsync(string sql, object args)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>(sql, args);
    }

    [TravelLiveSqlFact]
    public async Task A_cargo_company_loads_its_own_vehicle_and_the_record_names_the_driver()
    {
        var company = await CompanyAsync(ProductPlanSeed.CargoStarter);
        (await SendAsync(company, new GetCargoVehiclesQuery())).Should().BeEmpty();

        var id = await AddAsync(company, Vehicle("own 7733 a"));
        var added = (await ListedAsync(company, id))!;
        (added.Plate, added.VehicleType, added.PayloadKg, added.DriverName, added.DriverPhone)
            .Should().Be(("OWN-7733-A", "Truck", 5_000m, "Sample Driver", "0300 0000001"));
        (added.LastTo, added.LastAt, added.BusyLoadId, added.Position).Should().Be((null, null, null, null));

        var (karachi, multan) = (await BiltyAsync(company), await BiltyAsync(company, "Multan"));
        var load = await LoadAsync(company, id, null, karachi, multan);
        var busy = (await ListedAsync(company, id))!;
        (busy.BusyLoadId, busy.BusyBilties, busy.BusyTo).Should().Be((load.Id, 2, "Karachi, Multan"), "without a position nobody knows the last stop");
        busy.BusySince.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(2));

        var bilty = (await SendAsync(company, new GetBiltyQuery(karachi)))!;
        (bilty.Vehicle!.DriverName, bilty.Vehicle.DriverPhone, bilty.Vehicle.Position).Should().Be(("Sample Driver", "0300 0000001", null));
        (await SendAsync(company, new GetCargoLoadQuery(load.Id)))!.DriverPhone.Should().Be("0300 0000001", "the load sheet carries it");

        await SendAsync(company, new UnloadCargoCommand(load.Id, [multan], "Sahiwal yard"));
        await SendAsync(company, new DeliverBiltyCommand(karachi, "Sample Receiver", null, null));
        var back = (await ListedAsync(company, id))!;
        (back.BusyLoadId, back.LastTo).Should().Be((null, "Karachi"));
        back.LastAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(2)).And.Subject!.Value.Kind.Should().Be(DateTimeKind.Utc);
    }

    [TravelLiveSqlFact]
    public async Task Another_driver_for_one_trip_does_not_become_the_usual_one()
    {
        var company = await CompanyAsync(ProductPlanSeed.CargoStarter);
        var id = await AddAsync(company, Vehicle(Plate()));
        var load = await LoadAsync(company, id, new CargoDriver(" Spare Driver ", " 0301 0000002 "), await BiltyAsync(company));
        var sheet = (await SendAsync(company, new GetCargoLoadQuery(load.Id)))!;
        (sheet.DriverName, sheet.DriverPhone).Should().Be(("Spare Driver", "0301 0000002"));
        (await ListedAsync(company, id))!.DriverName.Should().Be("Sample Driver");

        // Changing the usual driver later does not rewrite who drove.
        (await SendAsync(company, new UpdateCargoVehicleCommand(id, Vehicle(Plate(), driver: null)))).Should().BeTrue();
        (await ListedAsync(company, id))!.DriverName.Should().BeNull();
        (await SendAsync(company, new GetCargoLoadQuery(load.Id)))!.DriverName.Should().Be("Spare Driver");
    }

    [TravelLiveSqlFact]
    public async Task A_number_is_in_the_list_once_and_a_stopped_vehicle_can_come_back()
    {
        var company = await CompanyAsync(ProductPlanSeed.CargoPro);
        var (plate, other) = (Plate(), Plate());
        var race = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            try { return await AddAsync(company, Vehicle(plate)); }
            catch (ConflictException e) { e.Code.Should().Be("vehicle_exists"); return 0; }
        }));
        var id = race.Should().ContainSingle(r => r > 0).Which;
        (await RefusedAsync(() => AddAsync(company, Vehicle(plate.ToLowerInvariant().Replace('-', ' '))))).Message.Should().Be($"{plate} is already in your list.");

        var second = await AddAsync(company, Vehicle(other));
        (await RefusedAsync(() => SendAsync(company, new UpdateCargoVehicleCommand(second, Vehicle(plate))))).Code.Should().Be("vehicle_exists");

        var load = await LoadAsync(company, id, null, await BiltyAsync(company));
        (await RefusedAsync(() => SendAsync(company, new StopCargoVehicleCommand(id)))).Message.Should().Contain("carrying goods");
        await SendAsync(company, new UnloadCargoCommand(load.Id, (await SendAsync(company, new GetCargoLoadQuery(load.Id)))!.Bilties.Select(b => b.Id).ToList(), "Lahore yard"));
        (await SendAsync(company, new StopCargoVehicleCommand(id))).Should().BeTrue();
        (await ListedAsync(company, id)).Should().BeNull();
        (await SendAsync(company, new StopCargoVehicleCommand(id))).Should().BeFalse("it is no longer in the list");
        (await SendAsync(company, new UpdateCargoVehicleCommand(id, Vehicle(plate)))).Should().BeFalse();
        var bilty = await BiltyAsync(company);
        await RefusedAsync(() => LoadAsync(company, id, null, bilty));

        (await AddAsync(company, Vehicle(plate, 7_000m, "New Driver", null))).Should().Be(id, "the same vehicle, with its trips");
        var back = (await ListedAsync(company, id))!;
        (back.PayloadKg, back.DriverName, back.DriverPhone, back.LastTo).Should().Be((7_000m, "New Driver", null, "Lahore yard"));
    }

    [TravelLiveSqlFact]
    public async Task With_gps_and_fleet_vehicles_are_added_there_and_an_assigned_driver_counts()
    {
        var company = await CompanyAsync("STARTER");
        foreach (var write in new Func<Task>[]
                 {
                     () => AddAsync(company, Vehicle(Plate())),
                     () => SendAsync(company, new UpdateCargoVehicleCommand(1, Vehicle(Plate()))),
                     () => SendAsync(company, new StopCargoVehicleCommand(1))
                 })
            (await RefusedAsync(write)).Code.Should().Be("vehicles_in_fleet");
        (await CountAsync("SELECT COUNT(1) FROM Vehicles WHERE TenantId = @TenantId", new { company.TenantId })).Should().Be(0);

        // A company that wrote its driver down first and bought GPS later: the driver assigned after that is the driver, also from an earlier date.
        var tenant = company.TenantId;
        var id = await Repository.CreateVehicleAsync(tenant, null, null, new SaveCargoVehicleRequest(Plate(), "Truck", 5_000m, new CargoDriver("Written Down", "0300 0000003")));
        (await Repository.GetVehiclesAsync(tenant, null)).Single().DriverName.Should().Be("Written Down");
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            DECLARE @driver INT;
            INSERT INTO Drivers (TenantId, FullName, Phone, LicenseNumber, LicenseExpiryDate, Status, IsActive, CreatedAt, IsDeleted)
            VALUES (@tenant, N'Assigned Driver', N'0300 0000004', N'LIC-OWN-1', '2030-01-01', 1, 1, SYSUTCDATETIME(), 0);
            SET @driver = SCOPE_IDENTITY();
            INSERT INTO AssignmentHistory (TenantId, VehicleId, DriverId, AssignmentType, Status, StartAt, CreatedAt, IsDeleted)
            VALUES (@tenant, @id, @driver, N'Permanent', N'Active', DATEADD(DAY, -10, SYSUTCDATETIME()), SYSUTCDATETIME(), 0);
            """, new { tenant, id });
        var now = (await Repository.GetVehiclesAsync(tenant, null)).Single();
        (now.DriverName, now.DriverPhone).Should().Be(("Assigned Driver", "0300 0000004"));
    }

    [TravelLiveSqlFact]
    public async Task Own_vehicles_are_not_counted_against_a_flat_plan()
    {
        var company = await CompanyAsync(ProductPlanSeed.CargoStarter);
        for (var i = 0; i < 7; i++) await AddAsync(company, Vehicle(Plate()));

        using var session = fixture.Open(company);
        var data = (await session.Get<ISubscriptionRepository>().GetEntitlementDataAsync(company.TenantId, DateTimeOffset.UtcNow))!;
        (data.State.UnitsInUse, data.State.CountsVehicles, data.State.CountedUnits).Should().Be((7, false, 0));
        var row = SubscriptionViewBuilder.Row(data.State, data.State.Today(DateTimeOffset.UtcNow));
        (row.OverLimit, row.UnitsUsed).Should().Be((false, 0));
        EntitlementBuilder.Limits(data, data.State.Today(DateTimeOffset.UtcNow))[EntitlementResolver.LimitVehicles].Used.Should().Be(0);

        var gps = await CompanyAsync("STARTER");
        (await session.Get<ISubscriptionRepository>().GetStateAsync(gps.TenantId))!.CountsVehicles.Should().BeTrue();
    }

    [TravelLiveSqlFact]
    public async Task Another_company_or_branch_sees_and_changes_nothing()
    {
        var (a, b) = (await CompanyAsync(ProductPlanSeed.CargoStarter), await CompanyAsync(ProductPlanSeed.CargoStarter));
        var plate = Plate();
        var id = await AddAsync(a, Vehicle(plate));
        var repo = Repository;
        var request = new SaveCargoVehicleRequest(Plate(), "Van", 1m, new CargoDriver("Stranger", null));

        (await repo.GetVehiclesAsync(b.TenantId, null)).Should().BeEmpty();
        (await repo.UpdateVehicleAsync(b.TenantId, null, null, id, request)).Should().BeFalse();
        (await repo.StopVehicleAsync(b.TenantId, null, id)).Should().BeFalse();
        (await CountAsync("SELECT COUNT(1) FROM Cargo.VehicleDrivers WHERE VehicleId = @id AND TenantId <> @TenantId", new { id, a.TenantId })).Should().Be(0);
        // The original schema script allows a number once over all companies; whose it is stays unsaid.
        var refused = await RefusedAsync(() => AddAsync(b, Vehicle(plate)));
        (refused.Code, refused.Message).Should().Be(("vehicle_number_unavailable", $"{plate} cannot be added. Check the number, or ask SheikhGo support."));
        await AddAsync(b, Vehicle(Plate(), driver: "Driver of B"));
        (await ListedAsync(a, id))!.DriverName.Should().Be("Sample Driver");

        // A vehicle of one branch is not in another branch's hands.
        await using var db = fixture.OpenDb();
        var branches = (await db.QueryAsync<int>("""
            INSERT INTO Branches (TenantId, Name, BranchCode, IsActive) OUTPUT INSERTED.Id
            VALUES (@TenantId, N'North', N'NORTH', 1), (@TenantId, N'South', N'SOUTH', 1);
            """, new { a.TenantId })).ToList();
        await db.ExecuteAsync("UPDATE Vehicles SET BranchId = @branch WHERE Id = @id", new { branch = branches[0], id });
        var south = new DataScopeResult(a.UserId, a.TenantId, DataScopeMode.Branch, false, [branches[1]], [], branches[1], null, "test");
        (await repo.UpdateVehicleAsync(a.TenantId, null, south, id, request)).Should().BeFalse();
        (await repo.StopVehicleAsync(a.TenantId, south, id)).Should().BeFalse();
        (await RefusedAsync(() => repo.CreateVehicleAsync(a.TenantId, null, south, request with { Plate = plate }))).Code.Should().Be("vehicle_exists");
        (await ListedAsync(a, id))!.VehicleType.Should().Be("Truck");
    }
}
