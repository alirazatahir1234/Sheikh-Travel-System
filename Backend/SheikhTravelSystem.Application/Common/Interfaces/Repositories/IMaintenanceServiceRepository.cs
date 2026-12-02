using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// Command center, maintenance settings and service programs of the maintenance design (screens 1 and 5).
/// Every method is scoped to <paramref name="tenantId"/> and returns nothing for another company's ids.
/// </summary>
public interface IMaintenanceServiceRepository
{
    Task<MaintenanceCommandCenterDto> GetCommandCenterAsync(int tenantId, DateTime nowUtc, CancellationToken ct = default);

    Task<MaintenanceSettingsDto> GetSettingsAsync(int tenantId, CancellationToken ct = default);

    Task SaveSettingsAsync(int tenantId, SaveMaintenanceSettingsDto settings, int? actorUserId, CancellationToken ct = default);

    /// <summary>
    /// A Requested work order for a due preventive task ("Schedule") or an inspection with defects ("Inspection"),
    /// linked to it. Returns the open work order that already covers it instead of making a second one.
    /// Null when the task or inspection is not this company's.
    /// </summary>
    Task<int?> CreateWorkOrderForAsync(int tenantId, string linkType, int refId, int? actorUserId, CancellationToken ct = default);

    Task<IReadOnlyList<ServiceProgramSummaryDto>> ListProgramsAsync(int tenantId, DateTime nowUtc, CancellationToken ct = default);

    Task<ServiceProgramDetailDto?> GetProgramAsync(int tenantId, int programId, DateTime nowUtc, CancellationToken ct = default);

    Task<int> CreateProgramAsync(int tenantId, SaveServiceProgramDto program, CancellationToken ct = default);

    /// <summary>False when the program is not this company's. Task changes flow to the attached vehicles.</summary>
    Task<bool> UpdateProgramAsync(int tenantId, int programId, SaveServiceProgramDto program, CancellationToken ct = default);

    Task<bool> DeleteProgramAsync(int tenantId, int programId, CancellationToken ct = default);

    /// <summary>Attaches vehicles (moving them off any other program); returns how many were attached, null if the program is not found.</summary>
    Task<int?> AttachVehiclesAsync(int tenantId, int programId, IReadOnlyList<int> vehicleIds, CancellationToken ct = default);

    Task<bool> DetachVehicleAsync(int tenantId, int programId, int vehicleId, CancellationToken ct = default);

    /// <summary>Platform scope (worker): companies that switched on auto-drafted work orders.</summary>
    Task<IReadOnlyList<int>> TenantsWithAutoDraftAsync(CancellationToken ct = default);

    /// <summary>Drafts a Requested work order for each due-soon / overdue program task without an open one. Returns how many.</summary>
    Task<int> AutoDraftDueWorkOrdersAsync(int tenantId, DateTime nowUtc, CancellationToken ct = default);
}
