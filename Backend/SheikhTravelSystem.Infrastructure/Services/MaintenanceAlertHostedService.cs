using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>
/// Scans maintenance schedules and compliance documents to emit dashboard alerts.
/// </summary>
public class MaintenanceAlertHostedService(
    IServiceProvider serviceProvider,
    ILogger<MaintenanceAlertHostedService> logger) : BackgroundService
{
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
                    logger.LogError(ex, "Maintenance alert scan failed.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromHours(12), stoppingToken);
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
        using var connection = dbFactory.CreateConnection();

        // Platform scope: only the list of companies that have vehicles; every scan below is per company.
        var tenants = await connection.QueryAsync<int>(new CommandDefinition(
            "SELECT DISTINCT TenantId FROM Vehicles WHERE TenantId IS NOT NULL AND IsDeleted = 0",
            cancellationToken: cancellationToken));

        foreach (var tenantId in tenants)
        {
            await ScanSchedulesAsync(connection, tenantId, cancellationToken);
            await ScanComplianceAsync(connection, tenantId, cancellationToken);
        }

        var service = scope.ServiceProvider.GetRequiredService<IMaintenanceServiceRepository>();
        foreach (var tenantId in await service.TenantsWithAutoDraftAsync(cancellationToken))
        {
            var drafted = await service.AutoDraftDueWorkOrdersAsync(tenantId, DateTime.UtcNow, cancellationToken);
            if (drafted > 0)
                logger.LogInformation("Auto-drafted {Count} maintenance work orders for tenant {TenantId}", drafted, tenantId);
        }
    }

    /// <summary>One open alert per due task (not per vehicle); closed again once the task is no longer due.</summary>
    private static async Task ScanSchedulesAsync(System.Data.IDbConnection connection, int tenantId, CancellationToken ct)
    {
        var schedules = await connection.QueryAsync<ScheduleListRow>(new CommandDefinition(
            $"""
            SELECT {MaintenanceSql.ScheduleListSelect}
            {MaintenanceSql.ScheduleListFrom}
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.IsActive = 1 AND v.TenantId = @TenantId AND v.Status NOT IN (4, 5)
            """, new { TenantId = tenantId }, cancellationToken: ct));

        var today = DateTime.UtcNow.Date;

        foreach (var row in schedules)
        {
            var due = new ServiceDue(row.DueDate, row.NextServiceMileage, row.NextDueEngineHours);
            var interval = row.EveryKm is > 0 || row.EveryMonths is > 0 || row.EveryEngineHours is > 0
                ? new ServiceInterval(row.EveryKm, row.EveryMonths, row.EveryEngineHours, row.DueSoonKm, row.DueSoonDays)
                : ServiceInterval.FromLegacy(row.IntervalType, row.IntervalValue);
            var status = ServiceTaskRules.Status(due, row.CurrentMileage, row.CurrentEngineHours, today, interval);

            var open = (await connection.QueryAsync<(int Id, string Title)>(new CommandDefinition("""
                SELECT Id, Title FROM MaintenanceAlerts
                WHERE TenantId = @TenantId AND ReferenceType = N'Schedule' AND ReferenceId = @ScheduleId AND IsDismissed = 0
                """, new { TenantId = tenantId, ScheduleId = row.Id }, cancellationToken: ct))).ToList();

            if (status == ServiceTaskRules.Upcoming)
            {
                await DismissAsync(connection, tenantId, open.Select(o => o.Id), ct);
                continue;
            }

            var overdue = status == ServiceTaskRules.Overdue;
            var title = overdue ? $"{row.ServiceTypeName} overdue" : $"{row.ServiceTypeName} due soon";
            if (open.Any(o => o.Title == title))
            {
                await DismissAsync(connection, tenantId, open.Where(o => o.Title != title).Select(o => o.Id), ct);
                continue;
            }

            await DismissAsync(connection, tenantId, open.Select(o => o.Id), ct);
            var detail = $"{row.ServiceTypeName} for {row.VehicleRegistration ?? row.VehicleName}: {ServiceTaskRules.DueText(due, row.CurrentMileage, today)}";
            await MaintenanceAlertHelper.InsertAlertAsync(
                connection, tenantId, row.VehicleId, "ServiceDue", overdue ? "Critical" : "Warning", title,
                detail, "Schedule", row.Id, ct);
        }
    }

    /// <summary>
    /// One open alert per vehicle document. The alert changes when the document passes a threshold, and closes when it
    /// is renewed. Deleted vehicles are skipped.
    /// </summary>
    private static async Task ScanComplianceAsync(System.Data.IDbConnection connection, int tenantId, CancellationToken ct)
    {
        var docs = await connection.QueryAsync<(int Id, int VehicleId, string DocType, DateTime Expiry, string? Plate)>(
            new CommandDefinition("""
                SELECT d.Id, d.EntityId, d.DocumentType, d.ExpiryDate, COALESCE(NULLIF(v.RegistrationNumber, N''), v.Name)
                FROM ComplianceDocuments d
                INNER JOIN Vehicles v ON v.Id = d.EntityId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                WHERE d.TenantId = @TenantId AND d.IsDeleted = 0 AND d.EntityType = N'Vehicle' AND d.ExpiryDate IS NOT NULL
                """, new { TenantId = tenantId }, cancellationToken: ct));

        var today = DateTime.UtcNow.Date;
        foreach (var doc in docs)
        {
            var open = (await connection.QueryAsync<(int Id, string Title)>(new CommandDefinition("""
                SELECT Id, Title FROM MaintenanceAlerts
                WHERE TenantId = @TenantId AND AlertType = N'Compliance' AND IsDismissed = 0
                  AND ((ReferenceType = N'ComplianceDocument' AND ReferenceId = @DocId)
                       OR (ReferenceId IS NULL AND VehicleId = @VehicleId AND Title LIKE @Prefix))
                """, new { TenantId = tenantId, DocId = doc.Id, doc.VehicleId, Prefix = doc.DocType + " %" }, cancellationToken: ct))).ToList();

            var wanted = MaintenanceAlertRules.ForDocument(doc.DocType, doc.Expiry, today);
            if (wanted is null)
            {
                await DismissAsync(connection, tenantId, open.Select(o => o.Id), ct);
                continue;
            }
            if (open.Any(o => o.Title == wanted.Title))
            {
                await DismissAsync(connection, tenantId, open.Where(o => o.Title != wanted.Title).Select(o => o.Id), ct);
                continue;
            }

            await DismissAsync(connection, tenantId, open.Select(o => o.Id), ct);
            var verb = doc.Expiry.Date < today ? "expired on" : "expires";
            await MaintenanceAlertHelper.InsertAlertAsync(
                connection, tenantId, doc.VehicleId, "Compliance", wanted.Severity, wanted.Title,
                $"{doc.DocType} for {doc.Plate ?? doc.VehicleId.ToString()} {verb} {doc.Expiry:yyyy-MM-dd}",
                "ComplianceDocument", doc.Id, ct);
        }
    }

    private static async Task DismissAsync(System.Data.IDbConnection connection, int tenantId, IEnumerable<int> ids, CancellationToken ct)
    {
        var list = ids.ToArray();
        if (list.Length == 0) return;
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE MaintenanceAlerts SET IsDismissed = 1 WHERE TenantId = @TenantId AND Id IN @Ids",
            new { TenantId = tenantId, Ids = list }, cancellationToken: ct));
    }
}
