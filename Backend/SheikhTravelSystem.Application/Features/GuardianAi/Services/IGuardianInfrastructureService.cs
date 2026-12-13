using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Application.Features.GuardianAi.Services;

public interface IGuardianEventBus
{
    bool IsAsyncDecouplingEnabled { get; }
    ValueTask<bool> PublishAsync(GuardianBusEnvelope envelope, CancellationToken ct = default);
    IAsyncEnumerable<GuardianBusEnvelope> ReadAllAsync(CancellationToken ct = default);
    void RecordProcessed();
    void RecordRetried();
    void RecordDeadLetter(GuardianBusEnvelope envelope, string reason);
    GuardianEventBusStatusDto GetStatus();
    IReadOnlyList<GuardianBusEnvelope> GetDeadLetters(int limit = 50);
}

public interface IGuardianBehaviorBaselineService
{
    Task<IReadOnlyList<VehicleBehaviorBaselineDto>> GetBaselinesAsync(
        int? tenantId, int? vehicleId = null, CancellationToken ct = default);
    Task<VehicleBehaviorBaselineDto?> RebuildBaselineAsync(
        int tenantId, int vehicleId, int lookbackDays = 30, CancellationToken ct = default);
    Task<int> RebuildAllStaleBaselinesAsync(int maxVehicles = 50, CancellationToken ct = default);
    Task<BehaviorAnomalyEvaluation?> EvaluatePositionAsync(
        int tenantId, int vehicleId, double latitude, double longitude, decimal speedKmh, DateTime occurredAtUtc, CancellationToken ct = default);
}

public interface IGuardianDualTrackerService
{
    Task<IReadOnlyList<VehicleBackupTrackerDto>> GetBackupTrackersAsync(
        int? tenantId, int? vehicleId = null, CancellationToken ct = default);
    Task<VehicleBackupTrackerDto> UpsertBackupTrackerAsync(
        int tenantId, int vehicleId, UpsertBackupTrackerRequest request, string actor, CancellationToken ct = default);
    Task<BackupTrackerHeartbeatResult> RecordBackupHeartbeatAsync(
        int tenantId, int vehicleId, BackupTrackerHeartbeatRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<TrackerFailoverLogDto>> GetFailoverLogsAsync(
        int? tenantId, int? vehicleId = null, int limit = 100, CancellationToken ct = default);
    Task<int> EvaluateFailoverHealthSweepAsync(CancellationToken ct = default);
}
