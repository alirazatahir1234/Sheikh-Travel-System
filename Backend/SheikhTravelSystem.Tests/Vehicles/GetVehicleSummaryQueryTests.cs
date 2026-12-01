using System.Text.RegularExpressions;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Application.Features.Vehicles.Queries.GetVehicleSummary;

namespace SheikhTravelSystem.Tests.Vehicles;

/// <summary>
/// Register KPIs come from one tenant-scoped SQL aggregate, never from another tenant's fleet.
/// </summary>
public class GetVehicleSummaryQueryTests
{
    private const int HomeTenant = 7;
    private const int OtherTenant = 9;

    [Fact]
    public async Task Handle_queries_only_the_resolved_tenant()
    {
        var repo = new Mock<IVehicleRepository>();
        var scope = new Mock<IPlatformScope>();
        var currentUser = new Mock<ICurrentUserService>();
        var dataScope = new Mock<IDataScopeEngine>();

        scope.Setup(s => s.ResolveTenantId(null)).Returns(HomeTenant);
        currentUser.SetupGet(c => c.UserId).Returns((int?)null);
        repo.Setup(r => r.GetSummaryAsync(HomeTenant, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VehicleSummaryDto { TotalFleet = 4 });

        var handler = new GetVehicleSummaryQueryHandler(repo.Object, scope.Object, currentUser.Object, dataScope.Object);
        var result = await handler.Handle(new GetVehicleSummaryQuery(), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data!.TotalFleet.Should().Be(4);
        repo.Verify(r => r.GetSummaryAsync(OtherTenant, It.IsAny<DataScopeResult?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_with_foreign_tenant_returns_nothing_when_scope_rejects_it()
    {
        var repo = new Mock<IVehicleRepository>();
        var scope = new Mock<IPlatformScope>();
        var currentUser = new Mock<ICurrentUserService>();
        var dataScope = new Mock<IDataScopeEngine>();

        scope.Setup(s => s.ResolveTenantId(OtherTenant)).Throws(new InvalidOperationException("no access"));

        var handler = new GetVehicleSummaryQueryHandler(repo.Object, scope.Object, currentUser.Object, dataScope.Object);
        var act = () => handler.Handle(new GetVehicleSummaryQuery(OtherTenant), CancellationToken.None);

        await act.Should().ThrowAsync<Exception>();
        repo.Verify(r => r.GetSummaryAsync(It.IsAny<int>(), It.IsAny<DataScopeResult?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Summary_sql_is_anchored_to_the_tenant()
    {
        var body = Regex.Replace(MethodBody("VehicleRepository.cs", "GetSummaryAsync"), @"\s+", " ");
        body.Should().Contain("\"v.TenantId = @TenantId\"", because: "every vehicle row in the KPI must belong to the caller's tenant");
        body.Should().Contain("m.TenantId = @TenantId", because: "maintenance rows joined into the KPI must not leak across tenants");
    }

    private static string MethodBody(string fileName, string methodName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? backend = null;
        while (dir is not null && backend is null)
        {
            var candidate = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(candidate, "SheikhTravelSystem.Infrastructure"))) backend = candidate;
            dir = dir.Parent;
        }
        backend.Should().NotBeNull();
        var path = Directory.EnumerateFiles(backend!, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/"));
        var text = File.ReadAllText(path);
        var m = Regex.Match(text, $@"\bTask\b[^;=]*?\s{Regex.Escape(methodName)}\s*\(");
        m.Success.Should().BeTrue();
        var open = text.IndexOf('{', m.Index);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[open..(i + 1)];
        }
        throw new InvalidOperationException("Unbalanced braces");
    }
}
