using System.Data;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H5-RATE-LOOKUP: a booking or quote answered HTTP 500 as soon as two active rates matched — the fleet
/// default beside a vehicle rate, or a newer rate beside an older one. The lookup must return exactly one rate.
/// </summary>
public class RentalRateLookupTests
{
    private const int Tenant = 7;
    private const int Vehicle = 42;

    private static DataTable Rates(params (int Id, int? VehicleId, decimal Amount)[] rows)
    {
        var table = new DataTable();
        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("VehicleId", typeof(int));
        table.Columns.Add("VehicleName", typeof(string));
        table.Columns.Add("RegistrationNumber", typeof(string));
        table.Columns.Add("RateType", typeof(string));
        table.Columns.Add("Amount", typeof(decimal));
        table.Columns.Add("DepositAmount", typeof(decimal));
        table.Columns.Add("Currency", typeof(string));
        table.Columns.Add("IsActive", typeof(bool));
        table.Columns.Add("Notes", typeof(string));
        foreach (var (id, vehicleId, amount) in rows)
            table.Rows.Add(id, (object?)vehicleId ?? DBNull.Value, DBNull.Value, DBNull.Value,
                RentalRateTypes.Daily, amount, 0m, "PKR", true, DBNull.Value);
        return table;
    }

    [Fact]
    public async Task Two_matching_active_rates_give_the_first_in_precedence_order_instead_of_an_exception()
    {
        // What SQL Server hands back for the lookup's ORDER BY when no row limit applies:
        // the vehicle's own rate first, then the fleet default.
        var db = new ScriptedRentalDb(_ => Rates((12, Vehicle, 7000m), (3, null, 5000m)));
        var repository = new RentalRepository(db);

        var rate = await repository.FindBestRateAsync(Tenant, Vehicle, RentalRateTypes.Daily);

        rate.Should().NotBeNull();
        rate!.Id.Should().Be(12);
        rate.VehicleId.Should().Be(Vehicle);
        rate.Amount.Should().Be(7000m);
    }

    [Fact]
    public async Task The_lookup_asks_for_one_row_vehicle_rate_first_then_newest_inside_the_company()
    {
        var db = new ScriptedRentalDb(_ => Rates((12, Vehicle, 7000m)));
        var repository = new RentalRepository(db);

        await repository.FindBestRateAsync(Tenant, Vehicle, " Daily ");

        var (sql, parameters) = db.Executed.Should().ContainSingle().Subject;
        var flat = string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        flat.Should().Contain("r.TenantId = @TenantId");
        flat.Should().Contain("r.IsDeleted = 0 AND r.IsActive = 1");
        flat.Should().Contain("(r.VehicleId = @VehicleId OR r.VehicleId IS NULL)");
        flat.Should().EndWith(
            "ORDER BY CASE WHEN r.VehicleId = @VehicleId THEN 0 ELSE 1 END, r.Id DESC OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY");
        parameters["TenantId"].Should().Be(Tenant);
        parameters["VehicleId"].Should().Be(Vehicle);
        parameters["RateType"].Should().Be("Daily");
    }

    [Fact]
    public async Task A_rate_of_zero_is_never_chosen_so_a_zero_vehicle_rate_cannot_beat_a_priced_fleet_default()
    {
        // Rates saved before amounts had to be above zero can be 0 and still active. The vehicle's own rate is
        // ranked first, so without this filter in the lookup a zero vehicle rate beside a fleet default of 5000
        // priced the booking at 0 (the live-SQL test proves the fleet default is chosen instead).
        var db = new ScriptedRentalDb(_ => null);
        var repository = new RentalRepository(db);

        await repository.FindBestRateAsync(Tenant, Vehicle, RentalRateTypes.Daily);

        var (sql, _) = db.Executed.Should().ContainSingle().Subject;
        var flat = string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        flat.Should().Contain("WHERE r.TenantId = @TenantId AND r.IsDeleted = 0 AND r.IsActive = 1 AND r.Amount > 0 AND");
    }

    [Fact]
    public async Task No_matching_rate_is_null()
    {
        var repository = new RentalRepository(new ScriptedRentalDb(_ => null));

        (await repository.FindBestRateAsync(Tenant, Vehicle, RentalRateTypes.Daily)).Should().BeNull();
    }
}
