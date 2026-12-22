using System.Data;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Tests.Security.Sg01;

namespace SheikhTravelSystem.Tests.Platform;

/// <summary>
/// The branch and department in-use counts read UserRoles, GeofenceAssignments, MaintenanceRequests and
/// Cargo.Shipments as well as Users, Vehicles and Drivers. A wrong table or column name would make every
/// branch or department delete fail with a 500, and mocked-repository tests cannot see that, so these run the
/// real SQL. READ-ONLY: counts only, for ids that do not exist.
/// Opt-in like the SG-01 live-SQL tests: set SHEIKHGO_SG01_SQL_CONNECTION to a Development connection
/// string; without it the tests are reported as SKIPPED, never as passed.
/// </summary>
public class OrganizationUsageLiveSqlTests
{
    private sealed class LiveFactory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => new SqlConnection(connectionString);
    }

    private static PlatformRepository Repository()
    {
        var cs = Environment.GetEnvironmentVariable(Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName);
        if (string.IsNullOrWhiteSpace(cs))
            Assert.Fail($"{Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName} is not set.");
        return new PlatformRepository(new LiveFactory(cs!), Mock.Of<ITenantTimeZoneResolver>());
    }

    [LiveSqlFact]
    public async Task Branch_usage_query_executes_against_the_real_schema()
    {
        var usage = await Repository().GetBranchUsageAsync(tenantId: 1, branchId: int.MaxValue);

        usage.Should().BeEquivalentTo(new BranchUsage(), "no branch has this id, so nothing points at it");
    }

    [LiveSqlFact]
    public async Task Department_usage_query_executes_against_the_real_schema()
    {
        var usage = await Repository().GetDepartmentUsageAsync(tenantId: 1, departmentId: int.MaxValue);

        usage.Should().BeEquivalentTo(new DepartmentUsage(), "no department has this id, so nothing points at it");
    }
}
