using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Application.Features.GuardianAi.Services;

public interface IGuardianAnomalyDetector
{
    GpsAnomalyAssessmentResult EvaluateTelemetry(GpsAnomalyCheckRequest request);
}

public interface IGuardianPhase3Repository
{
    Task<IReadOnlyList<DeviceHealthSnapshotDto>> GetDeviceHealthHistoryAsync(int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default);
    Task<DeviceHealthSnapshotDto> RecordDeviceHealthAsync(int tenantId, RecordDeviceHealthRequest request, CancellationToken ct = default);
    Task<GpsAnomalyAssessmentResult> AnalyzeAndRecordAnomalyAsync(int tenantId, GpsAnomalyCheckRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ImmobilizationCommandDto>> GetImmobilizationCommandsAsync(int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default);
    Task<ImmobilizationCommandDto> RequestImmobilizationAsync(int tenantId, RequestImmobilizationDto request, string actor, CancellationToken ct = default);
    Task<bool> AcknowledgeImmobilizationCommandAsync(int? tenantId, long commandId, string actor, CancellationToken ct = default);
}
