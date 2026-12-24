using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.FuelManagement.Commands;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Application.Features.FuelManagement.Queries;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Fuel sensor registration, configuration, real-time monitoring, events and reports.
/// Separate from FuelLogsController which handles manual fuel entries.
/// </summary>
[Authorize]
[RequireProduct(TenantModuleCatalog.FleetModuleCode)]
[Route("api/fuel")]
public sealed class FuelManagementController : BaseApiController
{
    // ── Dashboard & Monitoring ──────────────────────────────────────────

    /// <summary>Fleet-wide fuel dashboard: summary cards.</summary>
    [HttpGet("dashboard")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetDashboard()
        => Ok(await Mediator.Send(new GetFuelDashboardQuery()));

    /// <summary>Live fuel status for all vehicles (powers the monitoring table).</summary>
    [HttpGet("fleet-status")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetFleetFuelStatus()
        => Ok(await Mediator.Send(new GetFleetFuelStatusQuery()));

    /// <summary>Current fuel level for a specific vehicle.</summary>
    [HttpGet("vehicles/{vehicleId:int}/current")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetVehicleFuelCurrent(int vehicleId)
        => Ok(await Mediator.Send(new GetVehicleFuelCurrentQuery(vehicleId)));

    /// <summary>Fuel reading history for a vehicle (time-series for charting).</summary>
    [HttpGet("vehicles/{vehicleId:int}/history")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetVehicleFuelHistory(
        int vehicleId,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100)
        => Ok(await Mediator.Send(new GetVehicleFuelHistoryQuery(vehicleId, fromDate, toDate, page, pageSize)));

    // ── Refueling Events ────────────────────────────────────────────────

    /// <summary>List detected refueling events with filters.</summary>
    [HttpGet("refill-events")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetRefillEvents(
        [FromQuery] int? vehicleId,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetFuelRefillEventsQuery(vehicleId, fromDate, toDate, page, pageSize)));

    // ── Theft / Anomaly Alerts ──────────────────────────────────────────

    /// <summary>List fuel theft/anomaly alerts with filters.</summary>
    [HttpGet("alerts")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetTheftAlerts(
        [FromQuery] int? vehicleId,
        [FromQuery] string? status,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetFuelTheftAlertsQuery(vehicleId, status, fromDate, toDate, page, pageSize)));

    /// <summary>Resolve or mark a theft alert as false positive.</summary>
    [HttpPut("alerts/{id:int}/resolve")]
    [RequirePermission(FinancePermissions.FuelUpdate)]
    public async Task<IActionResult> ResolveTheftAlert(int id, [FromBody] ResolveFuelTheftAlertRequest request)
        => Ok(await Mediator.Send(new ResolveFuelTheftAlertCommand(id, request)));

    // ── Consumption Reports ─────────────────────────────────────────────

    /// <summary>Fuel consumption report by vehicle/driver/period.</summary>
    [HttpGet("reports/consumption")]
    [RequirePermission(FinancePermissions.FuelView)]
    public async Task<IActionResult> GetConsumptionReport(
        [FromQuery] int? vehicleId,
        [FromQuery] int? driverId,
        [FromQuery] string periodType = "Daily",
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetFuelConsumptionReportQuery(vehicleId, driverId, periodType, fromDate, toDate, page, pageSize)));

    // ── Sensors ──────────────────────────────────────────────────────────

    /// <summary>List fuel sensors for the current tenant.</summary>
    [HttpGet("sensors")]
    [RequirePermission("FuelSensor.View")]
    public async Task<IActionResult> GetSensors([FromQuery] int? vehicleId, [FromQuery] bool? activeOnly = true)
        => Ok(await Mediator.Send(new GetFuelSensorsQuery(vehicleId, activeOnly)));

    /// <summary>Register a new fuel sensor on a vehicle.</summary>
    [HttpPost("sensors")]
    [RequirePermission("FuelSensor.Manage")]
    public async Task<IActionResult> RegisterSensor([FromBody] RegisterFuelSensorRequest request)
        => Ok(await Mediator.Send(new RegisterFuelSensorCommand(request)));

    /// <summary>Update a fuel sensor's configuration or calibration data.</summary>
    [HttpPut("sensors/{id:int}")]
    [RequirePermission("FuelSensor.Manage")]
    public async Task<IActionResult> UpdateSensor(int id, [FromBody] UpdateFuelSensorRequest request)
        => Ok(await Mediator.Send(new UpdateFuelSensorCommand(id, request)));

    // ── Configuration ───────────────────────────────────────────────────

    /// <summary>Get the tenant's fuel detection configuration (thresholds).</summary>
    [HttpGet("config")]
    [RequirePermission("FuelConfig.Manage")]
    public async Task<IActionResult> GetConfig()
        => Ok(await Mediator.Send(new GetFuelConfigQuery()));

    /// <summary>Update the tenant's fuel detection thresholds.</summary>
    [HttpPut("config")]
    [RequirePermission("FuelConfig.Manage")]
    public async Task<IActionResult> UpdateConfig([FromBody] UpdateFuelConfigRequest request)
        => Ok(await Mediator.Send(new UpdateFuelConfigCommand(request)));
}
