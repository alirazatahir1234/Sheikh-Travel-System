using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// The work order lifecycle of the maintenance design: stages with gates, approvals, line items, files.
/// Every method is scoped to <paramref name="tenantId"/> (from ITenantContext) and returns nothing / not-found
/// for another company's work order.
/// </summary>
public interface IWorkOrderLifecycleRepository
{
    Task<WorkOrderBoardDto?> GetBoardAsync(int tenantId, int workOrderId, CancellationToken ct = default);

    /// <summary>One stage forward. <see cref="StageMoveResult.Missing"/> lists what blocks it.</summary>
    Task<StageMoveResult> AdvanceAsync(int tenantId, int workOrderId, int? actorUserId, CancellationToken ct = default);

    Task<StageMoveResult> MoveBackAsync(int tenantId, int workOrderId, string? reason, int? actorUserId, CancellationToken ct = default);

    Task<StageMoveResult> CancelAsync(int tenantId, int workOrderId, string reason, int? actorUserId, CancellationToken ct = default);

    Task<LifecycleWriteResult> SavePlanAsync(int tenantId, int workOrderId, SaveWorkOrderPlanDto plan, int? actorUserId, CancellationToken ct = default);

    /// <summary>Records the first or the second approval; moves to Approved when the gate is met.</summary>
    Task<StageMoveResult> ApproveAsync(int tenantId, int workOrderId, int? actorUserId, CancellationToken ct = default);

    Task<LifecycleWriteResult> AddLineAsync(int tenantId, int workOrderId, AddWorkOrderLineDto line, int? actorUserId, CancellationToken ct = default);

    Task<LifecycleWriteResult> RemoveLineAsync(int tenantId, int workOrderId, int lineId, int? actorUserId, CancellationToken ct = default);

    Task<LifecycleWriteResult> AddFileAsync(int tenantId, int workOrderId, string kind, Stream content, string fileName,
        string contentType, int? actorUserId, CancellationToken ct = default);
}

/// <summary><c>Found</c> false = no such work order for this company.</summary>
public sealed record StageMoveResult(bool Found, bool Moved, string? Stage, IReadOnlyList<string> Missing, string? Message = null)
{
    public static StageMoveResult NotFound { get; } = new(false, false, null, []);
    public static StageMoveResult Blocked(string stage, IReadOnlyList<string> missing, string message) => new(true, false, stage, missing, message);
    public static StageMoveResult Done(string stage) => new(true, true, stage, []);
}

public sealed record LifecycleWriteResult(bool Found, bool Ok, string? Message = null)
{
    public static LifecycleWriteResult NotFound { get; } = new(false, false);
    public static LifecycleWriteResult Success { get; } = new(true, true);
    public static LifecycleWriteResult Refused(string message) => new(true, false, message);
}
