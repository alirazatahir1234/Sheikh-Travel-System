using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.MaintenanceModule;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// SG-25 maintenance v2 persistence (overview, predictions, vehicle profile, work order workflow,
/// service programs). Every method resolves the tenant from ITenantContext — never from the caller.
/// </summary>
public interface IMaintenanceWorkflowRepository
{
    Task<ApiResponse<MaintenanceOverviewDto>> GetOverviewAsync(DateTime? fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default);
    Task<ApiResponse<MaintenancePredictionsDto>> GetPredictionsAsync(CancellationToken cancellationToken = default);
    Task<ApiResponse<VehicleMaintenanceProfileDto>> GetVehicleProfileAsync(int vehicleId, CancellationToken cancellationToken = default);

    Task<ApiResponse<WorkOrderWorkflowDto>> GetWorkOrderWorkflowAsync(int workOrderId, CancellationToken cancellationToken = default);
    Task<ApiResponse<bool>> ApproveWorkOrderAsync(int workOrderId, CancellationToken cancellationToken = default);
    Task<ApiResponse<bool>> UpdateWorkOrderWorkflowAsync(int workOrderId, UpdateWorkOrderWorkflowDto body, CancellationToken cancellationToken = default);
    Task<ApiResponse<int>> AddWorkOrderItemAsync(int workOrderId, AddWorkOrderItemDto body, CancellationToken cancellationToken = default);
    Task<ApiResponse<bool>> DeleteWorkOrderItemAsync(int workOrderId, int itemId, CancellationToken cancellationToken = default);

    Task<ApiResponse<IReadOnlyList<MaintenanceProgramDto>>> ListProgramsAsync(CancellationToken cancellationToken = default);
    Task<ApiResponse<MaintenanceProgramDetailDto>> GetProgramAsync(int programId, CancellationToken cancellationToken = default);
    Task<ApiResponse<int>> CreateProgramAsync(SaveMaintenanceProgramDto body, CancellationToken cancellationToken = default);
    Task<ApiResponse<bool>> UpdateProgramAsync(int programId, SaveMaintenanceProgramDto body, CancellationToken cancellationToken = default);
    Task<ApiResponse<AttachMaintenanceProgramResultDto>> AttachProgramAsync(int programId, AttachMaintenanceProgramDto body, CancellationToken cancellationToken = default);
}
