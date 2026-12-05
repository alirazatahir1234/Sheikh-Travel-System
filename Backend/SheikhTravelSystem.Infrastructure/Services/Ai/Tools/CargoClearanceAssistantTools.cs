using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

internal static class CargoToolSchemas
{
    public static object Object(Dictionary<string, object> properties, params string[] required)
        => required.Length == 0
            ? new Dictionary<string, object> { ["type"] = "object", ["properties"] = properties }
            : new Dictionary<string, object> { ["type"] = "object", ["properties"] = properties, ["required"] = required };
}

/// <summary>Live Cargo &amp; Customs summary KPIs (importers, shipments, clearance, follow-ups).</summary>
public sealed class CargoSummaryTool(ICargoShipmentRepository repository) : IAiCallableTool
{
    public string Name => "get_cargo_summary";
    public string Description =>
        "Live Cargo & Customs summary for the current company: active importers count, total shipments, " +
        "pending customs clearance, in-transit shipments, released cargo, and open follow-up tasks. " +
        "Use for 'how many importers', 'cargo summary', 'pending clearance' questions.";
    public string RequiredPermission => CargoClearancePermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => CargoToolSchemas.Object(new());

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var summary = await repository.GetDashboardSummaryAsync(context.TenantId, cancellationToken);
        var text =
            $"{summary.ActiveImporters} active importer(s), {summary.TotalShipments} total shipment(s) " +
            $"({summary.PendingClearance} pending clearance, {summary.InTransitCount} in transit, " +
            $"{summary.ReleasedCargo} released/delivered), and {summary.OpenFollowUpTasks} open follow-up task(s).";

        return new AiToolExecutionResult(Name, true, text, summary);
    }
}

/// <summary>List importers in Cargo.Importers with counts (CNIC always masked).</summary>
public sealed class CargoImportersTool(ICargoShipmentRepository repository) : IAiCallableTool
{
    public string Name => "list_cargo_importers";
    public string Description =>
        "List registered Cargo & Customs importers (code, company name, contact person, NTN/STRN, city, credit limit, active status) " +
        "along with total and active counts. Optional search by code, name, or NTN.";
    public string RequiredPermission => CargoClearancePermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => CargoToolSchemas.Object(new()
    {
        ["search"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional search text (company name, code, or NTN)." },
        ["activeOnly"] = new Dictionary<string, object> { ["type"] = "boolean", ["description"] = "If true, return only active importers." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var search = AiToolArgs.Text(args, "search");
        bool? isActive = args.TryGetValue("activeOnly", out var raw) && raw is bool b && b ? true : null;

        var importers = await repository.GetImportersAsync(context.TenantId, search, isActive, cancellationToken);
        var activeCount = importers.Count(i => i.IsActive);
        var items = importers.Take(50).Select(i => new
        {
            i.Id,
            i.ImporterCode,
            i.CompanyName,
            i.ContactPerson,
            i.Ntn,
            i.Strn,
            i.City,
            i.CreditLimit,
            i.CurrencyCode,
            i.IsActive
        }).ToList();

        var summary = importers.Count == 0
            ? "No importers found in Cargo & Customs."
            : $"{importers.Count} importer(s) found ({activeCount} active).";

        return new AiToolExecutionResult(Name, true, summary, new
        {
            totalCount = importers.Count,
            activeCount,
            importers = items
        });
    }
}

/// <summary>List Cargo &amp; Customs shipments with optional status, mode, or search filter.</summary>
public sealed class CargoShipmentsTool(ICargoShipmentRepository repository) : IAiCallableTool
{
    public string Name => "list_cargo_shipments";
    public string Description =>
        "List Cargo & Customs shipments (shipment number, importer, Air/Sea/Road mode, origin/destination, AWB/BL, packages, status). " +
        "Optional filters: status, transportMode (Air/Sea/Road), or search.";
    public string RequiredPermission => CargoClearancePermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => CargoToolSchemas.Object(new()
    {
        ["status"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional shipment status (e.g. InTransit, UnderAssessment, DutyPending, CargoReleased, Delivered)." },
        ["transportMode"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional transport mode: Air, Sea, or Road." },
        ["search"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional search by Shipment #, AWB, BL, or importer name." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var status = AiToolArgs.Text(args, "status");
        var mode = AiToolArgs.Text(args, "transportMode");
        var search = AiToolArgs.Text(args, "search");

        var shipments = await repository.GetShipmentsAsync(
            context.TenantId, status, mode, null, null, null, search, cancellationToken);

        var items = shipments.Take(40).Select(s => new
        {
            s.ShipmentNo,
            s.ImporterName,
            s.TransportMode,
            route = $"{s.OriginCity ?? s.OriginCountry ?? "Origin"} -> {s.DestinationCity}",
            reference = s.AwbNumber ?? s.BlNumber ?? s.RoadConsignmentNo,
            s.PackageCount,
            s.Status,
            bookingDate = s.BookingDate.ToString("yyyy-MM-dd")
        }).ToList();

        var summary = shipments.Count == 0
            ? "No cargo shipments matched."
            : $"{shipments.Count} cargo shipment(s) found.";

        return new AiToolExecutionResult(Name, true, summary, new
        {
            totalCount = shipments.Count,
            shipments = items
        });
    }
}

/// <summary>List Cargo &amp; Customs demurrage and port delay alerts.</summary>
public sealed class CargoDemurrageTool(ICargoShipmentRepository repository) : IAiCallableTool
{
    public string Name => "get_cargo_demurrage_alerts";
    public string Description =>
        "List Cargo & Customs demurrage and port/airport delay alerts (shipment number, port/airport, free days, free expiry, accrued amount, status).";
    public string RequiredPermission => CargoClearancePermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => CargoToolSchemas.Object(new()
    {
        ["status"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional demurrage status filter." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var status = AiToolArgs.Text(args, "status");
        var records = await repository.GetDemurrageRecordsAsync(context.TenantId, status, cancellationToken);

        var summary = records.Count == 0
            ? "No active demurrage or port delay alerts."
            : $"{records.Count} demurrage record(s) found.";

        return new AiToolExecutionResult(Name, true, summary, new
        {
            totalCount = records.Count,
            records = records.Take(40).ToList()
        });
    }
}

/// <summary>List Cargo &amp; Customs follow-up tasks (open, overdue, completed).</summary>
public sealed class CargoFollowUpsTool(ICargoShipmentRepository repository) : IAiCallableTool
{
    public string Name => "list_cargo_follow_ups";
    public string Description =>
        "List Cargo & Customs operational follow-up tasks (shipment number, title, target party, priority, due date, overdue flag, status).";
    public string RequiredPermission => CargoClearancePermissions.View;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => CargoToolSchemas.Object(new()
    {
        ["status"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional status: Open, InProgress, or Completed." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var status = AiToolArgs.Text(args, "status");
        var tasks = await repository.GetFollowUpTasksAsync(context.TenantId, null, status, cancellationToken);
        var today = DateTime.UtcNow.Date;
        var overdueCount = tasks.Count(t => t.Status != "Completed" && t.DueDate.HasValue && t.DueDate.Value.Date < today);

        var items = tasks.Take(40).Select(t => new
        {
            t.ShipmentNo,
            t.TaskTitle,
            t.TargetParty,
            t.Priority,
            dueDate = t.DueDate?.ToString("yyyy-MM-dd"),
            isOverdue = t.Status != "Completed" && t.DueDate.HasValue && t.DueDate.Value.Date < today,
            t.Status
        }).ToList();

        var summary = tasks.Count == 0
            ? "No cargo follow-up tasks found."
            : $"{tasks.Count} follow-up task(s) found ({overdueCount} overdue).";

        return new AiToolExecutionResult(Name, true, summary, new
        {
            totalCount = tasks.Count,
            overdueCount,
            tasks = items
        });
    }
}
