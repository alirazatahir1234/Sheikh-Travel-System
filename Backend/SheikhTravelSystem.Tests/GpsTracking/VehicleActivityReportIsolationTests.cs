using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// The Vehicle Activity Report must never cross a company boundary. Like the SG-01 history export
/// tests, the order of the checks and the SQL are pinned on their text: the vehicle is resolved
/// with the caller's TenantId before anything is loaded, and every query carries the tenant filter.
/// </summary>
public class VehicleActivityReportIsolationTests
{
    private static readonly string Backend = FindBackendRoot();
    private const string RepositoryFile = "GpsTrackingRepository.VehicleActivityReport.cs";
    private const string Method = "GetVehicleActivityReportAsync";

    [Fact]
    public void Another_companys_vehicle_is_answered_as_not_found_before_anything_is_loaded()
    {
        var body = MethodBody(RepositoryFile, Method);
        var resolve = body.IndexOf("tripVehicleQuery.ResolveVehicleAsync(", StringComparison.Ordinal);
        var notFound = body.IndexOf("FailResponse(\"Vehicle not found.\")", StringComparison.Ordinal);
        var load = body.IndexOf("BuildReplayResponseAsync(", StringComparison.Ordinal);
        var sql = body.IndexOf("dbFactory.CreateConnection()", StringComparison.Ordinal);

        resolve.Should().BeGreaterThan(0);
        notFound.Should().BeGreaterThan(resolve);
        load.Should().BeGreaterThan(notFound, "no position or Traccar call may happen before the ownership check");
        sql.Should().BeGreaterThan(notFound, "no report query may run before the ownership check");
    }

    [Fact]
    public void Vehicle_is_resolved_with_the_callers_tenant()
    {
        var sql = Normalize(MethodBody("TripVehicleQueryHelper.cs", "ResolveVehicleAsync"));

        sql.Should().Contain("tenantContext.GetRequiredTenantId()");
        sql.Should().Contain("WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0");
    }

    [Fact]
    public void Every_report_query_is_bound_to_the_tenant()
    {
        var sql = Normalize(MethodBody(RepositoryFile, Method));

        sql.Should().Contain("tenantContext.GetRequiredTenantId()");
        sql.Should().Contain("WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0");
        sql.Should().Contain("LEFT JOIN Branches b ON b.Id = v.BranchId AND b.TenantId = v.TenantId");
        sql.Should().Contain("AND dr.TenantId = v.TenantId AND dr.IsDeleted = 0");
        sql.Should().Contain("FROM Geofences WHERE IsDeleted = 0 AND IsActive = 1 AND TenantId = @TenantId");
        sql.Should().Contain("FROM GpsAlertRules WHERE TenantId = @TenantId");
        Regex.Matches(sql, "TenantId = tenantId").Count.Should().Be(3, "each of the three queries passes the resolved tenant");
    }

    [Fact]
    public void Tenant_never_comes_from_the_request()
    {
        typeof(GetVehicleActivityReportQuery).GetProperties()
            .Select(p => p.Name)
            .Should().NotContain(n => n.Contains("Tenant", StringComparison.OrdinalIgnoreCase));

        MethodBody(RepositoryFile, Method).Should().NotContain("request.Tenant");
    }

    [Fact]
    public void Report_never_shows_a_whole_imei()
    {
        var body = Normalize(MethodBody(RepositoryFile, Method));

        body.Should().Contain("imei[^Math.Min(4, imei.Length)..]", "only the last four digits leave the API");
    }

    [Fact]
    public void Endpoint_is_read_only_under_the_gps_view_permission()
    {
        var action = typeof(GpsTrackingController).GetMethod("GetVehicleActivityReport", BindingFlags.Public | BindingFlags.Instance);
        action.Should().NotBeNull();

        typeof(GpsTrackingController).GetCustomAttributes<RequirePermissionAttribute>(inherit: true)
            .Select(a => a.Policy)
            .Should().Contain(AnalyticsPermissions.GpsView);
    }

    // ---- helpers ------------------------------------------------------------------------------

    private static string MethodBody(string fileName, string methodName)
    {
        var path = Directory.EnumerateFiles(Backend, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/"));
        var text = File.ReadAllText(path);

        var declaration = Regex.Match(text, $@"\bTask\b[^;=]*?\s{Regex.Escape(methodName)}\s*\(");
        declaration.Success.Should().BeTrue(because: $"{fileName} must still define {methodName}");

        var open = text.IndexOf('{', declaration.Index);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0)
                return text[open..(i + 1)];
        }
        throw new InvalidOperationException($"Unbalanced braces in {fileName}::{methodName}");
    }

    private static string Normalize(string s) => Regex.Replace(s, @"\s+", " ");

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend/ root.");
    }
}
