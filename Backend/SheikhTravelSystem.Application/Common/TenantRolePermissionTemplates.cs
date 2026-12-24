namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Default permission sets for system roles seeded per tenant.
/// </summary>
public static class TenantRolePermissionTemplates
{
    public static readonly string[] TenantAdmin =
    [
        "Platform.Dashboard.View", "Platform.Users.View", "Platform.Users.Create", "Platform.Users.Edit",
        "Platform.Roles.View", "Platform.Roles.Manage", "Platform.Branches.View", "Platform.Branches.Manage", "Platform.Departments.Manage",
        "Platform.AuditLogs.View", "Platform.Audit.View", "Platform.Audit.Manage",
        "Platform.Menus.Manage", "Platform.Workspaces.Manage",
        "Platform.Dashboards.View", "Platform.Dashboards.Manage",
        "Platform.Security.View", "Platform.Security.Manage",
        "Platform.Settings.View", "Platform.Settings.Manage",
        "Booking.View", "Booking.Create", "Booking.Update", "Booking.Delete",
        "Trip.View", "Trip.Create", "Trip.Update", "Trip.Delete", "Trip.Assign",
        "Route.View", "Route.Create", "Route.Update", "Route.Delete",
        "Vehicle.View", "Vehicle.Create", "Vehicle.Update", "Vehicle.Delete", "Driver.View", "Driver.Create", "Driver.Update", "Driver.Delete", "Driver.Assign", "Driver.Manage", "Driver.ManageStatus", "Driver.ViewPerformance", "Driver.ManagePerformanceWeights",
        "GPS.View", "Fuel.View", "Fuel.Create", "Fuel.Update", "Maintenance.View", "Maintenance.Manage", "Maintenance.Request.Create", "Maintenance.Request.Approve",
        "FuelSensor.View", "FuelSensor.Manage", "FuelConfig.Manage",
        "Gps.AlertView", "Gps.AlertAcknowledge", "Gps.AlertResolve", "Gps.AlertArchive", "Gps.AlertDelete",
        "Gps.DeviceManage", "Gps.GeofenceManage",
        "Maintenance.WorkOrder.Manage", "Maintenance.Workshop.Manage", "Maintenance.Vendor.Manage", "Maintenance.Report.View",
        "Customer.View", "Customer.Create", "Customer.Update", "Customer.Delete",
        "Payment.View", "Payment.Create", "Payment.Update",
        "Invoice.View", "Invoice.Manage", "Settlement.View", "Settlement.Manage", "Report.View",
        "Ai.View", "Ai.Manage", "Ai.ExecuteWrite",
        "Ai.Chat", "Ai.ViewPredictions", "Ai.RunPredictions",
        "Ai.ViewRecommendations", "Ai.RefreshRecommendations", "Ai.ViewProviderHealth",
        "Notification.View", "Notification.Manage",
        "SmartOps.AlertView", "SmartOps.AlertManage",
        "Website.View", "Website.Edit", "Website.Publish", "Website.Media",
        "Website.ContactRequests", "Website.DemoRequests", "Website.Legal", "Website.Settings",
        // Guardian AI (vehicle security) — same grant GuardianAiPhase1Migration gave existing tenants.
        GuardianPermissions.View, GuardianPermissions.Manage, GuardianPermissions.Acknowledge, GuardianPermissions.IncidentManage
    ];

    /// <summary>
    /// Company owner (mobile SheikhGo Tracking) — full tracker parity:
    /// live map, routes/playback/stops, alerts, drivers, fuel.
    /// Device Commands (Gps.Command*) are SUPER_ADMIN-only — not granted here.
    /// Narrower than TENANT_ADMIN (no platform user/role admin).
    /// Includes driver create/update/delete so Owner can manage the fleet roster.
    /// </summary>
    public static readonly string[] Owner =
    [
        "Platform.Dashboard.View", "Platform.Branches.View",
        "Vehicle.View",
        "Driver.View", "Driver.Create", "Driver.Update", "Driver.Delete",
        "Driver.Assign", "Driver.ManageStatus", "Driver.ViewPerformance", "Driver.ManagePerformanceWeights",
        "Booking.View", "Trip.View", "Route.View", "GPS.View", "Report.View",
        "Fuel.View", "Fuel.Create", "Fuel.Update", "FuelSensor.View",
        "Gps.AlertView", "Gps.AlertAcknowledge", "Gps.AlertResolve", "Gps.AlertArchive",
        "Gps.GeofenceManage",
        "Maintenance.View", "Maintenance.Report.View",
        "Settlement.View", "Payment.View", "Invoice.View",
        "Ai.View", "Ai.Chat", "Ai.ViewPredictions", "Ai.ViewRecommendations",
        "Notification.View",
        "SmartOps.AlertView", "SmartOps.AlertManage",
        // Guardian AI: the owner is alerted first, confirms "this was me", arms vehicles and reports theft.
        // Remote immobilization (Guardian.Immobilize) stays SUPER_ADMIN-only.
        GuardianPermissions.View, GuardianPermissions.Manage, GuardianPermissions.Acknowledge, GuardianPermissions.IncidentManage
    ];

    public static readonly string[] FleetManager =
    [
        "Platform.Dashboard.View", "Platform.Branches.View", "Trip.View", "Trip.Create", "Trip.Update", "Trip.Delete", "Trip.Assign",
        "Vehicle.View", "Vehicle.Create", "Vehicle.Update", "Vehicle.Delete",
        "Driver.View", "Driver.Create", "Driver.Update", "Driver.Delete", "Driver.Assign", "Driver.Manage", "Driver.ManageStatus", "Driver.ViewPerformance", "Driver.ManagePerformanceWeights", "GPS.View", "Fuel.View", "Fuel.Create", "Fuel.Update", "FuelSensor.View",
        "Gps.AlertView", "Gps.AlertAcknowledge", "Gps.AlertResolve", "Gps.AlertArchive",
        "Maintenance.View", "Maintenance.Manage", "Maintenance.Request.Create", "Maintenance.Request.Approve", "Maintenance.WorkOrder.Manage", "Maintenance.Workshop.Manage", "Maintenance.Vendor.Manage", "Maintenance.Report.View", "Report.View",
        "Ai.View", "Ai.Manage", "Ai.ExecuteWrite",
        "Ai.Chat", "Ai.ViewPredictions", "Ai.RunPredictions",
        "Ai.ViewRecommendations", "Ai.RefreshRecommendations", "Ai.ViewProviderHealth",
        "Notification.View", "Notification.Manage",
        "SmartOps.AlertView", "SmartOps.AlertManage",
        "Invoice.View"
    ];

    public static readonly string[] DriverManager =
    [
        "Platform.Dashboard.View", "Platform.Branches.View",
        "Driver.View", "Driver.Create", "Driver.Update", "Driver.Assign", "Driver.Manage", "Driver.ManageStatus", "Driver.ViewPerformance", "Driver.ManagePerformanceWeights",
        "Vehicle.View",
        "GPS.View",
        "Gps.AlertView",
        "Trip.View",
        "Report.View",
        "Notification.View"
    ];

    public static readonly string[] Dispatcher =
    [
        "Platform.Dashboard.View", "Booking.View", "Booking.Create", "Booking.Update", "Booking.Delete",
        "Trip.View", "Trip.Create", "Trip.Update", "Trip.Delete", "Trip.Assign",
        "Route.View", "Route.Create", "Route.Update", "Route.Delete",
        "Vehicle.View", "Driver.View", "GPS.View", "Customer.View", "Customer.Create", "Customer.Update",
        "Gps.AlertView", "Gps.AlertAcknowledge",
        "Ai.View",
        "Ai.Chat", "Ai.ViewPredictions", "Ai.ViewRecommendations",
        "Notification.View",
        "SmartOps.AlertView", "SmartOps.AlertManage"
    ];

    /// <summary>
    /// GPS monitoring operator — live map, trackers/geofences, alerts, telemetry, playback (no bookings/finance).
    /// Device Commands are SUPER_ADMIN-only (not GPS_OPERATOR).
    /// </summary>
    public static readonly string[] GpsOperator =
    [
        "Platform.Dashboard.View",
        "Vehicle.View", "Driver.View",
        "GPS.View", "Gps.DeviceManage", "Gps.GeofenceManage", "Report.View", "Fuel.View",
        "FuelSensor.View", "FuelSensor.Manage",
        "Gps.AlertView", "Gps.AlertAcknowledge", "Gps.AlertResolve", "Gps.AlertArchive",
        "Trip.View",
        "Notification.View",
        GuardianPermissions.View, GuardianPermissions.Acknowledge
    ];

    public static readonly string[] Accountant =
    [
        "Platform.Dashboard.View", "Payment.View", "Payment.Create", "Payment.Update",
        "Invoice.View", "Invoice.Manage", "Settlement.View", "Settlement.Manage", "Report.View",
        "Fuel.View", "Fuel.Create", "Fuel.Update",
        "Maintenance.Report.View", "Maintenance.View",
        "Notification.View"
    ];

    public static readonly string[] Driver =
    [
        "Trip.View", "GPS.View", "Fuel.View", "Fuel.Create", "Maintenance.Request.Create", "Maintenance.View",
        "Gps.AlertView", "Gps.AlertAcknowledge",
        "Notification.View"
    ];

    public static IReadOnlyList<(string RoleCode, string[] Permissions)> StandardRoles { get; } =
    [
        ("TENANT_ADMIN", TenantAdmin),
        ("OWNER", Owner),
        ("FLEET_MANAGER", FleetManager),
        ("DRIVER_MANAGER", DriverManager),
        ("DISPATCHER", Dispatcher),
        ("GPS_OPERATOR", GpsOperator),
        ("ACCOUNTANT", Accountant),
        ("DRIVER", Driver),
    ];
}
