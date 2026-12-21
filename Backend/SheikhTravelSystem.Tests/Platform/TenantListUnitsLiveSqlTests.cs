using System.Data;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.Security.Sg01;

namespace SheikhTravelSystem.Tests.Platform;

/// <summary>
/// L5: the new ActiveLicenceCount, LicensedUnits and UnitsInUse columns on the Companies list
/// must match billing's own numbers. READ-ONLY: no inserts, no transactions.
/// </summary>
public class TenantListUnitsLiveSqlTests
{
    private sealed class LiveFactory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => new SqlConnection(connectionString);
    }

    private static (PlatformRepository platform, SubscriptionRepository subscriptions) Repos()
    {
        var cs = Environment.GetEnvironmentVariable(Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName);
        if (string.IsNullOrWhiteSpace(cs))
            Assert.Fail($"{Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName} is not set.");
        var factory = new LiveFactory(cs!);
        return (
            new PlatformRepository(factory, Mock.Of<ITenantTimeZoneResolver>()),
            new SubscriptionRepository(factory));
    }

    [LiveSqlFact]
    public async Task Units_match_billing_for_every_company()
    {
        var (platform, subscriptions) = Repos();

        var tenants = await platform.GetAllTenantsAsync();
        var states = await subscriptions.GetAllStatesAsync();
        var stateByTenant = states.ToDictionary(s => s.TenantId);

        foreach (var t in tenants)
        {
            if (!stateByTenant.TryGetValue(t.Id, out var state))
            {
                // No subscription row: LicensedUnits should be null.
                t.LicensedUnits.Should().BeNull(
                    $"company {t.Id} ({t.Name}) has no subscription");
                continue;
            }

            t.UnitsInUse.Should().Be(state.UnitsInUse,
                $"company {t.Id} ({t.Name}) UnitsInUse should match billing");
            t.LicensedUnits.Should().Be(state.LicensedUnits,
                $"company {t.Id} ({t.Name}) LicensedUnits should match billing");
        }
    }

    [LiveSqlFact]
    public async Task Scope_query_returns_nothing_for_a_nonexistent_tenant()
    {
        var (platform, _) = Repos();

        var rows = await platform.GetTenantByScopeAsync(int.MaxValue);
        rows.Should().BeEmpty("no company has id int.MaxValue");
    }

    [LiveSqlFact]
    public async Task Scope_query_returns_one_row_equal_to_the_full_list()
    {
        var (platform, _) = Repos();

        var allTenants = await platform.GetAllTenantsAsync();
        // Pick the first two non-platform tenants (or as many as exist).
        var sample = allTenants.Where(t => t.Id > 1).Take(2).ToList();

        foreach (var expected in sample)
        {
            var scoped = await platform.GetTenantByScopeAsync(expected.Id);
            scoped.Should().HaveCount(1);

            var actual = scoped[0];
            actual.Id.Should().Be(expected.Id);
            actual.UnitsInUse.Should().Be(expected.UnitsInUse);
            actual.LicensedUnits.Should().Be(expected.LicensedUnits);
            actual.ActiveLicenceCount.Should().Be(expected.ActiveLicenceCount);
            actual.ActiveVehicleCount.Should().Be(expected.ActiveVehicleCount);
        }
    }

    [LiveSqlFact]
    public async Task UnitsInUse_is_max_of_vehicles_and_licences()
    {
        var (platform, _) = Repos();

        var tenants = await platform.GetAllTenantsAsync();
        foreach (var t in tenants)
        {
            t.UnitsInUse.Should().Be(
                Math.Max(t.ActiveVehicleCount, t.ActiveLicenceCount),
                $"company {t.Id} ({t.Name}) UnitsInUse = max(vehicles, licences)");
        }
    }
}
