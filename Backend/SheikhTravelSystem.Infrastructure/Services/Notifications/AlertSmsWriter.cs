using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Reads what an alert SMS needs about a vehicle (plate, last position, driver, company time)
/// and hands it to <see cref="AlertSmsComposer"/>. Every lookup is rooted in the vehicle of this company.
/// </summary>
public sealed class AlertSmsWriter(
    IDbConnectionFactory dbFactory,
    ITenantTimeZoneResolver timeZones) : IAlertSmsWriter
{
    public async Task<string?> ComposeForVehicleAsync(
        int tenantId,
        int vehicleId,
        string eventText,
        DateTime eventTimeUtc,
        CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0 || vehicleId <= 0)
            return null;

        using var connection = dbFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<VehicleRow>(new CommandDefinition(
            """
            SELECT v.RegistrationNumber AS Plate, v.Name,
                   c.Latitude, c.Longitude, c.Address, c.Speed,
                   d.FullName AS DriverName
            FROM Vehicles v
            LEFT JOIN VehicleCurrentLocation c ON c.VehicleId = v.Id
            LEFT JOIN Drivers d
                   ON d.TenantId = v.TenantId AND d.IsDeleted = 0
                  AND d.Id = COALESCE(
                        c.DriverId,
                        (SELECT TOP 1 a.DriverId
                         FROM AssignmentHistory a
                         WHERE a.TenantId = v.TenantId AND a.VehicleId = v.Id AND a.IsDeleted = 0
                           AND a.Status = N'Active' AND a.DriverId IS NOT NULL
                         ORDER BY a.StartAt DESC))
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """,
            new { VehicleId = vehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (row is null)
            return null;

        var zone = await timeZones.GetTenantTimeZoneAsync(tenantId, cancellationToken);
        var utc = DateTime.SpecifyKind(eventTimeUtc, DateTimeKind.Utc);
        var localTime = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);

        var label = !string.IsNullOrWhiteSpace(row.Plate) ? row.Plate
            : !string.IsNullOrWhiteSpace(row.Name) ? row.Name
            : $"Vehicle {vehicleId}";

        return AlertSmsComposer.Compose(new AlertSmsFacts(
            label,
            eventText,
            localTime,
            row.Address,
            row.DriverName,
            row.Speed,
            row.Latitude,
            row.Longitude));
    }

    private sealed class VehicleRow
    {
        public string? Plate { get; init; }
        public string? Name { get; init; }
        public double? Latitude { get; init; }
        public double? Longitude { get; init; }
        public string? Address { get; init; }
        public decimal? Speed { get; init; }
        public string? DriverName { get; init; }
    }
}
