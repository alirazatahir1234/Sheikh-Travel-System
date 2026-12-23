using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>
/// Notifies assigned drivers when predictive maintenance flags their vehicle (push + in-app).
/// </summary>
public class PredictiveMaintenanceDriverNotifyHostedService(
    IServiceProvider serviceProvider,
    ILogger<PredictiveMaintenanceDriverNotifyHostedService> logger) : BackgroundService
{
    internal const string AlreadyNotifiedSql = """
        SELECT COUNT(*) FROM Notifications
        WHERE TenantId = @TenantId AND UserId = @UserId AND Type = @Type
          AND ReferenceId = @VehicleId AND Title = @Title AND IsDeleted = 0
          AND CreatedAt > DATEADD(DAY, -3, SYSUTCDATETIME())
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ScanAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Predictive maintenance driver notification scan failed.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        using var scope = serviceProvider.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        var maintenanceRepo = scope.ServiceProvider.GetRequiredService<IMaintenanceModuleRepository>();
        var decisionEngine = scope.ServiceProvider.GetRequiredService<INotificationDecisionEngine>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();

        using var connection = dbFactory.CreateConnection();
        var tenants = await connection.QueryAsync<int>(new CommandDefinition(
            "SELECT DISTINCT TenantId FROM Vehicles WHERE TenantId IS NOT NULL AND IsDeleted = 0",
            cancellationToken: cancellationToken));

        foreach (var tenantId in tenants)
        {
            tenantContext.SetTenant(tenantId);
            var dashboard = await maintenanceRepo.GetMaintenanceDashboardAsync(
                new GetMaintenanceDashboardQuery(BranchId: null), cancellationToken);
            if (!dashboard.Success || dashboard.Data?.PredictiveAlerts is not { Count: > 0 } alerts)
                continue;

            foreach (var alert in alerts.Where(a =>
                         (a.Severity is "Critical" or "Warning")
                         && (a.Status is "DueSoon" or "Overdue")))
            {
                var driverUserId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
                    SELECT TOP 1 d.UserId
                    FROM AssignmentHistory ah
                    INNER JOIN Drivers d ON d.Id = ah.DriverId AND d.IsDeleted = 0
                    WHERE ah.TenantId = @TenantId AND ah.VehicleId = @VehicleId AND ah.IsDeleted = 0
                      AND ah.Status = N'Active' AND d.UserId IS NOT NULL
                    ORDER BY ah.StartAt DESC
                    """, new { TenantId = tenantId, alert.VehicleId }, cancellationToken: cancellationToken));

                if (!driverUserId.HasValue)
                    continue;

                // The title carries category and status, so a change (due soon to overdue) is announced again.
                var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(AlreadyNotifiedSql,
                    new
                    {
                        TenantId = tenantId,
                        UserId = driverUserId.Value,
                        Type = (int)NotificationType.MaintenanceDue,
                        alert.VehicleId,
                        Title = NotificationChannels.CollapseDuplicateTitlePrefix(alert.Title)
                    },
                    cancellationToken: cancellationToken));
                if (exists > 0)
                    continue;

                // Route through the decision engine so per-channel Push + InApp
                // fan-out goes the same way as every other reminder.
                await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
                    "predictive_maintenance",
                    alert.Title,
                    alert.Message,
                    NotificationType.MaintenanceDue,
                    ReferenceId: alert.VehicleId,
                    TenantId: tenantId,
                    TargetUserId: driverUserId.Value,
                    SuggestedPriority: alert.Severity == "Critical" ? 4 : 3,
                    RequestedChannels:
                    [
                        NotificationChannels.InApp,
                        NotificationChannels.Push
                    ],
                    // Two problems on one vehicle are two notifications; the check above stops repeats.
                    CooldownScope: $"{alert.Category}:{alert.Status}"), cancellationToken);
            }
        }
    }
}
