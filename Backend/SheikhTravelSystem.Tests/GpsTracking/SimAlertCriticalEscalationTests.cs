using System.IO;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using Xunit;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class SimAlertCriticalEscalationTests
{
    [Fact]
    public void Service_interface_exposes_SweepCriticalEscalationsAsync()
    {
        var method = typeof(IGpsSimAlertService).GetMethod(nameof(IGpsSimAlertService.SweepCriticalEscalationsAsync));
        method.Should().NotBeNull("Phase 2 adds this method to the SimAlert service interface");
        method!.GetParameters().Select(p => p.Name).Should().Contain(new[] { "escalationAfter", "batchSize", "ct" });
    }

    [Fact]
    public void Migration_adds_escalation_columns_and_sweep_index()
    {
        var source = ReadMigrationSource(nameof(SimAlertCriticalEscalationMigration));
        source.Should().Contain("EscalatedAtUtc DATETIME2 NULL");
        source.Should().Contain("EscalationReason NVARCHAR(200) NULL");
        source.Should().Contain("IX_GpsAlerts_EventLogs_CriticalSweep");
        source.Should().Contain("Priority = N'Critical'");
    }

    [Fact]
    public void Migration_is_registered_after_SimAlert_schema()
    {
        var source = ReadMigrationSource(nameof(DatabaseMigrationRegistry));
        var schemaIdx = source.IndexOf("GpsTrackerSimAlertSystemMigration.ApplyAsync");
        var escalationIdx = source.IndexOf("SimAlertCriticalEscalationMigration.ApplyAsync");

        schemaIdx.Should().BePositive("the schema migration must be registered");
        escalationIdx.Should().BePositive("Phase 2 escalation migration must be registered");
        escalationIdx.Should().BeGreaterThan(schemaIdx, "escalation runs after the schema it alters");
    }

    [Fact]
    public void Hosted_service_calls_sweep_each_tick()
    {
        var source = ReadInfrastructureSource("Services/Gps/GpsSimAlertQueueWorkerHostedService.cs");
        source.Should().Contain("SweepCriticalEscalationsAsync");
    }

    private static string ReadMigrationSource(string className)
    {
        var repoRoot = FindRepoRoot();
        var path = Path.Combine(
            repoRoot,
            "Backend",
            "SheikhTravelSystem.Infrastructure",
            "Persistence",
            "Migrations",
            $"{className}.cs");
        return File.ReadAllText(path);
    }

    private static string ReadInfrastructureSource(string relativePath)
    {
        var repoRoot = FindRepoRoot();
        var path = Path.Combine(repoRoot, "Backend", "SheikhTravelSystem.Infrastructure", relativePath);
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(Assembly.GetExecutingAssembly().Location).Parent;
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Backend"))
                && Directory.Exists(Path.Combine(dir.FullName, "Frontend")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Cannot locate repository root (Backend+Frontend) from test bin.");
    }
}
