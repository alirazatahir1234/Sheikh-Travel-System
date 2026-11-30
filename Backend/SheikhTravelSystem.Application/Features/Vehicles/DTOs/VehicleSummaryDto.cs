namespace SheikhTravelSystem.Application.Features.Vehicles.DTOs;

/// <summary>
/// Fleet register KPIs computed in SQL over the whole tenant fleet (not a page of the list).
/// Active fleet excludes Draft and Retired. GPS online uses the 30-minute last-seen window.
/// </summary>
public sealed record VehicleSummaryDto
{
    public int TotalFleet { get; init; }
    public int OnTrip { get; init; }
    public int Available { get; init; }
    public int MaintenanceDue { get; init; }
    public int GpsOnline { get; init; }
    public int GpsOffline { get; init; }
    public int NoTracker { get; init; }
    public int InsuranceExpired { get; init; }
    public int InsuranceExpiringSoon { get; init; }
    public int InsuranceWindowDays { get; init; }
    public int GpsOnlineWindowMinutes { get; init; }
    public DateTime GeneratedAtUtc { get; init; }
}
