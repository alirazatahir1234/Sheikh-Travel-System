using FluentAssertions;
using Microsoft.Data.SqlClient;
using Dapper;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using SheikhTravelSystem.Tests.Security.Sg01;
using System.Data;

namespace SheikhTravelSystem.Tests.GuardianAi;

/// <summary>
/// Tenant-isolation checks for the Guardian AI repositories, run against a Development SQL Server.
/// READ-ONLY (SELECT only, no writes, no migrations).
///
/// Every read method is called twice: once with a tenant id that owns nothing (<see cref="ForeignTenantId"/>),
/// which must return no rows, and once with a real tenant taken from <c>Vehicles</c>, where every returned row
/// must carry that tenant's id (an empty result is fine: a tenant with no Guardian data proves nothing leaked either). Opt-in like the SG-01 live-SQL tests:
///   SHEIKHGO_SG01_SQL_CONNECTION  — Development connection string (from your user-secrets; never production)
///   SHEIKHGO_SG01_REQUIRE_LIVE_SQL=1 — fail instead of soft-skipping when the connection is missing
/// Without the connection string the tests are reported as SKIPPED via <see cref="LiveSqlFactAttribute"/>.
/// </summary>
public class GuardianTenantIsolationLiveSqlTests
{
    private const int ForeignTenantId = int.MaxValue;

    private static string Connection()
    {
        var cs = Environment.GetEnvironmentVariable(Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName);
        if (string.IsNullOrWhiteSpace(cs))
            Assert.Fail($"{Sg01GpsIngestFactsLiveSqlTests.RequireEnvName}=1 but {Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName} is not set.");
        return cs!;
    }

    private sealed class SqlConnectionFactory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => new SqlConnection(connectionString);
    }

    private static async Task<(int TenantId, int VehicleId)> RealTenantAndVehicleAsync(string cs)
    {
        await using var connection = new SqlConnection(cs);
        var row = await connection.QueryFirstOrDefaultAsync<(int Id, int TenantId)>(
            "SELECT TOP 1 Id, TenantId FROM Vehicles WHERE IsDeleted = 0 AND TenantId IS NOT NULL ORDER BY Id");
        row.Id.Should().BeGreaterThan(0,
            "the live check needs at least one non-deleted vehicle with a TenantId in the Development database");
        return (row.TenantId, row.Id);
    }

    private static GuardianSecurityRepository Phase1(string cs) =>
        new(new SqlConnectionFactory(cs), new GuardianRiskScorer(), new Mock<ITenantTimeZoneResolver>().Object);

    private static GuardianPhase2Repository Phase2(string cs) =>
        new(new SqlConnectionFactory(cs), new GuardianEscalationPlanner());

    private static GuardianPhase3Repository Phase3(string cs) =>
        new(new SqlConnectionFactory(cs), new GuardianAnomalyDetector(), Phase1(cs));

    // ---- Phase 1: GuardianSecurityRepository -------------------------------------------------

    [LiveSqlFact]
    public async Task Overview_returns_no_vehicles_for_a_foreign_tenant_and_only_own_vehicles_for_a_real_one()
    {
        var cs = Connection();
        var (tenantId, _) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase1(cs);

        var foreign = await repo.GetOverviewAsync(ForeignTenantId);
        foreign.Vehicles.Should().BeEmpty();
        foreign.TotalProtectedVehicles.Should().Be(0);
        foreign.ArmedVehicles.Should().Be(0);
        foreign.ActiveSecurityAlerts.Should().Be(0);

        var own = await repo.GetOverviewAsync(tenantId);
        own.Vehicles.Where(v => v.TenantId != tenantId).Should().BeEmpty();
    }

    [LiveSqlFact]
    public async Task Alerts_are_scoped_to_the_tenant()
    {
        var cs = Connection();
        var (tenantId, _) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase1(cs);

        (await repo.GetAlertsAsync(ForeignTenantId, status: null)).Should().BeEmpty();
        (await repo.GetAlertsAsync(tenantId, status: null)).Where(a => a.TenantId != tenantId).Should().BeEmpty();
    }

    [LiveSqlFact]
    public async Task Tamper_events_are_scoped_to_the_tenant()
    {
        var cs = Connection();
        var (tenantId, _) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase1(cs);

        (await repo.GetTamperEventsAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetTamperEventsAsync(tenantId)).Where(t => t.TenantId != tenantId).Should().BeEmpty();
    }

    [LiveSqlFact]
    public async Task Rules_for_a_foreign_tenant_contain_only_global_defaults()
    {
        var cs = Connection();
        var (tenantId, _) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase1(cs);

        // Global rules (TenantId NULL) are platform-scope and are expected; another tenant's overrides are not.
        (await repo.GetRulesAsync(ForeignTenantId)).Where(r => r.TenantId != null).Should().BeEmpty();
        (await repo.GetRulesAsync(tenantId)).Where(r => r.TenantId != null && r.TenantId != tenantId).Should().BeEmpty();
    }

    [LiveSqlFact]
    public async Task Kpis_for_a_foreign_tenant_are_all_zero()
    {
        var cs = Connection();
        var repo = Phase1(cs);

        var kpis = await repo.GetKpisAsync(ForeignTenantId);
        kpis.ActiveProtectedVehicles.Should().Be(0);
        kpis.ArmedVehicles.Should().Be(0);
        kpis.TotalAlerts30d.Should().Be(0);
    }

    // ---- Phase 2: GuardianPhase2Repository ---------------------------------------------------

    [LiveSqlFact]
    public async Task Risk_assessments_deliveries_incidents_audit_logs_and_operators_are_scoped_to_the_tenant()
    {
        var cs = Connection();
        var (tenantId, _) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase2(cs);

        (await repo.GetRiskAssessmentsAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetDeliveriesAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetTheftIncidentsAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetAuditLogsAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetOperatorsAsync(ForeignTenantId)).Should().BeEmpty();

        (await repo.GetRiskAssessmentsAsync(tenantId)).Where(r => r.TenantId != tenantId).Should().BeEmpty();
        (await repo.GetDeliveriesAsync(tenantId)).Where(d => d.TenantId != tenantId).Should().BeEmpty();
        (await repo.GetTheftIncidentsAsync(tenantId)).Where(i => i.TenantId != tenantId).Should().BeEmpty();
        (await repo.GetAuditLogsAsync(tenantId)).Where(l => l.TenantId != tenantId).Should().BeEmpty();
        (await repo.GetOperatorsAsync(tenantId)).Where(o => o.TenantId != tenantId).Should().BeEmpty();
    }

    [LiveSqlFact]
    public async Task Emergency_contacts_of_a_real_vehicle_are_invisible_to_a_foreign_tenant()
    {
        var cs = Connection();
        var (tenantId, vehicleId) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase2(cs);

        (await repo.GetEmergencyContactsAsync(ForeignTenantId, vehicleId)).Should().BeEmpty();
        (await repo.GetEmergencyContactsAsync(tenantId, vehicleId)).Where(c => c.TenantId != tenantId).Should().BeEmpty();
    }

    // ---- Phase 3: GuardianPhase3Repository ---------------------------------------------------

    [LiveSqlFact]
    public async Task Device_health_immobilization_commands_and_unknown_alarms_are_scoped_to_the_tenant()
    {
        var cs = Connection();
        var (tenantId, _) = await RealTenantAndVehicleAsync(cs);
        var repo = Phase3(cs);

        (await repo.GetDeviceHealthHistoryAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetImmobilizationCommandsAsync(ForeignTenantId)).Should().BeEmpty();
        (await repo.GetUnknownAlarmLogsAsync(ForeignTenantId)).Should().BeEmpty();

        (await repo.GetDeviceHealthHistoryAsync(tenantId)).Where(h => h.TenantId != tenantId).Should().BeEmpty();
        (await repo.GetImmobilizationCommandsAsync(tenantId)).Where(c => c.TenantId != tenantId).Should().BeEmpty();
        (await repo.GetUnknownAlarmLogsAsync(tenantId)).Where(u => u.TenantId != tenantId).Should().BeEmpty();
    }
}
