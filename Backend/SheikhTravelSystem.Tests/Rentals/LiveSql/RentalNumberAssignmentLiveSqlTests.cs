using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Rentals.LiveSql;

/// <summary>
/// QA H-X4 on a real SQL Server: bookings created at the same moment in one company all get their own rental
/// number and none fails on the unique key. Skipped without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class RentalNumberAssignmentLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly DateTime Start = new(2027, 6, 1, 9, 0, 0, DateTimeKind.Utc);

    private Task<int> CreateAsync(int tenantId, int vehicleId)
        => new RentalRepository(fixture.Factory).CreateBookingAsync(
            tenantId,
            new CreateRentalBookingDto(1, vehicleId, null, RentalRateTypes.Daily, Start, Start.AddDays(1)),
            1000m, 0m, 1000m, null, number => $"Agreement {number}", createdBy: null);

    [TravelLiveSqlFact]
    public async Task Twenty_bookings_created_at_once_get_twenty_different_numbers()
    {
        var tenant = fixture.A.TenantId;

        var ids = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => CreateAsync(tenant, 940_000 + i))));

        ids.Should().OnlyHaveUniqueItems();
        await using var db = fixture.OpenDb();
        var rows = (await db.QueryAsync<(string RentalNumber, string AgreementText)>(
            "SELECT RentalNumber, AgreementText FROM RentalBookings WHERE TenantId = @TenantId AND Id IN @Ids",
            new { TenantId = tenant, Ids = ids })).ToList();
        rows.Should().HaveCount(20);
        rows.Select(r => r.RentalNumber).Should().OnlyHaveUniqueItems();
        rows.Should().OnlyContain(r => r.RentalNumber.StartsWith($"RNT-{tenant}-") && r.AgreementText == $"Agreement {r.RentalNumber}");
    }

    [TravelLiveSqlFact]
    public async Task Each_company_numbers_its_own_bookings()
    {
        var a = await CreateAsync(fixture.A.TenantId, 941_001);
        var b = await CreateAsync(fixture.B.TenantId, 941_001);

        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<string>("SELECT RentalNumber FROM RentalBookings WHERE Id = @Id", new { Id = a }))
            .Should().StartWith($"RNT-{fixture.A.TenantId}-");
        (await db.ExecuteScalarAsync<string>("SELECT RentalNumber FROM RentalBookings WHERE Id = @Id", new { Id = b }))
            .Should().StartWith($"RNT-{fixture.B.TenantId}-");
    }
}
