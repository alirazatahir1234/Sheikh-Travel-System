using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Assignments;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// Persistence for assignments. SQL lives in Infrastructure.
/// </summary>
public interface IAssignmentRepository
{
    Task<AssignmentValidationResultDto> ValidateAsync(
        int tenantId,
        ValidateAssignmentRequest request,
        int? excludeAssignmentId = null,
        CancellationToken cancellationToken = default);

    Task<PagedResult<AssignmentListItemDto>> ListAsync(
        int tenantId,
        int page,
        int pageSize,
        string? search,
        string? status,
        string? assignmentType,
        int? vehicleId,
        int? driverId,
        int? branchId,
        int? departmentId,
        DateTime? dateFrom,
        DateTime? dateTo,
        CancellationToken cancellationToken = default);

    /// <summary>One assignment of the tenant, or null (also for another tenant's id).</summary>
    Task<AssignmentListItemDto?> GetByIdAsync(int tenantId, int assignmentId, CancellationToken cancellationToken = default);

    Task<AssignmentStatsDto> GetStatsAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssignmentChangelogDto>> GetChangelogAsync(
        int tenantId, int assignmentId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssignmentCalendarItemDto>> GetCalendarAsync(
        int tenantId, DateTime from, DateTime to, int? branchId,
        CancellationToken cancellationToken = default);

    Task<AssignmentUtilizationReportDto> GetUtilizationReportAsync(
        int tenantId, CancellationToken cancellationToken = default);

    Task<int> CreateAsync(
        int tenantId, CreateAssignmentRequest body, string createdBy,
        CancellationToken cancellationToken = default);

    Task<int> TransferAsync(
        int tenantId, int assignmentId, TransferAssignmentRequest body, string modifiedBy,
        CancellationToken cancellationToken = default);

    /// <summary>Move the expected return of an open assignment later; writes a changelog row.</summary>
    Task ExtendAsync(
        int tenantId, int assignmentId, DateTime newEndAtUtc, string? reason, string modifiedBy,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(
        int tenantId, int assignmentId, CompleteAssignmentRequest body, string? modifiedBy,
        CancellationToken cancellationToken = default);

    Task CancelAsync(
        int tenantId, int assignmentId, CancelAssignmentRequest body, string modifiedBy,
        CancellationToken cancellationToken = default);

    Task ApproveAsync(
        int tenantId, int assignmentId, string? notes, string approvedBy,
        CancellationToken cancellationToken = default);

    Task RejectAsync(
        int tenantId, int assignmentId, string reason, string modifiedBy,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The driver currently authorised to operate the given vehicle, or null when no
    /// authorisation is known. Active in-flight Trip wins (Started/AtPickup/Enroute);
    /// otherwise the vehicle's active or scheduled AssignmentHistory row. Used by
    /// Guardian AI to tell "the assigned driver turned the key" apart from a theft
    /// attempt. Tenant-scoped.
    /// </summary>
    Task<int?> GetActiveDriverIdForVehicleAsync(
        int tenantId, int vehicleId, CancellationToken cancellationToken = default);
}
