using FluentAssertions;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Tests.Tenants;

public class ArchivedCompanyGuardTests
{
    [Fact]
    public void State_returns_Archived_when_DeletedAt_set()
    {
        var row = new TenantDeletionStatusRow { Id = 1, DeletedAt = DateTime.UtcNow };
        row.State.Should().Be(TenantDeletionState.Archived);
        row.IsArchived.Should().BeTrue();
    }

    [Fact]
    public void State_returns_Deleting_when_purge_requested()
    {
        var row = new TenantDeletionStatusRow { Id = 1, DeletedAt = DateTime.UtcNow, PurgeRequestedAt = DateTime.UtcNow };
        row.State.Should().Be(TenantDeletionState.Deleting);
    }

    [Fact]
    public void State_returns_Failed_when_purge_error_present()
    {
        var row = new TenantDeletionStatusRow
        {
            Id = 1,
            DeletedAt = DateTime.UtcNow,
            PurgeRequestedAt = DateTime.UtcNow,
            PurgeError = "FK violation",
        };
        row.State.Should().Be(TenantDeletionState.Failed);
    }

    [Fact]
    public void State_returns_Deleted_when_purged()
    {
        var row = new TenantDeletionStatusRow
        {
            Id = 1,
            DeletedAt = DateTime.UtcNow,
            PurgeRequestedAt = DateTime.UtcNow,
            PurgedAt = DateTime.UtcNow,
        };
        row.State.Should().Be(TenantDeletionState.Deleted);
    }

    [Fact]
    public void State_returns_null_for_live_company()
    {
        var row = new TenantDeletionStatusRow { Id = 1 };
        row.State.Should().BeNull();
        row.IsArchived.Should().BeFalse();
    }
}
