using System.Text.RegularExpressions;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Assignments;
using SheikhTravelSystem.Application.Features.Assignments.ExtendAssignment;
using SheikhTravelSystem.Application.Features.Assignments.GetAssignmentById;

namespace SheikhTravelSystem.Tests.Assignments;

/// <summary>
/// GET /assignments/{id} and POST /assignments/{id}/extend (fleet-v2 assignment drawer):
/// the tenant always comes from ITenantContext, and another tenant's id behaves as "not found".
/// </summary>
public class AssignmentByIdAndExtendTests
{
    private const int HomeTenant = 7;
    private const int ForeignAssignmentId = 4242;

    [Fact]
    public async Task GetById_for_another_tenants_assignment_is_not_found()
    {
        var repo = new Mock<IAssignmentRepository>();
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(HomeTenant);
        // the repository anchors on v.TenantId, so a foreign id returns nothing
        repo.Setup(r => r.GetByIdAsync(HomeTenant, ForeignAssignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentListItemDto?)null);

        var handler = new GetAssignmentByIdQueryHandler(repo.Object, tenant.Object);
        var act = () => handler.Handle(new GetAssignmentByIdQuery(ForeignAssignmentId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        repo.Verify(r => r.GetByIdAsync(It.Is<int>(t => t != HomeTenant), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Extend_uses_the_jwt_tenant_and_stores_utc()
    {
        var repo = new Mock<IAssignmentRepository>();
        var tenant = new Mock<ITenantContext>();
        var user = new Mock<ICurrentUserService>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(HomeTenant);
        user.SetupGet(u => u.UserId).Returns(3);
        var newEnd = new DateTime(2030, 1, 2, 10, 0, 0, DateTimeKind.Unspecified);

        var handler = new ExtendAssignmentCommandHandler(repo.Object, tenant.Object, user.Object);
        var result = await handler.Handle(new ExtendAssignmentCommand(11, new ExtendAssignmentRequest(newEnd)), CancellationToken.None);

        result.Success.Should().BeTrue();
        repo.Verify(r => r.ExtendAsync(HomeTenant, 11, It.Is<DateTime>(d => d.Kind == DateTimeKind.Utc && d.Ticks == newEnd.Ticks),
            null, "3", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("GetByIdAsync", 1)]
    [InlineData("ExtendAsync", 2)]
    public void Assignment_sql_is_anchored_to_the_tenant(string method, int statements)
    {
        var body = Regex.Replace(MethodBody(method), @"\s+", " ");
        Regex.Matches(body, Regex.Escape("v.TenantId = @TenantId")).Count.Should().Be(statements,
            because: $"every statement in AssignmentRepository::{method} must be limited to the caller's tenant");
    }

    private static string MethodBody(string methodName)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "SheikhTravelSystem.Infrastructure", "Persistence", "Repositories", "AssignmentRepository.cs"));
        var text = File.ReadAllText(path);
        var m = Regex.Match(text, $@"public async Task(<[^>]+>)? {Regex.Escape(methodName)}\(");
        m.Success.Should().BeTrue(because: $"AssignmentRepository must define {methodName}");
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
