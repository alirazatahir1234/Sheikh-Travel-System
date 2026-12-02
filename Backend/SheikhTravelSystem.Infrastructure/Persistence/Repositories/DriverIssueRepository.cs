using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Triage;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>The driver's vehicle and its live tracker facts. Only vehicles assigned to the driver in this company.</summary>
public sealed class DriverIssueRepository(IDbConnectionFactory dbFactory) : IDriverIssueRepository
{
    public async Task<DriverVehicleLive?> FindDriverVehicleAsync(int tenantId, int driverId, int? vehicleId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var p = new { TenantId = tenantId, DriverId = driverId, VehicleId = vehicleId, Today = nowUtc.Date, Since30 = nowUtc.Date.AddDays(-29), Fresh = nowUtc.AddMinutes(-30) };
        var row = await c.FirstOrNullAsync<(int Id, string Plate, decimal? Speed, bool? Ignition, DateTime? LastUpdate)>(new CommandDefinition($"""
            SELECT TOP 1 v.Id, COALESCE(NULLIF(LTRIM(RTRIM(v.RegistrationNumber)), N''), v.Name), vcl.Speed, vcl.Ignition, vcl.LastUpdate
            FROM Vehicles v
            LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
              AND v.Id IN ({DriverAppSql.AssignedVehicleIdsUnion})
              AND (@VehicleId IS NULL OR v.Id = @VehicleId)
            ORDER BY CASE WHEN EXISTS (SELECT 1 FROM AssignmentHistory ah WHERE ah.VehicleId = v.Id AND ah.DriverId = @DriverId
                          AND ah.TenantId = @TenantId AND ah.IsDeleted = 0 AND ah.Status = N'Active') THEN 0 ELSE 1 END, v.Id
            """, p, cancellationToken: ct));
        if (row is null) return null;

        var q = new { TenantId = tenantId, VehicleId = row.Value.Id, p.Today, p.Since30, p.Fresh };
        var coolant = await c.ExecuteScalarAsync<decimal?>(new CommandDefinition("""
            SELECT LastValue FROM VehicleSignalDaily
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND Day = @Today AND Signal = N'CoolantTemp' AND LastAt >= @Fresh
            """, q, cancellationToken: ct));
        var faults = await c.QuerySingleAsync<(string? Today, int Days)>(new CommandDefinition("""
            SELECT (SELECT Codes FROM VehicleSignalDaily WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND Day = @Today AND Signal = N'FaultCodes'),
                   (SELECT COUNT(*) FROM VehicleSignalDaily WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND Day >= @Since30 AND Signal = N'FaultCodes')
            """, q, cancellationToken: ct));

        var fresh = row.Value.LastUpdate is { } at && at >= p.Fresh;
        return new DriverVehicleLive(row.Value.Id, row.Value.Plate, new VehicleLiveFacts(
            fresh ? row.Value.Speed : null, fresh ? row.Value.Ignition : null, fresh ? row.Value.LastUpdate : null,
            coolant, faults.Today, faults.Days));
    }
}
