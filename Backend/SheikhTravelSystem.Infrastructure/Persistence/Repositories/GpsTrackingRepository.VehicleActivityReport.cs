using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class GpsTrackingRepository
{
    /// <summary>
    /// Most uncached address lookups for the overspeed places of one report. A cache miss waits for
    /// the free geocoder's rate limit (about one a second); a place left unnamed shows its coordinates.
    /// </summary>
    private const int MaxReportPlaceLookups = 10;

    private sealed class ReportVehicleRow
    {
        public string? VehicleName { get; set; }
        public string? PlateNumber { get; set; }
        public string? GroupName { get; set; }
        public string? DriverName { get; set; }
        public string? DeviceModel { get; set; }
        public string? Imei { get; set; }
    }

    public async Task<ApiResponse<VehicleActivityReportDto>> GetVehicleActivityReportAsync(GetVehicleActivityReportQuery request, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var fromDate = GpsUtcDateTime.AsUtc(request.FromDate ?? now.AddDays(-1));
        var toDate = GpsUtcDateTime.AsUtc(request.ToDate ?? now);

        var validation = TripVehicleQueryValidation.ValidateHistoryRequest<VehicleActivityReportDto>(
            request.VehicleId, fromDate, toDate);
        if (validation is not null) return validation;

        // The report covers the elapsed part of the period, like the History replay.
        var effectiveTo = GpsUtcDateTime.ClampToNow(toDate, now);
        if (effectiveTo <= fromDate)
            return ApiResponse<VehicleActivityReportDto>.FailResponse("No tracking points in this period.");

        // Company gate: the vehicle is read with the caller's TenantId. Another company's vehicle id
        // gets the same answer as one that does not exist, before any position or Traccar call.
        var source = await tripVehicleQuery.ResolveVehicleAsync(request.VehicleId!.Value, cancellationToken);
        if (source is null)
            return ApiResponse<VehicleActivityReportDto>.FailResponse("Vehicle not found.");

        var vehicleId = source.VehicleId;
        var vehicleContext = await tripVehicleQuery.BuildContextAsync(vehicleId, cancellationToken);
        if (vehicleContext is null)
            return ApiResponse<VehicleActivityReportDto>.FailResponse("Vehicle context unavailable.");

        var tenantId = tenantContext.GetRequiredTenantId();
        var timeZoneId = await timeZoneResolver.GetVehicleTimeZoneIdAsync(vehicleId, tenantId, cancellationToken);
        var timeZone = TenantTimeZoneHelper.Resolve(timeZoneId, timeZoneResolver.DefaultTimeZoneId);

        // Every fix of the period (includeRaw), and not through the replay cache: a month of raw
        // fixes is too much to hold in memory for the cache's lifetime.
        var replay = await BuildReplayResponseAsync(
            source,
            vehicleContext,
            vehicleId,
            fromDate,
            effectiveTo,
            routeMaxPoints: null,
            playbackMaxPoints: null,
            includeRaw: true,
            timeZone,
            cancellationToken);

        if (!replay.Success || replay.Data is null)
            return ApiResponse<VehicleActivityReportDto>.FailResponse(
                replay.Message ?? "No tracking points in this period.");

        var data = replay.Data;
        if (data.Timeline is null)
            return ApiResponse<VehicleActivityReportDto>.FailResponse("The report could not be built for this period.");

        ReportVehicleRow? vehicleRow;
        List<ReportGeofence> geofences;
        decimal? speedLimit;
        using (var connection = dbFactory.CreateConnection())
        {
            vehicleRow = await connection.QueryFirstOrDefaultAsync<ReportVehicleRow>(new CommandDefinition(
                """
                SELECT v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber, b.Name AS GroupName,
                       dr.FullName AS DriverName, gd.Model AS DeviceModel, gd.UniqueId AS Imei
                FROM Vehicles v
                LEFT JOIN Branches b ON b.Id = v.BranchId AND b.TenantId = v.TenantId
                LEFT JOIN GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
                    AND (gd.TenantId = v.TenantId OR gd.TenantId IS NULL)
                LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                OUTER APPLY (
                    SELECT TOP 1 a.DriverId
                    FROM AssignmentHistory a
                    WHERE a.VehicleId = v.Id AND a.IsDeleted = 0
                      AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
                    ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC
                ) assignDrv
                LEFT JOIN Drivers dr ON dr.Id = COALESCE(assignDrv.DriverId, vcl.DriverId)
                    AND dr.TenantId = v.TenantId AND dr.IsDeleted = 0
                WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                """,
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

            geofences = (await connection.QueryAsync<(
                    string Name, string AreaType, double CenterLat, double CenterLng, double RadiusMeters, string? GeoJson)>(
                    new CommandDefinition(
                        @"SELECT Name, AreaType, CenterLat, CenterLng, RadiusMeters, GeoJson
                          FROM Geofences WHERE IsDeleted = 0 AND IsActive = 1 AND TenantId = @TenantId",
                        new { TenantId = tenantId },
                        cancellationToken: cancellationToken)))
                .Select(g => new ReportGeofence(g.Name, g.AreaType, g.CenterLat, g.CenterLng, g.RadiusMeters, g.GeoJson))
                .ToList();

            // The vehicle's own speed rule first, then the company-wide one.
            speedLimit = await connection.ExecuteScalarAsync<decimal?>(new CommandDefinition(
                @"SELECT TOP 1 SpeedLimitKmh
                  FROM GpsAlertRules
                  WHERE TenantId = @TenantId AND IsActive = 1 AND IsDeleted = 0
                    AND SpeedLimitKmh IS NOT NULL AND SpeedLimitKmh > 0
                    AND (VehicleId = @VehicleId OR VehicleId IS NULL)
                  ORDER BY CASE WHEN VehicleId = @VehicleId THEN 0 ELSE 1 END, SpeedLimitKmh",
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));
        }

        var imei = vehicleRow?.Imei?.Trim();
        var vehicle = new ReportVehicleDto(
            vehicleId,
            vehicleRow?.VehicleName ?? source.VehicleName,
            vehicleRow?.PlateNumber ?? source.PlateNumber,
            vehicleRow?.DriverName,
            vehicleRow?.DeviceModel,
            string.IsNullOrEmpty(imei) ? null : imei[^Math.Min(4, imei.Length)..],
            vehicleRow?.GroupName);

        var report = VehicleActivityReportBuilder.Build(new VehicleActivityReportBuilder.Input(
            data.Route,
            data.Timeline,
            data.Events,
            geofences,
            vehicle,
            speedLimit,
            fromDate,
            effectiveTo,
            now,
            timeZone,
            timeZoneId,
            request.IncludePositionLog));

        return ApiResponse<VehicleActivityReportDto>.SuccessResponse(
            report with { Overspeeds = await NameOverspeedPlacesAsync(report.Overspeeds, cancellationToken) });
    }

    /// <summary>
    /// Street addresses for the overspeed places the timeline could not name: cache first, never
    /// through a paid provider, and no more than <see cref="MaxReportPlaceLookups"/> cache misses.
    /// </summary>
    private async Task<IReadOnlyList<ReportOverspeedDto>> NameOverspeedPlacesAsync(
        IReadOnlyList<ReportOverspeedDto> events,
        CancellationToken cancellationToken)
    {
        if (events.All(e => e.Place.Address is not null)) return events;

        var named = new List<ReportOverspeedDto>(events.Count);
        var misses = 0;
        foreach (var e in events)
        {
            if (e.Place.Address is not null || misses >= MaxReportPlaceLookups)
            {
                named.Add(e);
                continue;
            }

            string? address = null;
            try
            {
                var found = await geocoder.GetAddressAsync(
                    e.Place.Latitude,
                    e.Place.Longitude,
                    forceRefresh: false,
                    cancellationToken,
                    allowGoogle: false);
                if (found?.FromCache != true) misses++;
                address = TripReplayAddressEnricher.FormatResolvedAddress(found);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                misses++;
            }

            named.Add(address is null ? e : e with { Place = e.Place with { Address = address } });
        }

        return named;
    }
}
