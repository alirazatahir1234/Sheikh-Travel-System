using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Tests.Platform;

/// <summary>
/// Users, vehicles and drivers point at their branch and department by a plain id (no foreign key), so a
/// delete used to leave them filed under something that no longer exists. So do role scopes (UserRoles),
/// geofence assignments, maintenance requests and cargo shipments. A branch or department that is still in
/// use is now refused with a message that says what to move first, or to keep it when records are on file.
/// </summary>
public class OrganizationDeleteGuardTests
{
    private const int TenantId = 4;
    private const int OtherTenantId = 9;

    private readonly Mock<IPlatformRepository> _repo = new(MockBehavior.Strict);
    private readonly Mock<ITenantContext> _tenant = new();
    private readonly Mock<IPlatformScope> _scope = new();

    public OrganizationDeleteGuardTests()
    {
        _tenant.Setup(t => t.GetRequiredTenantId()).Returns(TenantId);
    }

    // ── the rule ──────────────────────────────────────────────────────────

    [Fact]
    public void Branch_rule_lists_everything_that_is_still_filed_under_the_branch()
    {
        var act = () => OrganizationDeleteRules.EnsureBranchCanBeDeleted(
            new BranchUsage { Users = 3, Vehicles = 2, Drivers = 1, ChildBranches = 1 });

        act.Should().Throw<ConflictException>()
            .WithMessage("This branch still has 3 users, 2 vehicles, 1 driver and 1 sub-branch. Move them to another branch before deleting it.")
            .Which.Code.Should().Be(OrganizationDeleteRules.BranchInUseCode);
    }

    [Theory]
    [InlineData(1, 0, 0, 0, "This branch still has 1 user. Move them to another branch before deleting it.")]
    [InlineData(0, 5, 0, 0, "This branch still has 5 vehicles. Move them to another branch before deleting it.")]
    [InlineData(0, 0, 2, 0, "This branch still has 2 drivers. Move them to another branch before deleting it.")]
    [InlineData(0, 0, 0, 2, "This branch still has 2 sub-branches. Move them to another branch before deleting it.")]
    [InlineData(2, 0, 1, 0, "This branch still has 2 users and 1 driver. Move them to another branch before deleting it.")]
    public void Branch_rule_names_only_what_is_there(int users, int vehicles, int drivers, int children, string expected)
    {
        var act = () => OrganizationDeleteRules.EnsureBranchCanBeDeleted(
            new BranchUsage { Users = users, Vehicles = vehicles, Drivers = drivers, ChildBranches = children });

        act.Should().Throw<ConflictException>().WithMessage(expected);
    }

    [Theory]
    [InlineData(1, 0, "This branch still has 1 role assignment. Move them to another branch before deleting it.")]
    [InlineData(0, 2, "This branch still has 2 geofence assignments. Move them to another branch before deleting it.")]
    [InlineData(3, 1, "This branch still has 3 role assignments and 1 geofence assignment. Move them to another branch before deleting it.")]
    public void Role_and_geofence_assignments_scoped_to_the_branch_block_the_delete(int roles, int geofences, string expected)
    {
        // A role scoped to the branch (UserRoles.BranchId) would leave that user's data scope pointing nowhere,
        // and a geofence assigned to it would keep a dead assignment, even when no user, vehicle or driver is filed there.
        var act = () => OrganizationDeleteRules.EnsureBranchCanBeDeleted(
            new BranchUsage { RoleAssignments = roles, GeofenceAssignments = geofences });

        act.Should().Throw<ConflictException>().WithMessage(expected)
            .Which.Code.Should().Be(OrganizationDeleteRules.BranchInUseCode);
    }

    [Theory]
    [InlineData(0, 5, 0, "This branch still has 5 maintenance requests. Records on file keep it in use: set the branch to Inactive instead of deleting it.")]
    [InlineData(0, 0, 1, "This branch still has 1 cargo shipment. Records on file keep it in use: set the branch to Inactive instead of deleting it.")]
    [InlineData(2, 1, 0, "This branch still has 2 users and 1 maintenance request. Records on file keep it in use: set the branch to Inactive instead of deleting it.")]
    public void Records_filed_under_a_branch_keep_it_and_say_to_set_it_inactive(int users, int maintenance, int cargo, string expected)
    {
        var act = () => OrganizationDeleteRules.EnsureBranchCanBeDeleted(
            new BranchUsage { Users = users, MaintenanceRequests = maintenance, CargoShipments = cargo });

        act.Should().Throw<ConflictException>().WithMessage(expected);
    }

    [Theory]
    [InlineData(2, 1, 0, "This department still has 2 role assignments and 1 geofence assignment. Move them to another department before deleting it.")]
    [InlineData(0, 0, 3, "This department still has 3 maintenance requests. Records on file keep it in use, so it cannot be deleted.")]
    public void Department_assignments_and_records_block_the_delete(int roles, int geofences, int maintenance, string expected)
    {
        var act = () => OrganizationDeleteRules.EnsureDepartmentCanBeDeleted(
            new DepartmentUsage { RoleAssignments = roles, GeofenceAssignments = geofences, MaintenanceRequests = maintenance });

        act.Should().Throw<ConflictException>().WithMessage(expected)
            .Which.Code.Should().Be(OrganizationDeleteRules.DepartmentInUseCode);
    }

    [Fact]
    public void An_unused_branch_or_department_may_be_deleted()
    {
        var branch = () => OrganizationDeleteRules.EnsureBranchCanBeDeleted(new BranchUsage());
        var department = () => OrganizationDeleteRules.EnsureDepartmentCanBeDeleted(new DepartmentUsage());

        branch.Should().NotThrow();
        department.Should().NotThrow();
    }

    [Fact]
    public void Department_rule_says_what_to_move_first()
    {
        var act = () => OrganizationDeleteRules.EnsureDepartmentCanBeDeleted(
            new DepartmentUsage { Users = 4, Vehicles = 0, Drivers = 1 });

        act.Should().Throw<ConflictException>()
            .WithMessage("This department still has 4 users and 1 driver. Move them to another department before deleting it.")
            .Which.Code.Should().Be(OrganizationDeleteRules.DepartmentInUseCode);
    }

    // ── company-level endpoints (tenant from the caller's context) ─────────

    [Fact]
    public async Task Deleting_a_branch_that_still_has_users_is_refused_and_nothing_is_deleted()
    {
        _repo.Setup(r => r.GetBranchUsageAsync(TenantId, 12, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchUsage { Users = 2 });
        var handler = new DeleteBranchCommandHandler(_repo.Object, _tenant.Object);

        var act = () => handler.Handle(new DeleteBranchCommand(12), CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("This branch still has 2 users.*");
        // Strict mock: DeleteBranchAsync was never set up, so reaching it would have failed the test.
        _repo.Verify(r => r.DeleteBranchAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Deleting_a_branch_that_only_scopes_a_role_is_refused()
    {
        // The review's case: a branch manager's home branch is HQ, but their role is scoped to North. North has no
        // users, vehicles or drivers of its own; deleting it used to pass and leave that role scoped to nothing.
        _repo.Setup(r => r.GetBranchUsageAsync(TenantId, 31, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchUsage { RoleAssignments = 1 });
        var handler = new DeleteBranchCommandHandler(_repo.Object, _tenant.Object);

        var act = () => handler.Handle(new DeleteBranchCommand(31), CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("This branch still has 1 role assignment.*");
        _repo.Verify(r => r.DeleteBranchAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Deleting_an_unused_branch_checks_and_deletes_in_the_callers_company_only()
    {
        _repo.Setup(r => r.GetBranchUsageAsync(TenantId, 12, It.IsAny<CancellationToken>())).ReturnsAsync(new BranchUsage());
        _repo.Setup(r => r.DeleteBranchAsync(TenantId, 12, It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var handler = new DeleteBranchCommandHandler(_repo.Object, _tenant.Object);

        var result = await handler.Handle(new DeleteBranchCommand(12), CancellationToken.None);

        result.Success.Should().BeTrue();
        _repo.Verify(r => r.GetBranchUsageAsync(TenantId, 12, It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(r => r.DeleteBranchAsync(TenantId, 12, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_branch_of_another_company_is_not_found()
    {
        // The repository filters on the caller's company, so another company's branch has no usage and deletes nothing.
        _repo.Setup(r => r.GetBranchUsageAsync(TenantId, 77, It.IsAny<CancellationToken>())).ReturnsAsync(new BranchUsage());
        _repo.Setup(r => r.DeleteBranchAsync(TenantId, 77, It.IsAny<CancellationToken>())).ReturnsAsync(0);
        var handler = new DeleteBranchCommandHandler(_repo.Object, _tenant.Object);

        var act = () => handler.Handle(new DeleteBranchCommand(77), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Deleting_a_department_that_still_has_staff_is_refused_and_nothing_is_deleted()
    {
        _repo.Setup(r => r.GetDepartmentUsageAsync(TenantId, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentUsage { Users = 1, Vehicles = 3 });
        var handler = new DeleteDepartmentCommandHandler(_repo.Object, _tenant.Object);

        var act = () => handler.Handle(new DeleteDepartmentCommand(5), CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>())
            .WithMessage("This department still has 1 user and 3 vehicles. Move them to another department before deleting it.");
        _repo.Verify(r => r.DeleteDepartmentAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Deleting_an_unused_department_deletes_it()
    {
        _repo.Setup(r => r.GetDepartmentUsageAsync(TenantId, 5, It.IsAny<CancellationToken>())).ReturnsAsync(new DepartmentUsage());
        _repo.Setup(r => r.DeleteDepartmentAsync(TenantId, 5, It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var handler = new DeleteDepartmentCommandHandler(_repo.Object, _tenant.Object);

        var result = await handler.Handle(new DeleteDepartmentCommand(5), CancellationToken.None);

        result.Success.Should().BeTrue();
        _repo.Verify(r => r.DeleteDepartmentAsync(TenantId, 5, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── platform endpoints (tenant in the route, authorised first) ─────────

    [Fact]
    public async Task Platform_delete_of_a_branch_in_use_is_refused_before_anything_changes()
    {
        _repo.Setup(r => r.GetBranchUsageAsync(OtherTenantId, 12, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchUsage { Vehicles = 6, Drivers = 4 });
        var handler = new DeleteBranchForTenantCommandHandler(_repo.Object, _scope.Object);

        var act = () => handler.Handle(new DeleteBranchForTenantCommand(OtherTenantId, 12), CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("This branch still has 6 vehicles and 4 drivers.*");
        _scope.Verify(s => s.EnsureTenantAccess(OtherTenantId), Times.Once);
        // The departments must not be detached from a branch that then stays.
        _repo.Verify(r => r.UnassignDepartmentsFromBranchAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _repo.Verify(r => r.DeleteBranchAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Platform_delete_stops_at_the_access_check_for_a_company_the_caller_may_not_touch()
    {
        _scope.Setup(s => s.EnsureTenantAccess(OtherTenantId)).Throws(new ForbiddenException("Cross-tenant access is not allowed."));
        var branch = new DeleteBranchForTenantCommandHandler(_repo.Object, _scope.Object);
        var department = new DeleteDepartmentForTenantCommandHandler(_repo.Object, _scope.Object);

        var deleteBranch = () => branch.Handle(new DeleteBranchForTenantCommand(OtherTenantId, 12), CancellationToken.None);
        var deleteDepartment = () => department.Handle(new DeleteDepartmentForTenantCommand(OtherTenantId, 5), CancellationToken.None);

        // Strict mock with nothing set up: any repository call (even the usage count) would fail the test.
        await deleteBranch.Should().ThrowAsync<ForbiddenException>();
        await deleteDepartment.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Platform_delete_of_an_unused_branch_leaves_the_departments_to_the_one_transaction()
    {
        _repo.Setup(r => r.GetBranchUsageAsync(OtherTenantId, 12, It.IsAny<CancellationToken>())).ReturnsAsync(new BranchUsage());
        _repo.Setup(r => r.DeleteBranchAsync(OtherTenantId, 12, It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var handler = new DeleteBranchForTenantCommandHandler(_repo.Object, _scope.Object);

        var result = await handler.Handle(new DeleteBranchForTenantCommand(OtherTenantId, 12), CancellationToken.None);

        result.Success.Should().BeTrue();
        _repo.Verify(r => r.DeleteBranchAsync(OtherTenantId, 12, It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(r => r.UnassignDepartmentsFromBranchAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Platform_delete_of_a_department_in_use_is_refused()
    {
        _repo.Setup(r => r.GetDepartmentUsageAsync(OtherTenantId, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentUsage { Drivers = 2 });
        var handler = new DeleteDepartmentForTenantCommandHandler(_repo.Object, _scope.Object);

        var act = () => handler.Handle(new DeleteDepartmentForTenantCommand(OtherTenantId, 5), CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("This department still has 2 drivers.*");
        _repo.Verify(r => r.DeleteDepartmentAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── the SQL (text check; the live-SQL suites need a database) ──────────

    [Fact]
    public void Usage_counts_and_the_delete_are_scoped_to_the_company_and_the_delete_is_one_transaction()
    {
        var text = File.ReadAllText(Path.Combine(FindRepoRoot(), "Backend", "SheikhTravelSystem.Infrastructure",
            "Persistence", "Repositories", "PlatformRepository.Organization.cs"));

        var branchUsage = Section(text, "Task<BranchUsage> GetBranchUsageAsync", "public async Task UnassignDepartmentsFromBranchAsync");
        branchUsage.Should().Contain("u.BranchId = @BranchId AND u.TenantId = @TenantId AND u.IsDeleted = 0");
        branchUsage.Should().Contain("v.BranchId = @BranchId AND v.TenantId = @TenantId AND v.IsDeleted = 0");
        branchUsage.Should().Contain("d.BranchId = @BranchId AND d.TenantId = @TenantId AND d.IsDeleted = 0");
        branchUsage.Should().Contain("c.ParentBranchId = @BranchId AND c.TenantId = @TenantId");

        // Columns with no foreign key besides the home branch: role scope, geofence assignments, records.
        // UserRoles and GeofenceAssignments have no TenantId; they are scoped through the user and the geofence.
        var branchFlat = Flat(branchUsage);
        branchFlat.Should().Contain("FROM UserRoles ur INNER JOIN Users ru ON ru.Id = ur.UserId AND ru.TenantId = @TenantId AND ru.IsDeleted = 0 WHERE ur.BranchId = @BranchId");
        branchFlat.Should().Contain("FROM GeofenceAssignments ga INNER JOIN Geofences g ON g.Id = ga.GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0 WHERE ga.BranchId = @BranchId AND ga.IsDeleted = 0");
        branchFlat.Should().Contain("FROM MaintenanceRequests mr WHERE mr.BranchId = @BranchId AND mr.TenantId = @TenantId AND mr.IsDeleted = 0");
        branchFlat.Should().Contain("IF OBJECT_ID(N'Cargo.Shipments', N'U') IS NOT NULL SELECT @CargoShipments = COUNT(*) FROM Cargo.Shipments s WHERE s.BranchId = @BranchId AND s.TenantId = @TenantId AND s.IsDeleted = 0");

        var departmentUsage = Section(text, "Task<DepartmentUsage> GetDepartmentUsageAsync", "public async Task<int> MoveDepartmentAsync");
        departmentUsage.Should().Contain("u.DepartmentId = @DepartmentId AND u.TenantId = @TenantId AND u.IsDeleted = 0");
        departmentUsage.Should().Contain("v.DepartmentId = @DepartmentId AND v.TenantId = @TenantId AND v.IsDeleted = 0");
        departmentUsage.Should().Contain("d.DepartmentId = @DepartmentId AND d.TenantId = @TenantId AND d.IsDeleted = 0");
        var departmentFlat = Flat(departmentUsage);
        departmentFlat.Should().Contain("FROM UserRoles ur INNER JOIN Users ru ON ru.Id = ur.UserId AND ru.TenantId = @TenantId AND ru.IsDeleted = 0 WHERE ur.DepartmentId = @DepartmentId");
        departmentFlat.Should().Contain("FROM GeofenceAssignments ga INNER JOIN Geofences g ON g.Id = ga.GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0 WHERE ga.DepartmentId = @DepartmentId AND ga.IsDeleted = 0");
        departmentFlat.Should().Contain("FROM MaintenanceRequests mr WHERE mr.DepartmentId = @DepartmentId AND mr.TenantId = @TenantId AND mr.IsDeleted = 0");

        // Every count the rule reads is selected; a property with no column would stay 0 and never block.
        foreach (var name in typeof(BranchUsage).GetProperties().Select(p => p.Name))
            branchUsage.Should().Contain($"AS {name}", $"BranchUsage.{name} must be counted");
        foreach (var name in typeof(DepartmentUsage).GetProperties().Select(p => p.Name))
            departmentUsage.Should().Contain($"AS {name}", $"DepartmentUsage.{name} must be counted");

        var delete = Section(text, "Task<int> DeleteBranchAsync", "Task<BranchUsage> GetBranchUsageAsync");
        delete.Should().Contain("BeginTransaction()");
        delete.Should().Contain("UPDATE Departments SET BranchId = NULL WHERE BranchId = @BranchId AND TenantId = @TenantId");
        delete.Should().Contain("DELETE FROM Branches WHERE Id = @Id AND TenantId = @TenantId");
        delete.Should().Contain("tx.Rollback()");
        delete.Should().Contain("tx.Commit()");
    }

    private static string Section(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        var end = text.IndexOf(to, start < 0 ? 0 : start, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"'{from}' should exist");
        end.Should().BeGreaterThan(start, $"'{to}' should follow '{from}'");
        return text[start..end];
    }

    /// <summary>Whitespace runs collapsed to one space, so a check does not depend on line breaks or indentation.</summary>
    private static string Flat(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Backend")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Repo root not found");
    }
}
