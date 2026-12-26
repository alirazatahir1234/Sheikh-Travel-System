using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Application.Features.CargoTransport.Commands;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.CargoTransport.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;
using SheikhTravelSystem.Infrastructure.Services;
using SheikhTravelSystem.Infrastructure.Services.Tenants;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.CargoClearance;

/// <summary>
/// Bilties, loads and GPS on a real SQL Server, through the real handlers: the whole journey of a package, what two
/// people pressing at once does, and that no company sees or touches another's goods. Skipped without a throwaway server.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public sealed class CargoTransportLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static int _serial;
    private static readonly (double Lat, double Lng) Lahore = (31.5204, 74.3587), Multan = (30.1575, 71.5249), Karachi = (24.8607, 67.0011);

    private CargoTransportRepository Repository => new(fixture.Factory);

    // ── Helpers ─────────────────────────────────────────────────────────────

    private async Task<T> SendAsync<T>(TenantSeed company, MediatR.IRequest<T> request)
    {
        using var session = fixture.Open(company);
        return await session.Send(request);
    }

    private async Task<int> PartyAsync(TenantSeed company, string city, (double Lat, double Lng) at)
        => (await SendAsync(company, new CreateCargoPartyCommand(
            $"Sample Party {Interlocked.Increment(ref _serial)}", "0300 0000000", city, "Sample Road 1", null, at.Lat, at.Lng))).Id;

    private async Task<BiltyInput> InputAsync(TenantSeed company, decimal weight = 500m, int packages = 5, string to = "Karachi")
        => new(await PartyAsync(company, "Lahore", Lahore), await PartyAsync(company, to, to == "Multan" ? Multan : Karachi),
            "Sample goods", "Carton", packages, weight, 100_000m, "Sale", 4_000m, FreightTerm.ToPay, "PKR");

    private async Task<SavedBilty> BiltyAsync(TenantSeed company, decimal weight = 500m, int packages = 5, string to = "Karachi")
        => await SendAsync(company, new CreateBiltyCommand(Guid.NewGuid(), await InputAsync(company, weight, packages, to)));

    private async Task<int> VehicleAsync(TenantSeed company, decimal? payload = 5_000m, int? branchId = null, VehicleStatus status = VehicleStatus.Available)
    {
        await using var db = fixture.OpenDb();
        var plate = $"TST-{Interlocked.Increment(ref _serial):0000}";
        return await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber, SeatingCapacity, FuelAverage, FuelType, CurrentMileage, Status, CreatedAt, IsDeleted, PayloadKg, BranchId, VehicleType)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @Plate, @Plate, 2, 5, 1, 0, @Status, SYSUTCDATETIME(), 0, @payload, @branchId, N'Truck');
            """, new { company.TenantId, Plate = plate, payload, branchId, Status = (int)status });
    }

    /// <summary>What ingestion does for a new fix: a history row and the current position. A keep-alive moves only LastUpdate.</summary>
    private async Task FixAsync(TenantSeed company, int vehicleId, (double Lat, double Lng) at, DateTime? recordedAt = null, double speed = 40, DateTime? lastUpdate = null)
    {
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            INSERT INTO GpsPositions (TenantId, VehicleId, Latitude, Longitude, Speed, RecordedAt) VALUES (@TenantId, @vehicleId, @Lat, @Lng, @speed, @At);
            UPDATE VehicleCurrentLocation SET Latitude = @Lat, Longitude = @Lng, Speed = @speed, LastUpdate = @Seen WHERE VehicleId = @vehicleId;
            IF @@ROWCOUNT = 0
                INSERT INTO VehicleCurrentLocation (VehicleId, Latitude, Longitude, Speed, LastUpdate) VALUES (@vehicleId, @Lat, @Lng, @speed, @Seen);
            """, new { company.TenantId, vehicleId, at.Lat, at.Lng, speed, At = recordedAt ?? DateTime.UtcNow, Seen = lastUpdate ?? recordedAt ?? DateTime.UtcNow });
    }

    private Task<SavedLoad> LoadAsync(TenantSeed company, int vehicleId, params int[] bilties)
        => SendAsync(company, new CreateCargoLoadCommand(Guid.NewGuid(), vehicleId, bilties));

    private async Task<BiltyDetailDto> DetailAsync(TenantSeed company, int id) => (await SendAsync(company, new GetBiltyQuery(id)))!;

    private async Task<int> CountAsync(string sql, object args)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>(sql, args);
    }

    // ── The journey ─────────────────────────────────────────────────────────

    [TravelLiveSqlFact]
    public async Task A_package_changes_vehicle_on_the_way_and_the_record_shows_both()
    {
        var first = await VehicleAsync(fixture.A);
        var second = await VehicleAsync(fixture.A);
        var toKarachi = await BiltyAsync(fixture.A, packages: 3);
        var toMultan = await BiltyAsync(fixture.A, packages: 2, to: "Multan");
        await FixAsync(fixture.A, first, Lahore, speed: 0);

        var load = await LoadAsync(fixture.A, first, toKarachi.Id, toMultan.Id);
        var onTheWay = await DetailAsync(fixture.A, toKarachi.Id);
        onTheWay.Status.Should().Be(BiltyStatus.OnTheWay);
        onTheWay.CanEdit.Should().BeFalse();
        onTheWay.Vehicle!.HasLeft.Should().BeFalse();
        onTheWay.Vehicle.Position!.Latitude.Should().BeApproximately(Lahore.Lat, 0.0001, "the goods are where their vehicle is");

        await FixAsync(fixture.A, first, Multan);
        await Repository.RecordMovementsAsync();
        (await DetailAsync(fixture.A, toMultan.Id)).Events.Select(e => e.EventType)
            .Should().Equal(BiltyEventType.Created, BiltyEventType.Loaded, BiltyEventType.Left, BiltyEventType.Reached);
        var moving = await DetailAsync(fixture.A, toKarachi.Id);
        moving.Vehicle!.KmLeft.Should().BeInRange(700, 1300);
        moving.Vehicle.ExpectedAt.Should().BeAfter(DateTime.UtcNow.AddHours(12), "a truck needs far more than the three hours the driver app's estimate stops at");

        (await SendAsync(fixture.A, new DeliverBiltyCommand(toMultan.Id, "Sample Receiver", null, null))).Should().BeTrue();
        (await SendAsync(fixture.A, new UnloadCargoCommand(load.Id, [toKarachi.Id], "Multan depot", AtVehicle: true))).Should().BeTrue();
        var waiting = await DetailAsync(fixture.A, toKarachi.Id);
        waiting.Status.Should().Be(BiltyStatus.Waiting);
        waiting.CurrentPlace.Should().Be("Multan depot");
        waiting.Vehicle.Should().BeNull();
        (await SendAsync(fixture.A, new GetCargoLoadQuery(load.Id)))!.IsOpen.Should().BeFalse("nothing is left on the vehicle");

        await LoadAsync(fixture.A, second, toKarachi.Id);
        await SendAsync(fixture.A, new DeliverBiltyCommand(toKarachi.Id, "Sample Receiver", "0300 1111111", "One carton wet"));

        var done = await DetailAsync(fixture.A, toKarachi.Id);
        done.Status.Should().Be(BiltyStatus.Delivered);
        (done.ReceivedBy, done.DeliveryNote).Should().Be(("Sample Receiver", "One carton wet"));
        done.Movements.Should().HaveCount(2);
        done.Movements.Select(m => (m.FromPlace, m.ToPlace, m.Packages, m.IsDelivery)).Should().Equal(
            ("Sample Road 1, Lahore", "Multan depot", 3, false), ("Multan depot", "Sample Road 1, Karachi", 3, true));
        done.Movements.Select(m => m.VehiclePlate).Distinct().Should().HaveCount(2);

        // The first vehicle drives on; that is no longer this bilty's way.
        var track = await SendAsync(fixture.A, new GetBiltyTrackQuery(toKarachi.Id));
        track!.Travelled.Should().ContainSingle().Which.Latitude.Should().BeApproximately(Multan.Lat, 0.0001);

        (await SendAsync(fixture.A, new GetCargoPlacesQuery())).Should().Contain(p => p.Place == "Multan depot");
    }

    [TravelLiveSqlFact]
    public async Task Every_package_gets_a_label_and_numbers_never_repeat_in_a_company()
    {
        var one = await BiltyAsync(fixture.A, packages: 2);
        var two = await BiltyAsync(fixture.A, packages: 1);
        await using var db = fixture.OpenDb();

        (await db.QueryAsync<string>("SELECT Label FROM Cargo.ConsignmentPackages WHERE ConsignmentId = @Id ORDER BY PackageNo", new { one.Id }))
            .Should().Equal($"{one.BiltyNo}-001", $"{one.BiltyNo}-002");
        int.Parse(two.BiltyNo[3..]).Should().Be(int.Parse(one.BiltyNo[3..]) + 1);

        var fresh = await fixture.CreateTenantAsync($"cargo-numbers-{Guid.NewGuid():N}"[..30], enableTravel: false);
        (await BiltyAsync(fresh)).BiltyNo.Should().Be("BL-1001", "every company counts for itself");
    }

    // ── Two at once ─────────────────────────────────────────────────────────

    [TravelLiveSqlFact]
    public async Task A_double_click_makes_one_bilty_and_one_load()
    {
        var input = await InputAsync(fixture.A);
        var request = Guid.NewGuid();
        var saved = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync(fixture.A, new CreateBiltyCommand(request, input))));
        saved.Select(s => s.Id).Distinct().Should().ContainSingle();
        saved.Count(s => s.IsNew).Should().Be(1);
        (await CountAsync("SELECT COUNT(1) FROM Cargo.Consignments WHERE ClientRequestId = @request", new { request })).Should().Be(1);

        var vehicle = await VehicleAsync(fixture.A);
        var loading = new CreateCargoLoadCommand(Guid.NewGuid(), vehicle, [saved[0].Id]);
        var loads = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync(fixture.A, loading)));
        loads.Select(l => l.Id).Distinct().Should().ContainSingle();
        loads.Count(l => l.IsNew).Should().Be(1);
    }

    [TravelLiveSqlFact]
    public async Task Two_people_loading_the_same_vehicle_or_the_same_bilty_leave_one_winner()
    {
        async Task<int> RaceAsync(params Func<Task<SavedLoad>>[] attempts)
        {
            var results = await Task.WhenAll(attempts.Select(async attempt =>
            {
                try { await attempt(); return true; }
                catch (ConflictException) { return false; }
            }));
            return results.Count(won => won);
        }

        var vehicle = await VehicleAsync(fixture.A);
        var (one, two) = ((await BiltyAsync(fixture.A)).Id, (await BiltyAsync(fixture.A)).Id);
        (await RaceAsync(() => LoadAsync(fixture.A, vehicle, one), () => LoadAsync(fixture.A, vehicle, two))).Should().Be(1);

        var (left, right) = (await VehicleAsync(fixture.A), await VehicleAsync(fixture.A));
        var shared = (await BiltyAsync(fixture.A)).Id;
        (await RaceAsync(() => LoadAsync(fixture.A, left, shared), () => LoadAsync(fixture.A, right, shared))).Should().Be(1);
        (await CountAsync("SELECT COUNT(1) FROM Cargo.LoadPackages WHERE ConsignmentId = @shared AND UnloadedAt IS NULL", new { shared })).Should().Be(5);
    }

    // ── Rules ───────────────────────────────────────────────────────────────

    [TravelLiveSqlFact]
    public async Task Too_much_weight_is_refused_and_an_unknown_payload_is_asked_once()
    {
        var vehicle = await VehicleAsync(fixture.A, payload: null);
        var heavy = (await BiltyAsync(fixture.A, weight: 900m)).Id;

        (await FluentActions.Awaiting(() => LoadAsync(fixture.A, vehicle, heavy)).Should().ThrowAsync<ConflictException>())
            .Which.Code.Should().Be("payload_required");
        (await FluentActions.Awaiting(() => SendAsync(fixture.A, new CreateCargoLoadCommand(Guid.NewGuid(), vehicle, [heavy], 800m)))
            .Should().ThrowAsync<ConflictException>().WithMessage("Too heavy*900 kg*800 kg*")).Which.Code.Should().Be("overweight");
        (await CountAsync("SELECT COUNT(1) FROM Vehicles WHERE Id = @vehicle AND PayloadKg IS NULL", new { vehicle })).Should().Be(1, "a refused loading changes nothing");

        var load = await SendAsync(fixture.A, new CreateCargoLoadCommand(Guid.NewGuid(), vehicle, [heavy], 1_000m));
        await SendAsync(fixture.A, new UnloadCargoCommand(load.Id, [heavy], "Lahore depot"));
        // Remembered: a second loading cannot talk its way past the stored limit.
        var more = (await BiltyAsync(fixture.A, weight: 200m)).Id;
        (await FluentActions.Awaiting(() => SendAsync(fixture.A, new CreateCargoLoadCommand(Guid.NewGuid(), vehicle, [heavy, more], 9_000m)))
            .Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be("overweight");
    }

    [TravelLiveSqlFact]
    public async Task What_has_happened_to_goods_decides_what_may_happen_next()
    {
        var vehicle = await VehicleAsync(fixture.A);
        var id = (await BiltyAsync(fixture.A)).Id;
        Task<ConflictException> Refused<T>(MediatR.IRequest<T> request) => RefusedAsync(() => SendAsync(fixture.A, request));

        await Refused(new DeliverBiltyCommand(id, "Sample Receiver", null, null));               // never travelled
        (await SendAsync(fixture.A, new UpdateBiltyCommand(id, await InputAsync(fixture.A, packages: 7)))).Should().BeTrue();
        (await CountAsync("SELECT COUNT(1) FROM Cargo.ConsignmentPackages WHERE ConsignmentId = @id", new { id })).Should().Be(7);

        var load = await LoadAsync(fixture.A, vehicle, id);
        await Refused(new UpdateBiltyCommand(id, await InputAsync(fixture.A)));
        await Refused(new CancelBiltyCommand(id, "Customer cancelled"));
        await Refused(new CreateCargoLoadCommand(Guid.NewGuid(), await VehicleAsync(fixture.A), [id]));

        await SendAsync(fixture.A, new DeliverBiltyCommand(id, "Sample Receiver", null, null));
        await Refused(new DeliverBiltyCommand(id, "Someone Else", null, null));
        await Refused(new UnloadCargoCommand(load.Id, [id], "Lahore"));
        await Refused(new CancelBiltyCommand(id, "Customer cancelled"));

        var cancelled = (await BiltyAsync(fixture.A)).Id;
        (await SendAsync(fixture.A, new CancelBiltyCommand(cancelled, "Customer cancelled"))).Should().BeTrue();
        await Refused(new CreateCargoLoadCommand(Guid.NewGuid(), vehicle, [cancelled]));
        await Refused(new CreateCargoLoadCommand(Guid.NewGuid(), await VehicleAsync(fixture.A, status: VehicleStatus.Maintenance), [(await BiltyAsync(fixture.A)).Id]));
    }

    private static async Task<ConflictException> RefusedAsync(Func<Task> action)
        => (await FluentActions.Awaiting(action).Should().ThrowAsync<ConflictException>()).Which;

    [TravelLiveSqlFact]
    public async Task Counters_add_up_and_match_the_list()
    {
        var company = await fixture.CreateTenantAsync($"cargo-count-{Guid.NewGuid():N}"[..30], enableTravel: false);
        var vehicle = await VehicleAsync(company);
        var (waiting, moving, delivered, cancelled, oldDelivered, oldWaiting) = (
            await BiltyAsync(company), await BiltyAsync(company), await BiltyAsync(company), await BiltyAsync(company), await BiltyAsync(company), await BiltyAsync(company));
        await LoadAsync(company, vehicle, moving.Id, delivered.Id, oldDelivered.Id);
        await SendAsync(company, new DeliverBiltyCommand(delivered.Id, "Sample Receiver", null, null));
        await SendAsync(company, new DeliverBiltyCommand(oldDelivered.Id, "Sample Receiver", null, null));
        await SendAsync(company, new CancelBiltyCommand(cancelled.Id, "Goods not ready"));
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("""
                UPDATE Cargo.Consignments SET CreatedAt = DATEADD(DAY, -30, CreatedAt), DeliveredAt = DATEADD(DAY, -20, DeliveredAt) WHERE Id IN @Ids;
                """, new { Ids = new[] { oldDelivered.Id, oldWaiting.Id } });

        var summary = await SendAsync(company, new GetBiltySummaryQuery());
        (summary.Waiting, summary.OnTheWay, summary.Delivered, summary.Cancelled).Should().Be((2, 1, 1, 1), "an old bilty stays until it is delivered");
        summary.All.Should().Be(summary.Waiting + summary.OnTheWay + summary.Delivered + summary.Cancelled);
        summary.Days.Should().Be(GetBiltiesQuery.WindowDays);

        (await SendAsync(company, new GetBiltiesQuery(null, null))).TotalCount.Should().Be(summary.All);
        foreach (var status in Enum.GetValues<BiltyStatus>())
            (await SendAsync(company, new GetBiltiesQuery(status, null))).Items.Should().OnlyContain(b => b.Status == status);
        (await SendAsync(company, new GetBiltiesQuery(null, oldDelivered.BiltyNo))).Items.Should().ContainSingle("a search looks at every date");
        (await SendAsync(company, new GetBiltiesQuery(BiltyStatus.OnTheWay, null))).Items.Single().VehiclePlate.Should().StartWith("TST-");
    }

    // ── GPS ─────────────────────────────────────────────────────────────────

    [TravelLiveSqlFact]
    public async Task Left_and_reached_are_written_once_and_never_from_an_old_position()
    {
        var vehicle = await VehicleAsync(fixture.A);
        var id = (await BiltyAsync(fixture.A)).Id;
        // The last fix is two hours old and from another city; only keep-alives came since.
        await FixAsync(fixture.A, vehicle, Karachi, DateTime.UtcNow.AddHours(-2), lastUpdate: DateTime.UtcNow);
        await LoadAsync(fixture.A, vehicle, id);
        await Repository.RecordMovementsAsync();
        (await DetailAsync(fixture.A, id)).Events.Should().NotContain(e => e.EventType == BiltyEventType.Reached || e.EventType == BiltyEventType.Left);
        (await DetailAsync(fixture.A, id)).Vehicle!.Position!.FixAt.Should().BeBefore(DateTime.UtcNow.AddHours(-1), "the age shown is the age of the coordinates");

        await FixAsync(fixture.A, vehicle, Lahore, speed: 0);                                  // first new fix: this is the loading place
        await Repository.RecordMovementsAsync();
        await FixAsync(fixture.A, vehicle, (Lahore.Lat + 0.005, Lahore.Lng), speed: 5);        // 0.5 km: still in the yard
        await Repository.RecordMovementsAsync();
        (await DetailAsync(fixture.A, id)).Vehicle!.HasLeft.Should().BeFalse();

        await FixAsync(fixture.A, vehicle, (Karachi.Lat + 0.02, Karachi.Lng));                 // 2 km from the receiver
        await Task.WhenAll(Repository.RecordMovementsAsync(), Repository.RecordMovementsAsync());
        await Repository.RecordMovementsAsync();
        (await DetailAsync(fixture.A, id)).Events.Select(e => e.EventType)
            .Should().Equal(BiltyEventType.Created, BiltyEventType.Loaded, BiltyEventType.Left, BiltyEventType.Reached);
    }

    [TravelLiveSqlFact]
    public async Task The_route_service_is_asked_once_for_a_load_however_many_people_look()
    {
        var vehicle = await VehicleAsync(fixture.A);
        var (far, near) = (await BiltyAsync(fixture.A), await BiltyAsync(fixture.A, to: "Multan"));
        await FixAsync(fixture.A, vehicle, Lahore, speed: 0);
        var load = await LoadAsync(fixture.A, vehicle, far.Id, near.Id);
        await FixAsync(fixture.A, vehicle, (31.0, 73.9));
        await Repository.RecordMovementsAsync();

        var routes = new Mock<IGoogleRoutesService>();
        routes.Setup(r => r.ComputeRouteAsync(It.IsAny<double>(), It.IsAny<double>(), Karachi.Lat, Karachi.Lng, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleRouteResult(1_150_000, 14 * 3600, "encoded-road", null));
        var service = new CargoArrivalService(Repository, routes.Object, NullLogger<CargoArrivalService>.Instance);
        async Task<CargoLoadDto> LookAsync() => (await service.WithArrivalsAsync(
            fixture.A.TenantId, await Repository.GetOpenLoadsAsync(fixture.A.TenantId, null, [load.Id]), askRouteService: true)).Single();

        await Task.WhenAll(LookAsync(), LookAsync(), LookAsync());
        var seen = await LookAsync();

        routes.Verify(r => r.ComputeRouteAsync(It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>(), null, It.IsAny<CancellationToken>()), Times.Once);
        seen.Bilties.Single(b => b.Id == far.Id).KmLeft.Should().BeApproximately(1150, 1);
        seen.Bilties.Single(b => b.Id == near.Id).KmLeft.Should().BeLessThan(400);
        (await Repository.GetLoadTrackAsync(fixture.A.TenantId, load.Id, null))!.AheadPolyline.Should().Be("encoded-road");
        (await Repository.TryClaimRouteAsync(fixture.A.TenantId, load.Id, DateTime.UtcNow.AddMinutes(11))).Should().BeTrue("after ten minutes it may be asked again");
    }

    // ── Vehicles ────────────────────────────────────────────────────────────

    [TravelLiveSqlFact]
    public async Task A_vehicle_with_goods_on_it_is_not_deleted_and_not_moved_to_another_company()
    {
        var id = await VehicleAsync(fixture.A, payload: 5_000m);
        var bilty = (await BiltyAsync(fixture.A)).Id;
        var load = await LoadAsync(fixture.A, id, bilty);
        using var session = fixture.Open(fixture.A);
        var vehicles = session.Get<IVehicleRepository>();
        var plate = $"MOV-{id}";
        UpdateVehicleDto Edit(decimal? payload) => new(plate, plate, null, null, 2, 5m, FuelType.Diesel, 0m, null, VehicleStatus.Available, PayloadKg: payload);

        (await RefusedAsync(() => vehicles.SoftDeleteAsync(id, fixture.A.TenantId))).Message.Should().Contain("carrying goods");
        (await RefusedAsync(() => vehicles.PersistVehicleAsync(id, fixture.A.TenantId, fixture.B.TenantId, Edit(null)))).Message.Should().Contain("carrying goods");
        await vehicles.PersistVehicleAsync(id, fixture.A.TenantId, fixture.A.TenantId, Edit(null));
        (await CountAsync("SELECT COUNT(1) FROM Vehicles WHERE Id = @id AND PayloadKg = 5000 AND Name = @plate", new { id, plate })).Should().Be(1, "an empty payload leaves the stored one");
        await vehicles.PersistVehicleAsync(id, fixture.A.TenantId, fixture.A.TenantId, Edit(6_000m));
        (await CountAsync("SELECT COUNT(1) FROM Vehicles WHERE Id = @id AND PayloadKg = 6000", new { id })).Should().Be(1);

        await SendAsync(fixture.A, new UnloadCargoCommand(load.Id, [bilty], "Lahore depot"));
        await vehicles.PersistVehicleAsync(id, fixture.A.TenantId, fixture.B.TenantId, Edit(null));
        (await SendAsync(fixture.B, new GetCargoVehiclesQuery())).Should().ContainSingle(v => v.VehicleId == id).Which.BusyLoadId.Should().BeNull();
        (await SendAsync(fixture.B, new GetCargoLoadQuery(load.Id))).Should().BeNull("the old company's loads stay with the old company");
        (await DetailAsync(fixture.A, bilty)).Movements.Should().ContainSingle();
        await vehicles.SoftDeleteAsync(id, fixture.B.TenantId);
    }

    [TravelLiveSqlFact]
    public async Task A_branch_user_sees_the_bilty_but_not_another_branch_s_vehicle()
    {
        await using var db = fixture.OpenDb();
        var otherBranch = await db.ExecuteScalarAsync<int>(
            "INSERT INTO Branches (TenantId, Name, BranchCode, IsActive) OUTPUT INSERTED.Id VALUES (@TenantId, N'Other branch', N'OTHER', 1);", new { fixture.A.TenantId });
        var (own, other) = (await VehicleAsync(fixture.A, branchId: fixture.A.BranchId), await VehicleAsync(fixture.A, branchId: otherBranch));
        await FixAsync(fixture.A, other, Lahore);
        var (carried, waiting) = ((await BiltyAsync(fixture.A)).Id, (await BiltyAsync(fixture.A)).Id);
        var load = await LoadAsync(fixture.A, other, carried);
        var scope = new DataScopeResult(fixture.A.UserId, fixture.A.TenantId, DataScopeMode.Branch, false, [fixture.A.BranchId], [], fixture.A.BranchId, null, "test");
        var tenant = fixture.A.TenantId;

        var seen = await Repository.GetVehiclesAsync(tenant, scope);
        seen.Should().Contain(v => v.VehicleId == own).And.NotContain(v => v.VehicleId == other);
        (await Repository.GetOpenLoadsAsync(tenant, scope, null)).Should().NotContain(l => l.LoadId == load.Id);
        (await Repository.GetLoadAsync(tenant, load.Id, scope)).Should().BeNull();
        (await Repository.GetLoadTrackAsync(tenant, load.Id, scope)).Should().BeNull();
        (await Repository.GetBiltyTrackAsync(tenant, carried, scope))!.Travelled.Should().BeEmpty();
        await FluentActions.Awaiting(() => Repository.CreateLoadAsync(tenant, null, scope, new CreateLoadRequest(Guid.NewGuid(), other, [waiting], null)))
            .Should().ThrowAsync<NotFoundException>();
        (await Repository.UnloadAsync(tenant, null, scope, load.Id, new UnloadRequest([carried], "Lahore", false, null, null))).Should().BeFalse();
        await RefusedAsync(() => Repository.DeliverAsync(tenant, null, scope, carried, new DeliverRequest("Sample Receiver", null, null)));
    }

    // ── Another company ─────────────────────────────────────────────────────

    [TravelLiveSqlFact]
    public async Task Another_company_sees_nothing_and_changes_nothing()
    {
        var vehicle = await VehicleAsync(fixture.A);
        await FixAsync(fixture.A, vehicle, Lahore);
        var input = await InputAsync(fixture.A);
        var bilty = await SendAsync(fixture.A, new CreateBiltyCommand(Guid.NewGuid(), input));
        var spare = await BiltyAsync(fixture.A);
        var load = await LoadAsync(fixture.A, vehicle, bilty.Id);
        var before = await DetailAsync(fixture.A, bilty.Id);
        var (b, repo) = (fixture.B.TenantId, Repository);

        (await repo.GetBiltyAsync(b, bilty.Id, null)).Should().BeNull();
        (await repo.FindByCodeAsync(b, before.PublicCode)).Should().BeNull();
        (await repo.FindByCodeAsync(fixture.A.TenantId, before.PublicCode)).Should().Be(bilty.Id);
        (await repo.GetBiltiesAsync(b, new BiltyFilter(null, before.ReceiverName, 7, 1, 50))).Items.Should().BeEmpty();
        (await repo.GetBiltiesAsync(b, new BiltyFilter(null, null, 7, 1, 100))).Items.Should().NotContain(i => i.Id == bilty.Id);
        (await repo.SearchPartiesAsync(b, before.SenderName)).Should().BeEmpty();
        (await repo.GetVehiclesAsync(b, null)).Should().NotContain(v => v.VehicleId == vehicle);
        (await repo.GetOpenLoadsAsync(b, null, null)).Should().NotContain(l => l.LoadId == load.Id);
        (await repo.GetOpenLoadsAsync(b, null, [load.Id])).Should().BeEmpty();
        (await repo.GetLoadAsync(b, load.Id, null)).Should().BeNull();
        (await repo.GetLoadTrackAsync(b, load.Id, null)).Should().BeNull();
        (await repo.GetBiltyTrackAsync(b, bilty.Id, null)).Should().BeNull();
        (await repo.TryClaimRouteAsync(b, load.Id, DateTime.UtcNow)).Should().BeFalse();
        await repo.SaveRouteAsync(b, load.Id, new CargoRoute(DateTime.UtcNow, 1, 1, 1), "not-mine");
        (await CountAsync("SELECT COUNT(1) FROM Cargo.Loads WHERE Id = @Id AND RoutePolyline IS NULL", new { load.Id })).Should().Be(1);

        var request = new SaveBiltyRequest(input.SenderId, input.ReceiverId, "x", "Carton", 1, 1, null, null, 0, "PKR", FreightTerm.Paid);
        await FluentActions.Awaiting(() => repo.CreateBiltyAsync(b, null, Guid.NewGuid(), request)).Should().ThrowAsync<NotFoundException>("the customers belong to company A");
        (await repo.UpdateBiltyAsync(b, null, spare.Id, request)).Should().BeFalse();
        (await repo.CancelBiltyAsync(b, null, spare.Id, "x")).Should().BeFalse();
        (await repo.DeliverAsync(b, null, null, bilty.Id, new DeliverRequest("x", null, null))).Should().BeFalse();
        (await repo.UnloadAsync(b, null, null, load.Id, new UnloadRequest([bilty.Id], "x", false, null, null))).Should().BeFalse();
        await FluentActions.Awaiting(() => repo.CreateLoadAsync(b, null, null, new CreateLoadRequest(Guid.NewGuid(), vehicle, [spare.Id], null))).Should().ThrowAsync<NotFoundException>();
        var ownVehicle = await VehicleAsync(fixture.B);
        await FluentActions.Awaiting(() => repo.CreateLoadAsync(b, null, null, new CreateLoadRequest(Guid.NewGuid(), ownVehicle, [spare.Id], null))).Should().ThrowAsync<NotFoundException>();

        await SendAsync(fixture.A, new DeliverBiltyCommand(bilty.Id, "Sample Receiver", null, null));
        var unloaded = await BiltyAsync(fixture.A);
        var again = await LoadAsync(fixture.A, vehicle, unloaded.Id);
        await SendAsync(fixture.A, new UnloadCargoCommand(again.Id, [unloaded.Id], "Only company A's depot"));
        (await repo.GetRecentPlacesAsync(b)).Should().NotContain(p => p.Place == "Only company A's depot");
        (await DetailAsync(fixture.A, spare.Id)).Status.Should().Be(BiltyStatus.Waiting);
        (await repo.GetSummaryAsync(b, 7)).All.Should().Be((await repo.GetBiltiesAsync(b, new BiltyFilter(null, null, 7, 1, 1))).TotalCount);
    }

    // ── Migration, permissions, company delete ──────────────────────────────

    [TravelLiveSqlFact]
    public async Task The_migration_runs_twice_and_switching_the_module_on_gives_each_role_its_part()
    {
        await CargoTransportMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        await CargoTransportMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        (await CountAsync("SELECT COUNT(1) FROM PlatformMenus WHERE Route = N'/cargo'", new { })).Should().Be(1);
        (await CountAsync("SELECT COUNT(1) FROM Permissions WHERE PermissionCode IN @All", new { CargoTransportPermissions.All })).Should().Be(3);

        var company = await fixture.CreateTenantAsync($"cargo-roles-{Guid.NewGuid():N}"[..30], enableTravel: false);
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("INSERT INTO Roles (TenantId, Name, Code, IsSystem, IsActive, CreatedAt) VALUES (@TenantId, N'Dispatcher', N'DISPATCHER', 1, 1, GETUTCDATE());", new { company.TenantId });
        async Task<List<string>> CargoCodesAsync(string role) => (await db.QueryAsync<string>("""
            SELECT p.PermissionCode FROM RolePermissions rp
            INNER JOIN Roles r ON r.Id = rp.RoleId INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE r.TenantId = @TenantId AND r.Code = @role AND p.PermissionCode LIKE N'Cargo.%';
            """, new { company.TenantId, role })).ToList();

        await CargoTransportMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        (await CargoCodesAsync("TENANT_ADMIN")).Should().BeEmpty("a company without the module gets nothing");

        var enabled = await SendAsync(company, new SetTenantModulesCommand(company.TenantId, [TenantModuleCatalog.CargoClearanceModuleCode], "Cargo pilot"));
        enabled.Success.Should().BeTrue(enabled.Message);
        (await CargoCodesAsync("TENANT_ADMIN")).Should().BeEquivalentTo([.. CargoClearancePermissions.All, .. CargoTransportPermissions.All]);
        (await CargoCodesAsync("DISPATCHER")).Should().BeEquivalentTo(CargoTransportPermissions.All, "a dispatcher gets no customs and no finance");

        // A company that had the module before this release.
        await db.ExecuteAsync("""
            DELETE rp FROM RolePermissions rp INNER JOIN Roles r ON r.Id = rp.RoleId INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE r.TenantId = @TenantId AND p.PermissionCode IN @All;
            """, new { company.TenantId, CargoTransportPermissions.All });
        await CargoTransportMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        (await CargoCodesAsync("DISPATCHER")).Should().BeEquivalentTo(CargoTransportPermissions.All);
        (await CargoCodesAsync("OWNER")).Should().Contain(CargoTransportPermissions.All);
    }

    [TravelLiveSqlFact]
    public async Task A_permanently_deleted_company_leaves_no_cargo_behind()
    {
        var company = await fixture.CreateTenantAsync($"cargo-purge-{Guid.NewGuid():N}"[..30], enableTravel: false);
        var (moving, delivered) = (await BiltyAsync(company), await BiltyAsync(company));
        await LoadAsync(company, await VehicleAsync(company), moving.Id, delivered.Id);
        await Repository.CreateVehicleAsync(company.TenantId, null, null, new SaveCargoVehicleRequest("PURGE-1", "Truck", 5_000m, new CargoDriver("Sample Driver", null)));
        await SendAsync(company, new DeliverBiltyCommand(delivered.Id, "Sample Receiver", null, null));
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            DELETE FROM TenantSubscriptions WHERE TenantId = @TenantId;
            UPDATE Tenants SET DeletedAt = SYSUTCDATETIME(), PurgeRequestedAt = SYSUTCDATETIME() WHERE Id = @TenantId;
            """, new { company.TenantId });

        using (var session = fixture.Open(company))
            await ((TenantPurgeService)session.Get<ITenantPurgeService>()).PurgeAsync(company.TenantId, default);

        foreach (var table in new[] { "Parties", "Consignments", "ConsignmentPackages", "Loads", "LoadPackages", "ConsignmentEvents", "VehicleDrivers", "NumberSequences" })
            (await CountAsync($"SELECT COUNT(1) FROM Cargo.{table} WHERE TenantId = @TenantId", new { company.TenantId })).Should().Be(0, table);
    }
}
