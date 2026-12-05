using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianAiToolsTests
{
    [Fact]
    public async Task GuardianSecurityOverviewTool_ReturnsOverviewForTenant()
    {
        var repo = new Mock<IGuardianSecurityRepository>();
        repo.Setup(r => r.GetOverviewAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GuardianOverviewDto(4, 2, 3, 1, 1, 0, 1, []));

        var tool = new GuardianSecurityOverviewTool(repo.Object);
        tool.RequiredPermission.Should().Be(GuardianPermissions.View);

        var ctx = new AiToolExecutionContext(TenantId: 5, UserId: 10, IsPlatformSuperAdmin: false);
        var result = await tool.ExecuteAsync(ctx, new Dictionary<string, object?>());

        result.Success.Should().BeTrue();
        result.Summary.Should().Contain("4 vehicles (2 armed)");
    }

    [Fact]
    public async Task GuardianTheftIncidentsTool_ReturnsIncidents()
    {
        var phase2 = new Mock<IGuardianPhase2Repository>();
        phase2.Setup(r => r.GetTheftIncidentsAsync(null, null, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new TheftIncidentDto(
                    1, 5, "SG-INC-20261205-1234", 10, "Hilux", "LEA-2024", "Ali", "862292058090598",
                    31.52, 74.35, "Lahore", DateTime.UtcNow, "Open", null, "tok", DateTime.UtcNow.AddDays(7), null, null, null)
            ]);

        var tool = new GuardianTheftIncidentsTool(phase2.Object);
        var ctx = new AiToolExecutionContext(TenantId: 1, UserId: 1, IsPlatformSuperAdmin: true);
        var result = await tool.ExecuteAsync(ctx, new Dictionary<string, object?>());

        result.Success.Should().BeTrue();
        result.Summary.Should().Contain("1 theft incident");
    }
}
