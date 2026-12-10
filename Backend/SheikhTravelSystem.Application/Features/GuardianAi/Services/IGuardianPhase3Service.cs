using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Application.Features.GuardianAi.Services;

public interface IGuardianAnomalyDetector
{
    GpsAnomalyAssessmentResult EvaluateTelemetry(GpsAnomalyCheckRequest request);
    string ClassifyDisconnect(bool? externalPowerConnected, int? backupBatteryPercent, int? gsmSignal, bool hadRecentPowerCut);
}

public interface IGuardianPhase3Repository
{
    Task<IReadOnlyList<DeviceHealthSnapshotDto>> GetDeviceHealthHistoryAsync(int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default);
    Task<DeviceHealthSnapshotDto> RecordDeviceHealthAsync(int tenantId, RecordDeviceHealthRequest request, CancellationToken ct = default);
    Task<GpsAnomalyAssessmentResult> AnalyzeAndRecordAnomalyAsync(int tenantId, GpsAnomalyCheckRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ImmobilizationCommandDto>> GetImmobilizationCommandsAsync(int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default);
    Task<ImmobilizationCommandDto> RequestImmobilizationAsync(int tenantId, RequestImmobilizationDto request, string actor, CancellationToken ct = default);
    Task<ImmobilizationCommandDto?> ApproveImmobilizationCommandAsync(int? tenantId, long commandId, string approver, CancellationToken ct = default);
    Task<bool> AcknowledgeImmobilizationCommandAsync(int? tenantId, long commandId, string actor, CancellationToken ct = default);
    /// <summary>Creates a fresh command from a NoAck / Failed / DeviceRejected one; it passes the stationary check and approval again.</summary>
    Task<ImmobilizationCommandDto?> RetryImmobilizationCommandAsync(int? tenantId, long commandId, string actor, CancellationToken ct = default);
    Task<IReadOnlyList<UnknownAlarmLogDto>> GetUnknownAlarmLogsAsync(int? tenantId, int limit = 100, CancellationToken ct = default);
}
