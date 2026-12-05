using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

public sealed class GuardianSecurityOverviewTool(
    IGuardianSecurityRepository guardianRepo) : IAiCallableTool
{
    public string Name => "guardian_security_overview";
    public string Description =>
        "Get SheikhGo Guardian AI fleet security overview: protected/armed vehicles, online/offline trackers, active security alerts, critical alerts, and 24h tamper events.";
    public string RequiredPermission => GuardianPermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["tenantId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Optional company ID (Super Admin only)." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var requestedTenant = args.ContainsKey("tenantId")
            ? AiToolArgs.Int(args, "tenantId", 0, 0, int.MaxValue)
            : 0;
        int? scopedTenant = context.IsPlatformSuperAdmin
            ? (requestedTenant > 0 ? requestedTenant : null)
            : context.TenantId;

        var overview = await guardianRepo.GetOverviewAsync(scopedTenant, cancellationToken);
        return new AiToolExecutionResult(
            Name,
            true,
            $"Guardian AI: {overview.TotalProtectedVehicles} vehicles ({overview.ArmedVehicles} armed), {overview.ActiveSecurityAlerts} active alerts ({overview.CriticalAlerts} critical), {overview.TamperEvents24h} tamper events in 24h.",
            overview);
    }
}

public sealed class GuardianActiveAlertsTool(
    IGuardianSecurityRepository guardianRepo) : IAiCallableTool
{
    public string Name => "guardian_active_alerts";
    public string Description =>
        "List active SheikhGo Guardian AI security alerts with risk score, risk level (Low/Medium/High/Critical), and vehicle details.";
    public string RequiredPermission => GuardianPermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["status"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional status filter: Active, Acknowledged, or Resolved." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var status = AiToolArgs.Text(args, "status") ?? "Active";
        int? scopedTenant = context.IsPlatformSuperAdmin ? null : context.TenantId;
        var alerts = await guardianRepo.GetAlertsAsync(scopedTenant, status, 50, cancellationToken);

        return new AiToolExecutionResult(
            Name,
            true,
            $"Found {alerts.Count} Guardian AI alert(s) with status '{status}'.",
            new { count = alerts.Count, status, alerts });
    }
}

public sealed class GuardianTheftIncidentsTool(
    IGuardianPhase2Repository phase2Repo) : IAiCallableTool
{
    public string Name => "guardian_theft_incidents";
    public string Description =>
        "List SheikhGo Guardian AI theft incidents with incident number, vehicle, status, last known location, and recovery notes.";
    public string RequiredPermission => GuardianPermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["status"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional status filter: Open, Investigating, RecoveryInProgress, Recovered, Closed." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var status = AiToolArgs.Text(args, "status");
        int? scopedTenant = context.IsPlatformSuperAdmin ? null : context.TenantId;
        var incidents = await phase2Repo.GetTheftIncidentsAsync(scopedTenant, status, 50, cancellationToken);

        return new AiToolExecutionResult(
            Name,
            true,
            $"Found {incidents.Count} theft incident(s).",
            new { count = incidents.Count, incidents });
    }
}
