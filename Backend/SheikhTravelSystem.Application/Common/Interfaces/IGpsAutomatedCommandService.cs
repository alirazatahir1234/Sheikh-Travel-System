using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>
/// Queues GPS device commands from background work (fatigue escalation, Command Center schedules
/// and automations) without an ERP user's permissions. The same rules as a person's send apply:
/// capability, one command of a kind in flight, the speed interlock, expiry — and every critical
/// (vehicle-stopping) command waits for a person's approval.
/// </summary>
public interface IGpsAutomatedCommandService
{
    Task<ApiResponse<int>> QueueAsync(
        int tenantId,
        int gpsDeviceId,
        string commandType,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts a command for the vehicle's capable device in the approval queue (Status PendingApproval) without sending
    /// it. Nothing reaches the device until someone with command-approve rights approves; for an engine command the
    /// engine safety check runs at that point (it cannot run at queue time: the vehicle is usually moving).
    /// Refuses when the vehicle has no device that supports the command, or one is already waiting or pending.
    /// </summary>
    Task<ApiResponse<int>> QueueForApprovalAsync(
        int tenantId,
        int vehicleId,
        string commandType,
        string reason,
        string requestedBy,
        CancellationToken cancellationToken = default);

    Task<ApiResponse<int>> QueueAsync(GpsAutomatedCommandRequest request, CancellationToken cancellationToken = default);
}

/// <param name="Source">Stored in GpsDeviceCommands.Source: automation · schedule.</param>
/// <param name="RequestedBy">Who the job belongs to, e.g. "automation:12" or "schedule:4"; never a user id.</param>
/// <param name="RequireApproval">Force a person's approval even for a non-critical command.</param>
/// <param name="CriticalNeedsApproval">
/// Critical commands wait for a person (Command Center schedules and automations). Only fatigue
/// auto-stop, which a company switches on explicitly, passes false: it is armed and sent once the
/// vehicle is below the speed limit.
/// </param>
public sealed record GpsAutomatedCommandRequest(
    int TenantId,
    int GpsDeviceId,
    string CommandType,
    string Reason,
    string Source,
    string RequestedBy,
    IReadOnlyDictionary<string, string>? Attributes = null,
    string? Note = null,
    Guid? BatchId = null,
    bool RequireApproval = false,
    bool CriticalNeedsApproval = true);
