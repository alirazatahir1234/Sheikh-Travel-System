namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// SG-01 Stage 1 allowlist — seeded from the pass-1 sweep
/// (<c>docs/audit/SG-01-sweep.md</c> original 41 LEAK + 8 AUTHORIZATION BUG rows).
/// <para>
/// <b>This allowlist may only shrink — never grow.</b>
/// Remove an entry when that path is fixed (Stage 2 AUTH, then Stage 3 LEAK).
/// Do not add entries for new debt: a new unfiltered handler must fail this guard.
/// Legitimate platform-scope SQL uses <c>// PLATFORM-SCOPE</c> in source instead.
/// </para>
/// </summary>
public static class Sg01TenantSqlGuardAllowlist
{
    /// <summary>
    /// Identifier format matches the scanner: <c>{FileName}::{MethodName}</c>,
    /// plus <see cref="Entry.QueryId"/> when the sweep listed multiple queries in one method.
    /// </summary>
    public sealed record Entry(
        string FileName,
        string MethodName,
        string QueryId,
        string Classification,
        string SweepNote)
    {
        public string ScannerId => $"{FileName}::{MethodName}";
    }

    public const int Stage1SeedCount = 49;

    public static readonly IReadOnlyList<Entry> Entries =
    [
        // --- LEAK (41 seeded; Step 1 removed ScanAsync + GetComplianceDocumentsAsync;
        // Step 2 removed CustomerPortal GetBookedSeatsNearPickupAsync / GetVehiclesAsync / IsSeatTakenAsync
        // and GetRetentionEstimateAsync covered by PLATFORM-SCOPE) — pass-1 sweep table, in sweep order ---
        new("DriverAppRepository.cs", "GetDashboardStatsAsync", "earnings subquery", "LEAK", "Payments join omits TenantId"),
        new("DriverAppRepository.cs", "GetDriverFullNameAsync", "GetDriverFullNameAsync", "LEAK", "Drivers by Id"),
        new("DriverAppRepository.cs", "GetInspectionHistoryAsync", "GetInspectionHistoryAsync", "LEAK", "Inspections TenantId IS NULL or match"),
        new("DriverAppRepository.cs", "GetVehicleNameAsync", "GetVehicleNameAsync", "LEAK", "Vehicles by Id"),
        new("CompanyRepository.cs", "GetAssignedRolesAsync", "GetAssignedRolesAsync", "LEAK", "UserRoles by UserId"),
        new("CompanyRepository.cs", "GetPasswordChangedAtAsync", "GetPasswordChangedAtAsync", "LEAK", "Users by UserId"),
        new("NotificationRepository.cs", "GetDeliveryLogsAsync", "GetDeliveryLogsAsync", "LEAK", "NotificationDeliveryLogs by NotificationId"),
        new("NotificationRepository.cs", "GetPreferencesAsync", "GetPreferencesAsync", "LEAK", "NotificationPreferences by UserId"),
        new("TripRepository.cs", "AssignDriverAsync", "TripNumber", "LEAK", "Trips by Id"),
        new("TripRepository.cs", "ClearDriverAssignmentAsync", "TripNumber", "LEAK", "Trips by Id"),
        new("TripRepository.cs", "CreateAsync", "Customers EXISTS", "LEAK", "Customers by Id"),
        new("TripRepository.cs", "CreateAsync", "Routes EXISTS", "LEAK", "Routes by Id"),
        new("TripRepository.cs", "GetDetailAsync", "documents", "LEAK", "TripDocuments by TripId"),
        new("TripRepository.cs", "GetDetailAsync", "expenses", "LEAK", "TripExpenses by TripId"),
        new("TripRepository.cs", "GetDetailAsync", "openAlerts", "LEAK", "GpsAlertEvents by VehicleId"),
        new("TripRepository.cs", "GetDetailAsync", "passengers", "LEAK", "TripPassengers by TripId"),
        new("TripRepository.cs", "GetDetailAsync", "stops", "LEAK", "TripStops by TripId"),
        new("TripRepository.cs", "GetDetailAsync", "timeline", "LEAK", "TripStatusHistory by TripId"),
        new("TripRepository.cs", "GetRouteSummaryAsync", "live loc", "LEAK", "VehicleCurrentLocation by VehicleId"),
        new("TripRepository.cs", "OptimizeRouteAsync", "route", "LEAK", "Routes by Id"),
        new("TripRepository.cs", "UpdateStatusAsync", "TripNumber", "LEAK", "Trips by Id"),
        new("UserRepository.cs", "ExistsAsync", "ExistsAsync", "LEAK", "Users by Id"),
        new("UserRepository.cs", "GetAssignedRolesAsync", "GetAssignedRolesAsync", "LEAK", "UserRoles by UserId"),
        new("UserRepository.cs", "GetByIdAsync", "GetByIdAsync", "LEAK", "Users by Id"),
        new("UserRepository.cs", "GetOrgInfoAsync", "GetOrgInfoAsync", "LEAK", "Users by Id"),
        new("UserRepository.cs", "GetPasswordInfoAsync", "GetPasswordInfoAsync", "LEAK", "Users by Id"),
        new("UserRepository.cs", "GetProfileAsync", "GetProfileAsync", "LEAK", "Users by Id"),
        new("UserRepository.cs", "GetTenantIdAsync", "GetTenantIdAsync", "LEAK", "Users by Id"),
        new("VehicleRepository.cs", "GetMaintenancePagedAsync", "GetMaintenancePagedAsync", "LEAK", "Maintenance by VehicleId"),
        new("WhatsAppAutomationRepository.cs", "ListActiveEnRouteTripVehicleIdsAsync", "ListActiveEnRouteTripVehicleIdsAsync", "LEAK", "Trips unscoped"),

        // --- AUTHORIZATION BUG (8) — pass-1 sweep table, in sweep order ---
        new("GetDriversQuery.cs", "Handle", "GetDriverStatsQueryHandler", "AUTHORIZATION BUG", "request.TenantId ?? platformScope"),
        new("GetDriversQuery.cs", "Handle", "GetDriversQueryHandler / ResolveTenantFilter", "AUTHORIZATION BUG", "request.TenantId via EnsureTenantAccess"),
        new("CompanyRepository.cs", "GetCompanyFeaturesAsync", "GetCompanyFeaturesAsync", "AUTHORIZATION BUG", "request.TenantId ?? ITenantContext"),
        new("UserRepository.cs", "EmailExistsInTenantAsync / EmailExistsForOtherAsync", "EmailExistsInTenantAsync / EmailExistsForOtherAsync", "AUTHORIZATION BUG", "TenantId from caller/request CompanyId"),
        new("UserRepository.cs", "EnsureOrgBelongsToTenantAsync", "EnsureOrgBelongsToTenantAsync", "AUTHORIZATION BUG", "TenantId from caller"),
        new("UserRepository.cs", "GetActiveRoleCodesAsync / ActivePlatformRoleExistsAsync", "GetActiveRoleCodesAsync / ActivePlatformRoleExistsAsync", "AUTHORIZATION BUG", "TenantId from caller"),
        new("UserRepository.cs", "GetCompanyUserSummaryAsync", "GetCompanyUserSummaryAsync", "AUTHORIZATION BUG", "request TenantId when supplied"),
        new("UserRepository.cs", "GetPagedAsync", "GetPagedAsync", "AUTHORIZATION BUG", "query TenantId when supplied"),
    ];

    public static bool IsAllowed(string fileName, string methodName)
    {
        fileName = Path.GetFileName(fileName);
        foreach (var e in Entries)
        {
            if (!FileMatches(e.FileName, fileName))
                continue;
            if (MethodMatches(e.MethodName, methodName))
                return true;
        }

        return false;
    }

    public static bool FileMatches(string allowlistedFileName, string actualFileName)
    {
        actualFileName = Path.GetFileName(actualFileName);
        return string.Equals(allowlistedFileName, actualFileName, StringComparison.OrdinalIgnoreCase);
    }

    public static bool MethodMatches(string allowlisted, string actual)
    {
        foreach (var part in allowlisted.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(part, actual, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(part + "Async", actual, StringComparison.OrdinalIgnoreCase))
                return true;
            if (actual.EndsWith("Async", StringComparison.OrdinalIgnoreCase)
                && actual.Length > 5
                && string.Equals(part, actual[..^5], StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
