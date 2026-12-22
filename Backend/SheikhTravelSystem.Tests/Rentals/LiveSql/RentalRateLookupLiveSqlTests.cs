using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Rentals.LiveSql;

/// <summary>
/// QA H5-RATE-LOOKUP on a real SQL Server: which rate prices a booking when several active rates match, and
/// that another company's rate is never the answer. Rates are test data made by the test itself.
/// Skipped without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class RentalRateLookupLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private async Task<int> AddRateAsync(int tenantId, int? vehicleId, string rateType, decimal amount, bool isActive = true)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>("""
            INSERT INTO RentalRates (TenantId, VehicleId, RateType, Amount, IsActive)
            OUTPUT INSERTED.Id VALUES (@TenantId, @VehicleId, @RateType, @Amount, @IsActive);
            """, new { TenantId = tenantId, VehicleId = vehicleId, RateType = rateType, Amount = amount, IsActive = isActive });
    }

    [TravelLiveSqlFact]
    public async Task Vehicle_rate_beats_the_fleet_default_and_the_newest_wins_among_equals()
    {
        var repository = new RentalRepository(fixture.Factory);
        var tenant = fixture.A.TenantId;
        // Vehicle ids only this test uses: RentalRates has no foreign key to Vehicles.
        const int vehicleWithOwnRate = 910_001;
        const int vehicleOnFleetRate = 910_002;

        await AddRateAsync(tenant, null, RentalRateTypes.Weekly, 30_000m);
        var newestFleet = await AddRateAsync(tenant, null, RentalRateTypes.Weekly, 32_000m);
        await AddRateAsync(tenant, vehicleWithOwnRate, RentalRateTypes.Weekly, 40_000m);
        var newestVehicle = await AddRateAsync(tenant, vehicleWithOwnRate, RentalRateTypes.Weekly, 45_000m);
        // Newer still, but switched off: never chosen.
        await AddRateAsync(tenant, vehicleWithOwnRate, RentalRateTypes.Weekly, 1m, isActive: false);

        var own = await repository.FindBestRateAsync(tenant, vehicleWithOwnRate, RentalRateTypes.Weekly);
        own!.Id.Should().Be(newestVehicle);
        own.Amount.Should().Be(45_000m);

        var fleet = await repository.FindBestRateAsync(tenant, vehicleOnFleetRate, RentalRateTypes.Weekly);
        fleet!.Id.Should().Be(newestFleet);
        fleet.Amount.Should().Be(32_000m);
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_rate_is_never_returned()
    {
        var repository = new RentalRepository(fixture.Factory);
        const int vehicle = 910_003;

        await AddRateAsync(fixture.B.TenantId, vehicle, RentalRateTypes.Hourly, 900m);
        await AddRateAsync(fixture.B.TenantId, null, RentalRateTypes.Hourly, 800m);

        (await repository.FindBestRateAsync(fixture.A.TenantId, vehicle, RentalRateTypes.Hourly)).Should().BeNull();
    }
}
