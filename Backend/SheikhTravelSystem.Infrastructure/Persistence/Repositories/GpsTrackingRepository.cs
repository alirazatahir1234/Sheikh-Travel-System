using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using System.Globalization;
using System.Text;
using SheikhTravelSystem.Application.Features.Notifications;
using MediatR;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Infrastructure.Persistence;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Application.Features.Drivers.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class GpsTrackingRepository(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAppCache cache,
    IDataScopeEngine dataScopeEngine,
    IOptions<GpsSettings> gpsSettings,
    IOptions<TraccarOptions> traccarOptions,
    IGpsFleetStatusCalculator fleetStatusCalculator,
    ITripVehicleQueryHelper tripVehicleQuery,
    IGpsTraccarFleetFetcher traccarFleetFetcher,
    IGpsPositionIngestionHelper positionIngestion,
    IGpsDeviceTelemetryUpdater telemetryUpdater,
    IGpsTripPersistenceService tripPersistence,
    IGpsAlertWriter alertWriter,
    IDriverTelematicsEnforcementService telematicsEnforcement,
    IRoadSpeedAlertEvaluator roadSpeedAlertEvaluator,
    IFuelStationStopEvaluator fuelStationStopEvaluator,
    IFuelFraudVerifier fuelFraudVerifier,
    IFleetAnomalyEvaluator fleetAnomalyEvaluator,
    MediatR.IMediator mediator,
    ITraccarClient traccar,
    IReverseGeocodingService geocoder,
    IGpsAddressBackfillQueue addressBackfill,
    IGpsAddressLookupQueue addressLookups,
    INotificationDecisionEngine decisionEngine,
    IEscalationService escalation,
    ILocationBroadcastService broadcaster,
    IDriverPerformanceScoringRepository driverPerformanceScoring,
    IPlaybackCoordinateStorage playbackCoordinateStorage,
    ITenantTimeZoneResolver timeZoneResolver,
    IGeofenceAlertNotifier geofenceNotifier,
    IGpsAutomatedCommandService automatedCommands,
    IGuardianInlineIngestService guardianInlineIngest,
    INotificationRouter notificationRouter,
    ILogger<GpsTrackingRepository> logger) : IGpsTrackingRepository
{
    /// <summary>UTC instant of local midnight "today" in the tenant's timezone (not UTC midnight).</summary>
    private async Task<DateTime> TenantTodayStartUtcAsync(int tenantId, CancellationToken cancellationToken) =>
        TenantTimeZoneHelper.LocalTodayStartUtc(
            await timeZoneResolver.GetTenantTimeZoneAsync(tenantId, cancellationToken), DateTime.UtcNow);

    private readonly IGpsAlertWriter _alertWriter = alertWriter;
    private readonly IDriverTelematicsEnforcementService _telematicsEnforcement = telematicsEnforcement;
    private readonly IOptions<TraccarOptions> _traccarOptions = traccarOptions;
    private readonly INotificationDecisionEngine _decisionEngine = decisionEngine;
    public async Task<ApiResponse<IReadOnlyList<AnalyticsReportScheduleDto>>> ListAnalyticsReportSchedulesAsync(ListAnalyticsReportSchedulesQuery request, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var rows = await connection.QueryAsync<AnalyticsReportScheduleRow>(new CommandDefinition("""
            SELECT Id, ReportType, FiltersJson, Frequency, Recipients, NextRunAt, LastRunAt, LastRunStatus, IsActive
            FROM GpsAnalyticsReportSchedules
            WHERE TenantId = @TenantId AND IsDeleted = 0
            ORDER BY CreatedAt DESC
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));

        return ApiResponse<IReadOnlyList<AnalyticsReportScheduleDto>>.SuccessResponse(
            rows.Select(r => r.ToDto()).ToList());
    }

    public async Task<ApiResponse<int>> CreateAnalyticsReportScheduleAsync(CreateAnalyticsReportScheduleCommand request, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var body = request.Body;
        var validationError = AnalyticsReportHelper.ValidateScheduleInput(body.ReportType, body.Frequency, body.Recipients);
        if (validationError is not null)
            return ApiResponse<int>.FailResponse(validationError);

        var normalizedFrequency = AnalyticsReportHelper.NormalizeFrequency(body.Frequency);
        var recipients = AnalyticsReportHelper.NormalizeRecipients(body.Recipients);
        var nextRun = AnalyticsReportHelper.ComputeNextRunAt(
            normalizedFrequency, timeZone: await timeZoneResolver.GetTenantTimeZoneAsync(tenantId, cancellationToken));
        var filtersJson = AnalyticsReportHelper.SerializeFilters(body.Filters);
        var createdBy = currentUser.UserId?.ToString() ?? "system";

        using var connection = dbFactory.CreateConnection();
        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO GpsAnalyticsReportSchedules
                (TenantId, ReportType, FiltersJson, Frequency, Recipients, NextRunAt, LastRunStatus, CreatedBy)
            VALUES
                (@TenantId, @ReportType, @FiltersJson, @Frequency, @Recipients, @NextRunAt, N'Pending', @CreatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            ReportType = AnalyticsReportHelper.NormalizeReportType(body.ReportType),
            FiltersJson = filtersJson,
            Frequency = normalizedFrequency,
            Recipients = recipients,
            NextRunAt = nextRun,
            CreatedBy = createdBy
        }, cancellationToken: cancellationToken));

        logger.LogInformation("Analytics report schedule {ScheduleId} queued (email delivery stubbed)", id);
        return ApiResponse<int>.SuccessResponse(id);
        }

    public async Task<ApiResponse<bool>> UpdateAnalyticsReportScheduleAsync(UpdateAnalyticsReportScheduleCommand request, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM GpsAnalyticsReportSchedules WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { request.Id, TenantId = tenantId }, cancellationToken: cancellationToken));
        if (exists == 0) throw new NotFoundException("AnalyticsReportSchedule", request.Id);

        var body = request.Body;
        string? normalizedFrequency = null;
        string? normalizedRecipients = null;

        if (body.Frequency is not null || body.Recipients is not null)
        {
            var current = await connection.QuerySingleAsync<(string Frequency, string Recipients)>(new CommandDefinition(
                "SELECT Frequency, Recipients FROM GpsAnalyticsReportSchedules WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { request.Id, TenantId = tenantId }, cancellationToken: cancellationToken));

            var freq = body.Frequency ?? current.Frequency;
            var recipients = body.Recipients ?? current.Recipients;
            var validationError = AnalyticsReportHelper.ValidateFrequencyAndRecipients(freq, recipients);
            if (validationError is not null)
                return ApiResponse<bool>.FailResponse(validationError);

            if (body.Frequency is not null)
                normalizedFrequency = AnalyticsReportHelper.NormalizeFrequency(freq);
            if (body.Recipients is not null)
                normalizedRecipients = AnalyticsReportHelper.NormalizeRecipients(recipients);
        }

        var nextRun = normalizedFrequency is not null
            ? AnalyticsReportHelper.ComputeNextRunAt(
                normalizedFrequency, timeZone: await timeZoneResolver.GetTenantTimeZoneAsync(tenantId, cancellationToken))
            : (DateTime?)null;

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsAnalyticsReportSchedules SET
                Frequency = COALESCE(@Frequency, Frequency),
                Recipients = COALESCE(@Recipients, Recipients),
                FiltersJson = COALESCE(@FiltersJson, FiltersJson),
                IsActive = COALESCE(@IsActive, IsActive),
                NextRunAt = COALESCE(@NextRunAt, NextRunAt),
                UpdatedAt = GETUTCDATE(),
                UpdatedBy = @UpdatedBy
            WHERE Id = @Id AND TenantId = @TenantId
            """, new
        {
            request.Id,
            TenantId = tenantId,
            Frequency = normalizedFrequency,
            Recipients = normalizedRecipients,
            FiltersJson = body.Filters is null ? null : AnalyticsReportHelper.SerializeFilters(body.Filters),
            body.IsActive,
            NextRunAt = nextRun,
            UpdatedBy = currentUser.UserId?.ToString() ?? "system"
        }, cancellationToken: cancellationToken));

        return ApiResponse<bool>.SuccessResponse(true);
        }

    public async Task<ApiResponse<bool>> DeleteAnalyticsReportScheduleAsync(DeleteAnalyticsReportScheduleCommand request, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsAnalyticsReportSchedules SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { request.Id, TenantId = tenantId }, cancellationToken: cancellationToken));

        if (affected == 0) throw new NotFoundException("AnalyticsReportSchedule", request.Id);
        return ApiResponse<bool>.SuccessResponse(true);
        }

    public async Task<ApiResponse<int>> CreateGeofenceAsync(CreateGeofenceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var dto = request.Geofence;
        var areaType = GpsGeoHelper.NormalizeAreaType(dto.AreaType);
        var tenantId = tenantContext.GetRequiredTenantId();

        var duplicate = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"SELECT COUNT(1) FROM Geofences WHERE IsDeleted = 0 AND TenantId = @TenantId AND LOWER(Name) = LOWER(@Name)",
            new { dto.Name, TenantId = tenantId },
            cancellationToken: cancellationToken));
        if (duplicate > 0)
            return ApiResponse<int>.FailResponse("A geofence with this name already exists.");

        var (centerLat, centerLng, radius) = GpsGeoHelper.NormalizeGeometry(areaType, dto.CenterLat, dto.CenterLng, dto.RadiusMeters, dto.GeoJson);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"INSERT INTO Geofences (TenantId, Name, AreaType, CenterLat, CenterLng, RadiusMeters, GeoJson, Color, Category, Description, IsActive, CreatedAt, CreatedBy, IsDeleted)
              OUTPUT INSERTED.Id
              VALUES (@TenantId, @Name, @AreaType, @CenterLat, @CenterLng, @RadiusMeters, @GeoJson, @Color, @Category, @Description, @IsActive, GETUTCDATE(), @CreatedBy, 0)",
            new
            {
                TenantId = tenantId,
                dto.Name,
                AreaType = areaType,
                CenterLat = centerLat,
                CenterLng = centerLng,
                RadiusMeters = radius,
                dto.GeoJson,
                Color = string.IsNullOrWhiteSpace(dto.Color) ? "#0f766e" : dto.Color,
                dto.Category,
                dto.Description,
                IsActive = dto.IsActive,
                CreatedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(id, "Geofence created.");
        }

    public async Task<ApiResponse<bool>> UpdateGeofenceAsync(UpdateGeofenceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var dto = request.Geofence;
        var areaType = GpsGeoHelper.NormalizeAreaType(dto.AreaType);

        var tenantId = tenantContext.GetRequiredTenantId();

        var duplicate = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"SELECT COUNT(1) FROM Geofences WHERE IsDeleted = 0 AND TenantId = @TenantId AND LOWER(Name) = LOWER(@Name) AND Id <> @Id",
            new { dto.Name, request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));
        if (duplicate > 0)
            return ApiResponse<bool>.FailResponse("A geofence with this name already exists.");

        var (centerLat, centerLng, radius) = GpsGeoHelper.NormalizeGeometry(
            areaType, dto.CenterLat, dto.CenterLng, dto.RadiusMeters, dto.GeoJson);

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE Geofences SET Name = @Name, AreaType = @AreaType, CenterLat = @CenterLat, CenterLng = @CenterLng,
              RadiusMeters = @RadiusMeters, GeoJson = @GeoJson, Color = @Color, Category = @Category,
              Description = @Description, IsActive = @IsActive, UpdatedAt = GETUTCDATE(), UpdatedBy = @UpdatedBy
              WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new
            {
                request.Id,
                TenantId = tenantId,
                dto.Name,
                AreaType = areaType,
                CenterLat = centerLat,
                CenterLng = centerLng,
                RadiusMeters = radius,
                dto.GeoJson,
                Color = string.IsNullOrWhiteSpace(dto.Color) ? "#0f766e" : dto.Color,
                dto.Category,
                dto.Description,
                dto.IsActive,
                UpdatedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Geofence updated.")
            : ApiResponse<bool>.FailResponse("Geofence not found.");
        }

    public async Task<ApiResponse<bool>> DeleteGeofenceAsync(DeleteGeofenceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE Geofences SET IsDeleted = 1, UpdatedAt = GETUTCDATE() WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (rows > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE GeofenceAssignments SET IsDeleted = 1, UpdatedAt = GETUTCDATE() WHERE GeofenceId = @Id AND IsDeleted = 0",
                new { request.Id },
                cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE GpsAlertRules SET IsDeleted = 1, IsActive = 0, UpdatedAt = GETUTCDATE()
                  WHERE GeofenceId = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { request.Id, TenantId = tenantId },
                cancellationToken: cancellationToken));
        }

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Geofence deleted.")
            : ApiResponse<bool>.FailResponse("Geofence not found.");
        }

    public async Task<ApiResponse<int>> DuplicateGeofenceAsync(DuplicateGeofenceCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var src = await connection.QueryFirstOrDefaultAsync(new CommandDefinition(
            @"SELECT Name, AreaType, CenterLat, CenterLng, RadiusMeters, GeoJson, Color, Category, Description
              FROM Geofences WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { request.Id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (src is null)
            return ApiResponse<int>.FailResponse("Geofence not found.");

        string baseName = src.Name;
        var newName = $"{baseName} (Copy)";
        var n = 2;
        while (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                   @"SELECT COUNT(1) FROM Geofences WHERE IsDeleted = 0 AND TenantId = @TenantId AND LOWER(Name) = LOWER(@Name)",
                   new { Name = newName, TenantId = tenantId },
                   cancellationToken: cancellationToken)) > 0)
        {
            newName = $"{baseName} (Copy {n++})";
        }

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"INSERT INTO Geofences (TenantId, Name, AreaType, CenterLat, CenterLng, RadiusMeters, GeoJson, Color, Category, Description, IsActive, CreatedAt, CreatedBy, IsDeleted)
              OUTPUT INSERTED.Id
              VALUES (@TenantId, @Name, @AreaType, @CenterLat, @CenterLng, @RadiusMeters, @GeoJson, @Color, @Category, @Description, 1, GETUTCDATE(), @CreatedBy, 0)",
            new
            {
                TenantId = tenantId,
                Name = newName,
                AreaType = (string)src.AreaType,
                CenterLat = (double)src.CenterLat,
                CenterLng = (double)src.CenterLng,
                RadiusMeters = (double)src.RadiusMeters,
                GeoJson = (string?)src.GeoJson,
                Color = (string?)src.Color ?? "#0f766e",
                Category = (string?)src.Category,
                Description = (string?)src.Description,
                CreatedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(id, "Geofence duplicated.");
        }

    public async Task ApplyGeofenceMonitoringAsync(
        int geofenceId,
        bool? alertOnEnter,
        bool? alertOnExit,
        int[]? vehicleIds,
        CancellationToken cancellationToken = default)
    {
        if (vehicleIds is not null)
        {
            using var connection = dbFactory.CreateConnection();
            var tenantId = tenantContext.GetRequiredTenantId();
            var wanted = vehicleIds.Distinct().ToArray();
            // Vehicle rows only — branch/department assignments made in the ERP are preserved.
            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE a SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
                FROM GeofenceAssignments a
                INNER JOIN Geofences g ON g.Id = a.GeofenceId AND g.TenantId = @TenantId
                WHERE a.GeofenceId = @GeofenceId AND a.VehicleId IS NOT NULL AND a.IsDeleted = 0
                  AND a.VehicleId NOT IN @Wanted;

                INSERT INTO GeofenceAssignments (GeofenceId, VehicleId, CreatedAt, CreatedBy, IsDeleted)
                SELECT @GeofenceId, v.Id, GETUTCDATE(), @CreatedBy, 0
                FROM Vehicles v
                WHERE v.Id IN @Wanted AND v.TenantId = @TenantId AND v.IsDeleted = 0
                  AND EXISTS (SELECT 1 FROM Geofences g WHERE g.Id = @GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0)
                  AND NOT EXISTS (SELECT 1 FROM GeofenceAssignments a
                                  WHERE a.GeofenceId = @GeofenceId AND a.VehicleId = v.Id AND a.IsDeleted = 0);
                """,
                new
                {
                    GeofenceId = geofenceId,
                    TenantId = tenantId,
                    Wanted = wanted.Length == 0 ? new[] { -1 } : wanted,
                    CreatedBy = currentUser.UserId?.ToString()
                },
                cancellationToken: cancellationToken));
        }

        if (alertOnEnter.HasValue || alertOnExit.HasValue)
        {
            await CreateGpsAlertRuleAsync(new CreateGpsAlertRuleCommand(new CreateGpsAlertRuleDto(
                VehicleId: null,
                SpeedLimitKmh: null,
                GeofenceId: geofenceId,
                AlertOnEnter: alertOnEnter ?? false,
                AlertOnExit: alertOnExit ?? false)), cancellationToken);
        }
    }

    public async Task<ApiResponse<bool>> UpsertGeofenceAssignmentsAsync(UpsertGeofenceAssignmentsCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Geofences WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = request.GeofenceId, TenantId = tenantId },
            cancellationToken: cancellationToken));
        if (exists == 0)
            return ApiResponse<bool>.FailResponse("Geofence not found.");

        var dto = request.Body;
        var createdBy = currentUser.UserId?.ToString();

        if (dto.ReplaceVehicles)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE GeofenceAssignments SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
                  WHERE GeofenceId = @GeofenceId AND VehicleId IS NOT NULL AND IsDeleted = 0",
                new { request.GeofenceId },
                cancellationToken: cancellationToken));
        }

        // Always replace org-scope so clearing branch/dept in the UI removes prior rows.
        await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE GeofenceAssignments SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
              WHERE GeofenceId = @GeofenceId AND (BranchId IS NOT NULL OR DepartmentId IS NOT NULL) AND IsDeleted = 0",
            new { request.GeofenceId },
            cancellationToken: cancellationToken));

        if (dto.VehicleIds is { Length: > 0 })
        {
            foreach (var vehicleId in dto.VehicleIds.Distinct())
            {
                var vehicleOwned = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(1) FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0",
                    new { VehicleId = vehicleId, TenantId = tenantId },
                    cancellationToken: cancellationToken));
                if (vehicleOwned == 0) continue;

                var already = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    @"SELECT COUNT(1) FROM GeofenceAssignments
                      WHERE GeofenceId = @GeofenceId AND VehicleId = @VehicleId AND IsDeleted = 0",
                    new { request.GeofenceId, VehicleId = vehicleId },
                    cancellationToken: cancellationToken));
                if (already > 0) continue;

                await connection.ExecuteAsync(new CommandDefinition(
                    @"INSERT INTO GeofenceAssignments (GeofenceId, VehicleId, CreatedAt, CreatedBy, IsDeleted)
                      VALUES (@GeofenceId, @VehicleId, GETUTCDATE(), @CreatedBy, 0)",
                    new { request.GeofenceId, VehicleId = vehicleId, CreatedBy = createdBy },
                    cancellationToken: cancellationToken));
            }
        }

        if (dto.BranchId is > 0)
        {
            var branchOwned = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Branches WHERE Id = @BranchId AND TenantId = @TenantId",
                new { dto.BranchId, TenantId = tenantId },
                cancellationToken: cancellationToken));
            if (branchOwned > 0)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    @"INSERT INTO GeofenceAssignments (GeofenceId, BranchId, CreatedAt, CreatedBy, IsDeleted)
                      VALUES (@GeofenceId, @BranchId, GETUTCDATE(), @CreatedBy, 0)",
                    new { request.GeofenceId, dto.BranchId, CreatedBy = createdBy },
                    cancellationToken: cancellationToken));
            }
        }

        if (dto.DepartmentId is > 0)
        {
            var deptOwned = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Departments WHERE Id = @DepartmentId AND TenantId = @TenantId",
                new { dto.DepartmentId, TenantId = tenantId },
                cancellationToken: cancellationToken));
            if (deptOwned > 0)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    @"INSERT INTO GeofenceAssignments (GeofenceId, DepartmentId, CreatedAt, CreatedBy, IsDeleted)
                      VALUES (@GeofenceId, @DepartmentId, GETUTCDATE(), @CreatedBy, 0)",
                    new { request.GeofenceId, dto.DepartmentId, CreatedBy = createdBy },
                    cancellationToken: cancellationToken));
            }
        }

        return ApiResponse<bool>.SuccessResponse(true, "Assignments saved.");
        }

    public async Task<ApiResponse<bool>> DeleteGeofenceAssignmentAsync(DeleteGeofenceAssignmentCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE a SET IsDeleted = 1, UpdatedAt = GETUTCDATE()
              FROM GeofenceAssignments a
              INNER JOIN Geofences g ON g.Id = a.GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0
              WHERE a.Id = @AssignmentId AND a.GeofenceId = @GeofenceId AND a.IsDeleted = 0",
            new { request.AssignmentId, request.GeofenceId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Assignment removed.")
            : ApiResponse<bool>.FailResponse("Assignment not found.");
        }

    public async Task<ApiResponse<int>> CreateGpsAlertRuleAsync(CreateGpsAlertRuleCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var dto = request.Rule;
        var tenantId = tenantContext.GetRequiredTenantId();

        if (dto.VehicleId.HasValue)
        {
            var owned = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = dto.VehicleId.Value, TenantId = tenantId },
                cancellationToken: cancellationToken));
            if (owned == 0)
                return ApiResponse<int>.FailResponse("Vehicle not found.");
        }

        if (dto.GeofenceId.HasValue)
        {
            var owned = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Geofences WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = dto.GeofenceId.Value, TenantId = tenantId },
                cancellationToken: cancellationToken));
            if (owned == 0)
                return ApiResponse<int>.FailResponse("Geofence not found.");
        }

        // Upsert one rule per (Tenant, Geofence, Vehicle) — stop duplicate Entry/Exit rules on every save.
        var existingId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            @"SELECT TOP 1 Id FROM GpsAlertRules
              WHERE TenantId = @TenantId AND IsDeleted = 0
                AND ((@GeofenceId IS NULL AND GeofenceId IS NULL) OR GeofenceId = @GeofenceId)
                AND ((@VehicleId IS NULL AND VehicleId IS NULL) OR VehicleId = @VehicleId)
                AND (
                  (@SpeedLimitKmh IS NULL AND SpeedLimitKmh IS NULL)
                  OR SpeedLimitKmh = @SpeedLimitKmh
                  OR (@GeofenceId IS NOT NULL AND SpeedLimitKmh IS NULL)
                )
              ORDER BY Id",
            new
            {
                TenantId = tenantId,
                dto.GeofenceId,
                dto.VehicleId,
                dto.SpeedLimitKmh
            },
            cancellationToken: cancellationToken));

        var ruleActive = dto.AlertOnEnter || dto.AlertOnExit;

        if (existingId is > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                @"UPDATE GpsAlertRules
                  SET AlertOnEnter = @AlertOnEnter,
                      AlertOnExit = @AlertOnExit,
                      SpeedLimitKmh = COALESCE(@SpeedLimitKmh, SpeedLimitKmh),
                      IsActive = @IsActive,
                      UpdatedAt = GETUTCDATE(),
                      UpdatedBy = @UpdatedBy
                  WHERE Id = @Id AND TenantId = @TenantId",
                new
                {
                    Id = existingId.Value,
                    TenantId = tenantId,
                    dto.AlertOnEnter,
                    dto.AlertOnExit,
                    dto.SpeedLimitKmh,
                    IsActive = ruleActive,
                    UpdatedBy = currentUser.UserId?.ToString()
                },
                cancellationToken: cancellationToken));
            return ApiResponse<int>.SuccessResponse(
                existingId.Value,
                ruleActive ? "Alert rule updated." : "Alert rule deactivated.");
        }

        if (!ruleActive)
            return ApiResponse<int>.SuccessResponse(0, "No Entry/Exit monitoring — alert rule not created.");

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"INSERT INTO GpsAlertRules (TenantId, VehicleId, SpeedLimitKmh, GeofenceId, AlertOnEnter, AlertOnExit, IsActive, CreatedAt, CreatedBy, IsDeleted)
              OUTPUT INSERTED.Id
              VALUES (@TenantId, @VehicleId, @SpeedLimitKmh, @GeofenceId, @AlertOnEnter, @AlertOnExit, 1, GETUTCDATE(), @CreatedBy, 0)",
            new
            {
                TenantId = tenantId,
                dto.VehicleId,
                dto.SpeedLimitKmh,
                dto.GeofenceId,
                dto.AlertOnEnter,
                dto.AlertOnExit,
                CreatedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(id, "Alert rule created.");
        }

    public async Task<ApiResponse<bool>> AcknowledgeGpsAlertAsync(AcknowledgeGpsAlertCommand request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanAcknowledge(currentUser))
            return ApiResponse<bool>.FailResponse("Insufficient permission to acknowledge alerts.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.IsAcknowledged = 1,
                e.Status = CASE WHEN e.Status = 'active' THEN 'acknowledged' ELSE e.Status END,
                e.AcknowledgedAt = COALESCE(e.AcknowledgedAt, GETUTCDATE()),
                e.AcknowledgedBy = COALESCE(e.AcknowledgedBy, @AcknowledgedBy),
                e.ReadAt = COALESCE(e.ReadAt, GETUTCDATE()),
                e.ReadBy = COALESCE(e.ReadBy, @AcknowledgedBy)
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id = @Id
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status IN ('active', 'acknowledged')
            """,
            new
            {
                request.Id,
                TenantId = tenantContext.GetRequiredTenantId(),
                AcknowledgedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Alert acknowledged.")
            : ApiResponse<bool>.FailResponse("Alert not found or already processed.");
        }

    public async Task<ApiResponse<int>> BulkAcknowledgeGpsAlertsAsync(
        BulkAcknowledgeGpsAlertsCommand request,
        CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanAcknowledge(currentUser))
            return ApiResponse<int>.FailResponse("Insufficient permission to acknowledge alerts.");

        var ids = request.Body.Ids?.Where(id => id > 0).Distinct().Take(200).ToList() ?? [];
        if (ids.Count == 0)
            return ApiResponse<int>.FailResponse("No alert ids provided.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.IsAcknowledged = 1,
                e.Status = CASE WHEN e.Status = 'active' THEN 'acknowledged' ELSE e.Status END,
                e.AcknowledgedAt = COALESCE(e.AcknowledgedAt, GETUTCDATE()),
                e.AcknowledgedBy = COALESCE(e.AcknowledgedBy, @AcknowledgedBy),
                e.ReadAt = COALESCE(e.ReadAt, GETUTCDATE()),
                e.ReadBy = COALESCE(e.ReadBy, @AcknowledgedBy)
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id IN @Ids
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status IN ('active', 'acknowledged')
              AND e.IsAcknowledged = 0
            """,
            new
            {
                Ids = ids,
                TenantId = tenantContext.GetRequiredTenantId(),
                AcknowledgedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(rows, $"Acknowledged {rows} alert(s).");
    }

    public async Task<ApiResponse<bool>> AssignGpsAlertAsync(
        AssignGpsAlertCommand request,
        CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanAssign(currentUser))
            return ApiResponse<bool>.FailResponse("Insufficient permission to assign alerts.");

        var name = request.Assignment.AssignedToName?.Trim();
        if (string.IsNullOrWhiteSpace(name) && request.Assignment.AssignedToUserId is null)
            return ApiResponse<bool>.FailResponse("Assignee name or user id is required.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.AssignedToUserId = @AssignedToUserId,
                e.AssignedToName = @AssignedToName,
                e.AssignedAt = GETUTCDATE(),
                e.AssignedBy = @AssignedBy
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id = @Id
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status NOT IN ('resolved', 'archived')
            """,
            new
            {
                request.Id,
                request.Assignment.AssignedToUserId,
                AssignedToName = string.IsNullOrWhiteSpace(name) ? null : name,
                TenantId = tenantContext.GetRequiredTenantId(),
                AssignedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Alert assigned.")
            : ApiResponse<bool>.FailResponse("Alert not found or already closed.");
    }

    public async Task<ApiResponse<int>> BulkAssignGpsAlertsAsync(
        BulkAssignGpsAlertsCommand request,
        CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanAssign(currentUser))
            return ApiResponse<int>.FailResponse("Insufficient permission to assign alerts.");

        var ids = request.Body.Ids?.Where(id => id > 0).Distinct().Take(200).ToList() ?? [];
        if (ids.Count == 0)
            return ApiResponse<int>.FailResponse("No alert ids provided.");

        var name = request.Body.AssignedToName?.Trim();
        if (string.IsNullOrWhiteSpace(name) && request.Body.AssignedToUserId is null)
            return ApiResponse<int>.FailResponse("Assignee name or user id is required.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.AssignedToUserId = @AssignedToUserId,
                e.AssignedToName = @AssignedToName,
                e.AssignedAt = GETUTCDATE(),
                e.AssignedBy = @AssignedBy
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id IN @Ids
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status NOT IN ('resolved', 'archived')
            """,
            new
            {
                Ids = ids,
                request.Body.AssignedToUserId,
                AssignedToName = string.IsNullOrWhiteSpace(name) ? null : name,
                TenantId = tenantContext.GetRequiredTenantId(),
                AssignedBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(rows, $"Assigned {rows} alert(s).");
    }

    public async Task<ApiResponse<bool>> MarkGpsAlertReadAsync(MarkGpsAlertReadCommand request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanView(currentUser))
            return ApiResponse<bool>.FailResponse("Insufficient permission to read alerts.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.ReadAt = COALESCE(e.ReadAt, GETUTCDATE()),
                e.ReadBy = COALESCE(e.ReadBy, @ReadBy)
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id = @Id
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status <> 'archived'
              AND e.ReadAt IS NULL
            """,
            new
            {
                request.Id,
                TenantId = tenantContext.GetRequiredTenantId(),
                ReadBy = currentUser.UserId?.ToString()
            },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Alert marked as read.")
            : ApiResponse<bool>.FailResponse("Alert not found or already read.");
        }

    public async Task<ApiResponse<bool>> ResolveGpsAlertAsync(ResolveGpsAlertCommand request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanResolve(currentUser))
            return ApiResponse<bool>.FailResponse("Insufficient permission to resolve alerts.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.IsAcknowledged = 1,
                e.Status = 'resolved',
                e.ResolvedAt = COALESCE(e.ResolvedAt, GETUTCDATE()),
                e.ResolvedBy = COALESCE(e.ResolvedBy, @ResolvedBy),
                e.ResolutionNotes = @ResolutionNotes,
                e.AcknowledgedAt = COALESCE(e.AcknowledgedAt, GETUTCDATE()),
                e.AcknowledgedBy = COALESCE(e.AcknowledgedBy, @ResolvedBy),
                e.ReadAt = COALESCE(e.ReadAt, GETUTCDATE()),
                e.ReadBy = COALESCE(e.ReadBy, @ResolvedBy)
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id = @Id
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status <> 'resolved'
              AND e.Status <> 'archived'
            """,
            new
            {
                request.Id,
                TenantId = tenantContext.GetRequiredTenantId(),
                ResolvedBy = currentUser.UserId?.ToString(),
                request.Resolution.ResolutionNotes
            },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Alert resolved.")
            : ApiResponse<bool>.FailResponse("Alert not found or already resolved.");
        }

    public async Task<ApiResponse<bool>> ArchiveGpsAlertAsync(ArchiveGpsAlertCommand request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanArchive(currentUser))
            return ApiResponse<bool>.FailResponse("Insufficient permission to archive alerts.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.Status = 'archived',
                e.ArchivedAt = COALESCE(e.ArchivedAt, GETUTCDATE()),
                e.ArchivedBy = COALESCE(e.ArchivedBy, @ArchivedBy),
                e.ReadAt = COALESCE(e.ReadAt, GETUTCDATE()),
                e.ReadBy = COALESCE(e.ReadBy, @ArchivedBy),
                e.ResolutionNotes = COALESCE(NULLIF(@ArchiveReason, ''), e.ResolutionNotes)
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id = @Id
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
              AND e.Status IN ('acknowledged', 'resolved')
            """,
            new
            {
                request.Id,
                TenantId = tenantContext.GetRequiredTenantId(),
                ArchivedBy = currentUser.UserId?.ToString(),
                request.Archive.ArchiveReason
            },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Alert archived.")
            : ApiResponse<bool>.FailResponse("Only acknowledged or resolved alerts can be archived.");
        }

    public async Task<ApiResponse<bool>> DeleteGpsAlertEventAsync(DeleteGpsAlertEventCommand request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanDelete(currentUser))
            return ApiResponse<bool>.FailResponse("Insufficient permission to delete alerts.");

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE e
            SET e.IsDeleted = 1
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE e.Id = @Id
              AND e.IsDeleted = 0
              AND v.TenantId = @TenantId
              AND v.IsDeleted = 0
            """,
            new { request.Id, TenantId = tenantContext.GetRequiredTenantId() },
            cancellationToken: cancellationToken));

        return rows > 0
            ? ApiResponse<bool>.SuccessResponse(true, "Alert deleted.")
            : ApiResponse<bool>.FailResponse("Alert not found.");
        }

    public async Task<ApiResponse<bool>> UpdateAlertSettingsAsync(UpdateAlertSettingsCommand request, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId;
        if (userId is null)
            return ApiResponse<bool>.FailResponse("No authenticated user.");

        using var connection = dbFactory.CreateConnection();
        foreach (var s in request.Settings.Settings)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                MERGE AlertSettings AS target
                USING (SELECT @UserId AS UserId, @AlertType AS AlertType) AS source
                ON target.UserId = source.UserId AND target.AlertType = source.AlertType
                WHEN MATCHED THEN
                    UPDATE SET InAppEnabled = @InAppEnabled, EmailEnabled = @EmailEnabled,
                               PushEnabled = @PushEnabled, SmsEnabled = @SmsEnabled, UpdatedAt = GETUTCDATE()
                WHEN NOT MATCHED THEN
                    INSERT (UserId, AlertType, InAppEnabled, EmailEnabled, PushEnabled, SmsEnabled, CreatedAt)
                    VALUES (@UserId, @AlertType, @InAppEnabled, @EmailEnabled, @PushEnabled, @SmsEnabled, GETUTCDATE());
                """,
                new
                {
                    UserId = userId.Value,
                    s.AlertType,
                    s.InAppEnabled,
                    s.EmailEnabled,
                    s.PushEnabled,
                    s.SmsEnabled
                },
                cancellationToken: cancellationToken));
        }

        return ApiResponse<bool>.SuccessResponse(true, "Alert settings saved.");
        }

    public async Task<ApiResponse<FleetUtilizationDto>> GetFleetUtilizationAsync(GetFleetUtilizationQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        if (fromDate > toDate)
            return ApiResponse<FleetUtilizationDto>.FailResponse("'from' must be before 'to'.");

        if (toDate - fromDate > FleetUtilizationMaxRange)
            return ApiResponse<FleetUtilizationDto>.FailResponse("Date range cannot exceed 400 days.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var snapshots = (await connection.QueryAsync<(DateTime SnapshotAt, int TotalVehicles, int Moving, int Idle, int Parked, int Offline)>(
            new CommandDefinition(
                """
                SELECT SnapshotAt, TotalVehicles, Moving, Idle, Parked, Offline
                FROM GpsFleetStatusSnapshots
                WHERE TenantId = @TenantId AND SnapshotAt BETWEEN @FromDate AND @ToDate
                ORDER BY SnapshotAt ASC
                """,
                new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
                cancellationToken: cancellationToken))).ToList();

        if (snapshots.Count == 0)
            return ApiResponse<FleetUtilizationDto>.SuccessResponse(new FleetUtilizationDto(0, 0, 0, 0, 0, "No data", []));

        var runningHours = snapshots.Sum(s => s.Moving);
        var idleHours = snapshots.Sum(s => s.Idle);
        var parkingHours = snapshots.Sum(s => s.Parked);
        var offlineHours = snapshots.Sum(s => s.Offline);
        var totalAvailableHours = snapshots.Sum(s => s.TotalVehicles);

        var utilizationPercent = totalAvailableHours > 0
            ? Math.Round(runningHours * 100m / totalAvailableHours, 1)
            : 0;

        var daily = snapshots
            .GroupBy(s => s.SnapshotAt.Date)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var totalForDay = g.Sum(s => s.TotalVehicles);
                var pct = totalForDay > 0 ? Math.Round(g.Sum(s => s.Moving) * 100m / totalForDay, 1) : 0;
                return new DailyUtilizationDto(g.Key, pct);
            })
            .ToList();

        var dto = new FleetUtilizationDto(
            runningHours, idleHours, parkingHours, offlineHours, utilizationPercent, LabelFor(utilizationPercent), daily);

        return ApiResponse<FleetUtilizationDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<TrendsDto>> GetAnalyticsTrendsAsync(GetAnalyticsTrendsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        // StatDate is a tenant-local calendar date: default range ends on the tenant's local today.
        var tenantToday = TenantTimeZoneHelper.UtcToLocalDate(
                DateTime.UtcNow, await timeZoneResolver.GetTenantTimeZoneAsync(tenantId, cancellationToken))
            .ToDateTime(TimeOnly.MinValue);
        var fromDate = (request.FromDate ?? tenantToday.AddMonths(-3)).Date;
        var toDate = (request.ToDate ?? tenantToday).Date;

        var rows = (await connection.QueryAsync<(DateTime StatDate, decimal DistanceKm, int TripCount, int? OverspeedCount)>(
            new CommandDefinition(
                """
                SELECT StatDate, DistanceKm, TripCount, OverspeedCount
                FROM GpsVehicleDailyStats
                WHERE TenantId = @TenantId AND StatDate BETWEEN @FromDate AND @ToDate
                """,
                new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
                cancellationToken: cancellationToken))).ToList();

        DateTime Bucket(DateTime d) => request.Granularity.ToLowerInvariant() switch
        {
            "monthly" => new DateTime(d.Year, d.Month, 1),
            "weekly" => d.AddDays(-(int)d.DayOfWeek),
            _ => d.Date
        };

        var points = rows
            .GroupBy(r => Bucket(r.StatDate))
            .OrderBy(g => g.Key)
            .Select(g => new TrendPointDto(g.Key, g.Sum(r => r.DistanceKm), g.Sum(r => r.TripCount), g.Sum(r => r.OverspeedCount ?? 0)))
            .ToList();

        return ApiResponse<TrendsDto>.SuccessResponse(new TrendsDto(points));
        }

    public async Task<ApiResponse<GeofenceAnalyticsDto>> GetGeofenceAnalyticsAsync(GetGeofenceAnalyticsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var events = (await connection.QueryAsync<(int GeofenceId, string GeofenceName, int VehicleId, string EventType, DateTime Timestamp)>(
            new CommandDefinition(
                """
                SELECT e.GeofenceId, g.Name AS GeofenceName, e.VehicleId, e.EventType, e.Timestamp
                FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                INNER JOIN Geofences g ON g.Id = e.GeofenceId
                WHERE e.EventType IN ('geofence_enter', 'geofence_exit') AND e.IsDeleted = 0
                  AND e.GeofenceId IS NOT NULL AND e.Timestamp BETWEEN @FromDate AND @ToDate
                ORDER BY e.VehicleId, e.GeofenceId, e.Timestamp
                """,
                new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
                cancellationToken: cancellationToken))).ToList();

        var dwellMinutesByGeofence = new Dictionary<int, List<decimal>>();
        foreach (var group in events.GroupBy(e => (e.VehicleId, e.GeofenceId)))
        {
            var ordered = group.OrderBy(e => e.Timestamp).ToList();
            for (var i = 0; i < ordered.Count - 1; i++)
            {
                if (ordered[i].EventType != "geofence_enter" || ordered[i + 1].EventType != "geofence_exit")
                    continue;

                var minutes = (decimal)(ordered[i + 1].Timestamp - ordered[i].Timestamp).TotalMinutes;
                if (minutes <= 0) continue;

                if (!dwellMinutesByGeofence.TryGetValue(group.Key.GeofenceId, out var list))
                {
                    list = [];
                    dwellMinutesByGeofence[group.Key.GeofenceId] = list;
                }
                list.Add(minutes);
            }
        }

        var byGeofence = events
            .GroupBy(e => new { e.GeofenceId, e.GeofenceName })
            .Select(g => new GeofenceVisitDto(
                g.Key.GeofenceId,
                g.Key.GeofenceName,
                g.Count(e => e.EventType == "geofence_enter"),
                g.Count(e => e.EventType == "geofence_exit"),
                dwellMinutesByGeofence.TryGetValue(g.Key.GeofenceId, out var dwell) && dwell.Count > 0
                    ? Math.Round(dwell.Average(), 1)
                    : null))
            .OrderByDescending(g => g.EntryCount + g.ExitCount)
            .ToList();

        var dto = new GeofenceAnalyticsDto(
            byGeofence.Take(10).ToList(),
            byGeofence.AsEnumerable().Reverse().Take(10).ToList(),
            events.Count(e => e.EventType == "geofence_enter"),
            events.Count(e => e.EventType == "geofence_exit"));

        return ApiResponse<GeofenceAnalyticsDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<AlertEventStatsDto>> GetAlertEventStatsAsync(GetAlertEventStatsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var sql = """
            SELECT e.EventType, e.Severity, e.Timestamp
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
            WHERE e.IsDeleted = 0 AND e.Timestamp BETWEEN @FromDate AND @ToDate
            """;

        var parameters = new DynamicParameters();
        parameters.Add("TenantId", tenantId);
        parameters.Add("FromDate", fromDate);
        parameters.Add("ToDate", toDate);

        if (request.VehicleId.HasValue)
        {
            sql += " AND e.VehicleId = @VehicleId";
            parameters.Add("VehicleId", request.VehicleId.Value);
        }

        var events = (await connection.QueryAsync<(string EventType, string Severity, DateTime Timestamp)>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))).ToList();

        var byType = events
            .GroupBy(e => GpsEventTypeNormalizer.Normalize(e.EventType))
            .Select(g => new EventTypeCountDto(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        var bySeverity = events
            .GroupBy(e => e.Severity)
            .Select(g => new EventTypeCountDto(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        var daily = events
            .GroupBy(e => e.Timestamp.Date)
            .OrderBy(g => g.Key)
            .Select(g => new DailyEventCountDto(g.Key, g.Count()))
            .ToList();

        var dto = new AlertEventStatsDto(byType, bySeverity, daily, events.Count);
        return ApiResponse<AlertEventStatsDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<List<HeatmapPointDto>>> GetPositionHeatmapAsync(GetPositionHeatmapQuery request, CancellationToken cancellationToken = default)
    {
        if (request.VehicleIds.Length == 0)
            return ApiResponse<List<HeatmapPointDto>>.FailResponse("Select at least one vehicle.");

        if (request.VehicleIds.Length > MaxVehicles)
            return ApiResponse<List<HeatmapPointDto>>.FailResponse($"Select at most {MaxVehicles} vehicles for the heatmap.");

        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var ownedVehicleIds = (await connection.QueryAsync<int>(new CommandDefinition(
            "SELECT Id FROM Vehicles WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN @VehicleIds",
            new { TenantId = tenantId, VehicleIds = request.VehicleIds },
            cancellationToken: cancellationToken))).ToList();

        if (ownedVehicleIds.Count == 0)
            return ApiResponse<List<HeatmapPointDto>>.SuccessResponse([]);

        var positions = await connection.QueryAsync<(double Latitude, double Longitude)>(new CommandDefinition(
            """
            SELECT Latitude, Longitude FROM GpsPositions
            WHERE VehicleId IN @VehicleIds AND RecordedAt BETWEEN @FromDate AND @ToDate
            """,
            new { VehicleIds = ownedVehicleIds, FromDate = fromDate, ToDate = toDate },
            cancellationToken: cancellationToken));

        var binned = positions
            .GroupBy(p => (Lat: Math.Round(p.Latitude / GridSize) * GridSize, Lng: Math.Round(p.Longitude / GridSize) * GridSize))
            .Select(g => new HeatmapPointDto(g.Key.Lat, g.Key.Lng, g.Count()))
            .OrderByDescending(p => p.Count)
            .Take(5000)
            .ToList();

        return ApiResponse<List<HeatmapPointDto>>.SuccessResponse(binned);
        }

    public async Task<ApiResponse<List<GpsVehicleHealthDto>>> GetVehicleHealthScoreAsync(GetVehicleHealthScoreQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var sql = """
            SELECT v.Id AS VehicleId, v.Name AS VehicleName, v.InsuranceExpiryDate, v.CurrentMileage,
                   d.LastBatteryLevel, d.LastRssi, d.WarrantyEnd AS TrackerWarrantyEnd
            FROM Vehicles v
            LEFT JOIN GpsDevices d ON d.Id = v.GpsDeviceId AND d.IsDeleted = 0
            WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
            """;

        var parameters = new DynamicParameters();
        parameters.Add("TenantId", tenantId);

        if (request.BranchId.HasValue)
        {
            sql += " AND v.BranchId = @BranchId";
            parameters.Add("BranchId", request.BranchId.Value);
        }

        if (request.DepartmentId.HasValue)
        {
            sql += " AND v.DepartmentId = @DepartmentId";
            parameters.Add("DepartmentId", request.DepartmentId.Value);
        }

        var vehicles = (await connection.QueryAsync<(int VehicleId, string VehicleName, DateTime? InsuranceExpiryDate, decimal CurrentMileage, decimal? LastBatteryLevel, int? LastRssi, DateTime? TrackerWarrantyEnd)>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))).ToList();

        if (vehicles.Count == 0)
            return ApiResponse<List<GpsVehicleHealthDto>>.SuccessResponse([]);

        var vehicleIds = vehicles.Select(v => v.VehicleId).ToList();
        var schedules = (await connection.QueryAsync<(int VehicleId, string IntervalType, DateTime? NextDueDate, decimal? NextDueMileage)>(
            new CommandDefinition(
                """
                SELECT VehicleId, IntervalType, NextDueDate, NextDueMileage
                FROM VehicleMaintenanceSchedules
                WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND VehicleId IN @VehicleIds
                """,
                new { TenantId = tenantId, VehicleIds = vehicleIds },
                cancellationToken: cancellationToken))).ToList();

        var result = vehicles.Select(v =>
        {
            var vehicleSchedules = schedules.Where(s => s.VehicleId == v.VehicleId).ToList();
            var maintenanceStatus = vehicleSchedules.Count == 0
                ? "None"
                : vehicleSchedules
                    .Select(s => MaintenanceScheduleHelper.ComputeStatus(s.IntervalType, s.NextDueDate, s.NextDueMileage, null, v.CurrentMileage, null))
                    .OrderByDescending(SeverityRank)
                    .First();

            return new GpsVehicleHealthDto(
                v.VehicleId,
                v.VehicleName,
                v.LastBatteryLevel,
                v.LastRssi,
                maintenanceStatus,
                v.InsuranceExpiryDate,
                ExpiryStatusFor(v.InsuranceExpiryDate),
                v.TrackerWarrantyEnd,
                ExpiryStatusFor(v.TrackerWarrantyEnd));
        }).ToList();

        return ApiResponse<List<GpsVehicleHealthDto>>.SuccessResponse(result);
        }

    public async Task<ApiResponse<List<GeofenceDto>>> GetGeofencesAsync(GetGeofencesQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var sql = """
            SELECT g.Id, g.Name, g.AreaType, g.CenterLat, g.CenterLng, g.RadiusMeters, g.GeoJson, g.IsActive,
                   g.Color, g.Category, g.Description,
                   (SELECT COUNT(1) FROM GeofenceAssignments a
                    WHERE a.GeofenceId = g.Id AND a.IsDeleted = 0 AND a.VehicleId IS NOT NULL) AS AssignedVehicleCount,
                   CAST(ISNULL(r.AlertOnEnter, 0) AS BIT) AS AlertOnEnter,
                   CAST(ISNULL(r.AlertOnExit, 0) AS BIT) AS AlertOnExit,
                   g.AppliesToAll,
                   (SELECT COUNT(1) FROM GeofenceAssignments a
                    WHERE a.GeofenceId = g.Id AND a.IsDeleted = 0 AND a.BranchId IS NOT NULL) AS BranchCount,
                   (SELECT COUNT(1) FROM GeofenceAssignments a
                    WHERE a.GeofenceId = g.Id AND a.IsDeleted = 0 AND a.DepartmentId IS NOT NULL) AS DepartmentCount,
                   (SELECT COUNT(1) FROM GeofenceAssignments a
                    WHERE a.GeofenceId = g.Id AND a.IsDeleted = 0 AND a.DriverId IS NOT NULL) AS DriverCount,
                   g.CorridorWidthMeters
            FROM Geofences g
            OUTER APPLY (
                SELECT TOP 1 ar.AlertOnEnter, ar.AlertOnExit FROM GpsAlertRules ar
                WHERE ar.GeofenceId = g.Id AND ar.TenantId = g.TenantId AND ar.VehicleId IS NULL
                  AND ar.IsDeleted = 0 AND ar.IsActive = 1
                ORDER BY ar.Id) r
            WHERE g.IsDeleted = 0 AND g.TenantId = @TenantId
            """;

        if (!string.IsNullOrWhiteSpace(request.Search))
            sql += " AND (g.Name LIKE @Search OR ISNULL(g.Category,'') LIKE @Search OR ISNULL(g.Description,'') LIKE @Search)";
        if (!string.IsNullOrWhiteSpace(request.AreaType))
            sql += " AND LOWER(g.AreaType) = LOWER(@AreaType)";
        if (request.IsActive.HasValue)
            sql += " AND g.IsActive = @IsActive";
        if (request.VehicleId.HasValue)
        {
            sql += """
                 AND (
                   g.AppliesToAll = 1
                   OR EXISTS (
                     SELECT 1 FROM GeofenceAssignments a
                     INNER JOIN Vehicles v ON v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                     WHERE a.GeofenceId = g.Id AND a.IsDeleted = 0
                       AND (a.VehicleId = v.Id
                            OR (a.BranchId IS NOT NULL AND a.BranchId = v.BranchId)
                            OR (a.DepartmentId IS NOT NULL AND a.DepartmentId = v.DepartmentId))
                   )
                 )
                """;
        }

        sql += " ORDER BY g.Name";

        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await connection.QueryAsync<GeofenceDto>(new CommandDefinition(
            sql,
            new
            {
                Search = $"%{request.Search?.Trim()}%",
                request.AreaType,
                request.IsActive,
                request.VehicleId,
                TenantId = tenantId
            },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GeofenceDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<List<GeofenceAssignmentDto>>> GetGeofenceAssignmentsAsync(GetGeofenceAssignmentsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<GeofenceAssignmentDto>(new CommandDefinition(
            """
            SELECT a.Id, a.GeofenceId, a.VehicleId, v.Name AS VehicleName, v.RegistrationNumber,
                   a.BranchId, b.Name AS BranchName, a.DepartmentId, d.Name AS DepartmentName
            FROM GeofenceAssignments a
            LEFT JOIN Vehicles v ON v.Id = a.VehicleId
            LEFT JOIN Branches b ON b.Id = a.BranchId
            LEFT JOIN Departments d ON d.Id = a.DepartmentId
            INNER JOIN Geofences g ON g.Id = a.GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0
            WHERE a.GeofenceId = @GeofenceId AND a.IsDeleted = 0
            ORDER BY v.Name, b.Name, d.Name
            """,
            new { request.GeofenceId, TenantId = tenantContext.GetRequiredTenantId() },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GeofenceAssignmentDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<GeofenceStatsDto>> GetGeofenceStatsAsync(GetGeofenceStatsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var todayStart = await TenantTodayStartUtcAsync(tenantId, cancellationToken);

        // Geofences.TenantId is added by TenantSchemaMigration — Total/Active are tenant-scoped.
        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Geofences WHERE IsDeleted = 0 AND TenantId = @TenantId",
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));
        var active = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM Geofences WHERE IsDeleted = 0 AND IsActive = 1 AND TenantId = @TenantId",
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));
        var todayEntries = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"SELECT COUNT(1) FROM GpsAlertEvents e
              INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
              WHERE e.EventType = 'geofence_enter' AND e.IsDeleted = 0
              AND e.Timestamp >= @TodayStart",
            new { TenantId = tenantId, TodayStart = todayStart },
            cancellationToken: cancellationToken));
        var todayExits = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"SELECT COUNT(1) FROM GpsAlertEvents e
              INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
              WHERE e.EventType = 'geofence_exit' AND e.IsDeleted = 0
              AND e.Timestamp >= @TodayStart",
            new { TenantId = tenantId, TodayStart = todayStart },
            cancellationToken: cancellationToken));
        var unacked = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            @"SELECT COUNT(*) FROM GpsAlertEvents e
              INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
              WHERE e.EventType IN ('geofence_enter', 'geofence_exit') AND e.IsAcknowledged = 0 AND e.IsDeleted = 0
              AND e.Timestamp > DATEADD(HOUR, -24, GETUTCDATE())",
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));

        var vehiclesInside = await CountVehiclesInsideAsync(connection, tenantId, cancellationToken);

        return ApiResponse<GeofenceStatsDto>.SuccessResponse(new GeofenceStatsDto(
            total, active, vehiclesInside, todayEntries, todayExits, unacked));
        }

    public async Task<ApiResponse<List<GpsAlertEventDto>>> GetGeofenceEventsAsync(GetGeofenceEventsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var from = request.From ?? (await TenantTodayStartUtcAsync(tenantId, cancellationToken)).AddDays(-7);
        var to = request.To ?? DateTime.UtcNow.AddDays(1);

        var rows = await connection.QueryAsync<GpsAlertEventDto>(new CommandDefinition(
            """
            SELECT TOP 200 e.Id, e.RuleId, e.VehicleId, v.Name AS VehicleName, e.EventType,
                   e.Latitude, e.Longitude, e.Speed, e.Message, e.Timestamp, e.IsAcknowledged,
                   COALESCE(e.Severity, 'medium') AS Severity,
                   COALESCE(e.Status, 'active') AS Status,
                   e.GeofenceId, g.Name AS GeofenceName
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            INNER JOIN Geofences g ON g.Id = e.GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0
            WHERE e.IsDeleted = 0 AND e.GeofenceId = @GeofenceId
              AND e.EventType IN ('geofence_enter', 'geofence_exit')
              AND e.Timestamp >= @From AND e.Timestamp < @To
            ORDER BY e.Timestamp DESC
            """,
            new { request.GeofenceId, From = from, To = to, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsAlertEventDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<List<GpsLiveFleetVehicleDto>>> GetGpsLiveFleetAsync(GetGpsLiveFleetQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var clauses = new List<string>
        {
            "v.TenantId = @TenantId",
            "v.IsDeleted = 0",
            "v.Status <> 5"
        };
        var parameters = new DynamicParameters(new { TenantId = tenantId, MaxRows = MaxFleetSize });

        if (currentUser.UserId is int userId)
        {
            var scope = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);
            DataScopeSqlBuilder.ApplyVehicleScope(parameters, scope, "v", clauses);
        }

        var whereClause = string.Join(" AND ", clauses);

        var rows = (await connection.QueryAsync<GpsLiveFleetVehicleDto>(new CommandDefinition(
            $"""
            SELECT TOP (@MaxRows)
              v.Id AS VehicleId,
              ISNULL(NULLIF(LTRIM(RTRIM(v.Name)), ''), CONCAT(N'Vehicle #', v.Id)) AS VehicleName,
              ISNULL(v.RegistrationNumber, N'') AS RegistrationNumber,
              v.VehicleType,
              CAST(v.Status AS INT) AS VehicleStatus,
              COALESCE(assignDrv.DriverId, vcl.DriverId) AS DriverId,
              dr.FullName AS DriverName,
              dr.Phone AS DriverPhone,
              CASE WHEN gd.Id IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS HasGpsDevice,
              vcl.Latitude,
              vcl.Longitude,
              vcl.LastUpdate AS LastUpdated,
              ISNULL(vcl.Speed, 0) AS Speed,
              COALESCE(vcl.Ignition, gd.LastIgnition) AS Ignition,
              vcl.Heading,
              vcl.FuelLevel,
              vcl.BatteryLevel,
              vcl.GsmSignal,
              vcl.TotalDistanceKm,
              vcl.Address,
              vcl.AlarmType,
              vcl.Temperature,
              CAST(NULL AS DECIMAL(18,4)) AS FuelConsumptionRateLph,
              CAST(NULL AS DECIMAL(18,4)) AS ObdFuelUsedLiters,
              CAST(NULL AS DECIMAL(18,4)) AS ObdOdometerKm,
              vcl.BookingId,
              gd.UniqueId AS Imei,
              gd.Name AS TrackerName,
              gd.RelayOutput,
              ISNULL(vcl.IsGpsValid, CAST(1 AS BIT)) AS IsGpsValid,
              vcl.GpsQualityCode,
              vimg.FileUrl AS ImageUrl
            FROM Vehicles v
            LEFT JOIN GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
            LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            OUTER APPLY (
                SELECT TOP 1 a.DriverId
                FROM AssignmentHistory a
                WHERE a.VehicleId = v.Id AND a.IsDeleted = 0
                  AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
                ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC
            ) assignDrv
            LEFT JOIN Drivers dr ON dr.Id = COALESCE(assignDrv.DriverId, vcl.DriverId) AND dr.IsDeleted = 0
            OUTER APPLY (
                SELECT TOP 1 vd.FileUrl
                FROM VehicleDocuments vd
                WHERE vd.VehicleId = v.Id
                  AND vd.DocumentType = N'VehicleImage'
                  AND vd.IsDeleted = 0
                  AND vd.FileUrl IS NOT NULL
                  AND LTRIM(RTRIM(vd.FileUrl)) <> N''
                ORDER BY
                    CASE
                        WHEN vd.Notes LIKE N'%|primary%' OR LOWER(LTRIM(RTRIM(vd.Notes))) = N'primary' THEN 0
                        ELSE 1
                    END,
                    vd.CreatedAt DESC
            ) vimg
            WHERE {whereClause}
            ORDER BY v.Name, v.Id
            """,
            parameters,
            cancellationToken: cancellationToken))).ToList();

        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].LastUpdated is DateTime ts)
                rows[i] = rows[i] with { LastUpdated = GpsUtcDateTime.AsUtc(ts) };
        }

        return ApiResponse<List<GpsLiveFleetVehicleDto>>.SuccessResponse(rows);
        }

    public async Task<ApiResponse<List<GpsAlertRuleDto>>> GetGpsAlertRulesAsync(GetGpsAlertRulesQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<GpsAlertRuleDto>(new CommandDefinition(
            @"SELECT r.Id, r.VehicleId, v.Name AS VehicleName, r.SpeedLimitKmh, r.GeofenceId,
                     g.Name AS GeofenceName, r.AlertOnEnter, r.AlertOnExit, r.IsActive
              FROM GpsAlertRules r
              LEFT JOIN Vehicles v ON v.Id = r.VehicleId
              LEFT JOIN Geofences g ON g.Id = r.GeofenceId
              WHERE r.IsDeleted = 0 AND r.TenantId = @TenantId ORDER BY r.Id DESC",
            new { TenantId = tenantContext.GetRequiredTenantId() },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsAlertRuleDto>>.SuccessResponse(rows.ToList());
        }

    public async Task<ApiResponse<List<GpsAlertEventDto>>> GetGpsAlertEventsAsync(GetGpsAlertEventsQuery request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanView(currentUser))
            return ApiResponse<List<GpsAlertEventDto>>.FailResponse("Insufficient permission to view alerts.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var allowedEventTypes = GpsAlertAccess.AllowedEventTypesForRoles(currentUser.Roles);
        var (from, to) = await ResolveDateRangeAsync(request.DatePreset, request.From, request.To, tenantId, cancellationToken);

        var clauses = new List<string> { "e.IsDeleted = 0", "v.TenantId = @TenantId" };
        var parameters = new DynamicParameters();
        parameters.Add("TenantId", tenantId);

        if (currentUser.UserId is int userId)
        {
            var scope = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);
            DataScopeSqlBuilder.ApplyVehicleScope(parameters, scope, "v", clauses);
        }

        if (request.VehicleId.HasValue)
        {
            clauses.Add("e.VehicleId = @VehicleId");
            parameters.Add("VehicleId", request.VehicleId.Value);
        }

        if (request.UnacknowledgedOnly == true)
            clauses.Add("e.IsAcknowledged = 0");

        if (from.HasValue)
        {
            clauses.Add("e.Timestamp >= @From");
            parameters.Add("From", from.Value);
        }

        if (to.HasValue)
        {
            clauses.Add("e.Timestamp <= @To");
            parameters.Add("To", to.Value);
        }

        if (request.DriverId.HasValue)
        {
            clauses.Add("e.DriverId = @DriverId");
            parameters.Add("DriverId", request.DriverId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.EventType))
        {
            var typeAliases = TraccarAlertEventMapper.ExpandFilterAliases(request.EventType);
            clauses.Add("LOWER(e.EventType) IN @EventTypes");
            parameters.Add("EventTypes", typeAliases.Select(t => t.ToLowerInvariant()).ToList());
        }

        if (request.GeofenceId.HasValue)
        {
            clauses.Add("e.GeofenceId = @GeofenceId");
            parameters.Add("GeofenceId", request.GeofenceId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Severity))
        {
            clauses.Add("e.Severity = @Severity");
            parameters.Add("Severity", request.Severity);
        }

        if (!string.IsNullOrWhiteSpace(request.SeverityGroup))
        {
            switch (request.SeverityGroup.Trim().ToLowerInvariant())
            {
                case "critical":
                    clauses.Add("e.Severity = 'critical'");
                    break;
                case "warning":
                    clauses.Add("e.Severity IN ('high', 'medium')");
                    break;
                case "info":
                    clauses.Add("e.Severity = 'low'");
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var normalizedStatus = request.Status.Trim().ToLowerInvariant();
            switch (normalizedStatus)
            {
                case "unread":
                    clauses.Add("e.Status = 'active' AND e.ReadAt IS NULL");
                    break;
                case "read":
                    clauses.Add("e.Status = 'active' AND e.ReadAt IS NOT NULL");
                    break;
                case "open":
                    clauses.Add("e.Status IN ('active', 'acknowledged')");
                    break;
                default:
                    clauses.Add("e.Status = @Status");
                    parameters.Add("Status", normalizedStatus);
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.ReadState))
        {
            switch (request.ReadState.Trim().ToLowerInvariant())
            {
                case "unread":
                    clauses.Add("e.ReadAt IS NULL AND e.Status <> 'archived'");
                    break;
                case "read":
                    clauses.Add("e.ReadAt IS NOT NULL");
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            clauses.Add("""
                (
                    v.Name LIKE @Search
                    OR v.RegistrationNumber LIKE @Search
                    OR d.FullName LIKE @Search
                    OR e.Message LIKE @Search
                    OR e.EventType LIKE @Search
                    OR e.AssignedToName LIKE @Search
                )
                """);
            parameters.Add("Search", $"%{request.Search.Trim()}%");
        }

        if (allowedEventTypes is not null)
        {
            clauses.Add("LOWER(e.EventType) IN @AllowedEventTypes");
            parameters.Add("AllowedEventTypes", allowedEventTypes);
        }

        var ascending = string.Equals(request.Sort, "oldest", StringComparison.OrdinalIgnoreCase);
        var orderBy = ascending ? "e.Timestamp ASC" : "e.Timestamp DESC";

        var pageSize = request.PageSize is > 0 and <= 200 ? request.PageSize.Value : (int?)null;
        var page = request.Page is > 0 ? request.Page.Value : 1;
        var pagingSql = pageSize is null
            ? ""
            : """
              
              OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
              """;
        if (pageSize is not null)
        {
            parameters.Add("Offset", (page - 1) * pageSize.Value);
            parameters.Add("PageSize", pageSize.Value);
        }

        var sql = $"""
            SELECT {AlertSelectColumns}
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            LEFT JOIN Geofences g ON g.Id = e.GeofenceId
            LEFT JOIN Drivers d ON d.Id = e.DriverId
            WHERE {string.Join(" AND ", clauses)}
            ORDER BY {orderBy}{pagingSql}
            """;

        var rows = await connection.QueryAsync<GpsAlertEventDto>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsAlertEventDto>>.SuccessResponse(GpsAlertQueryProjection.Decorate(rows, currentUser).ToList());
        }

    public async Task<ApiResponse<GpsAlertEventDto>> GetGpsAlertEventByIdAsync(GetGpsAlertEventByIdQuery request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanView(currentUser))
            return ApiResponse<GpsAlertEventDto>.FailResponse("Insufficient permission to view alerts.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var allowedEventTypes = GpsAlertAccess.AllowedEventTypesForRoles(currentUser.Roles);

        var sql = """
            SELECT e.Id, e.RuleId, e.VehicleId, v.Name AS VehicleName, e.EventType,
                   ISNULL(e.Latitude, 0) AS Latitude, ISNULL(e.Longitude, 0) AS Longitude,
                   ISNULL(e.Speed, 0) AS Speed, ISNULL(e.Message, '') AS Message,
                   e.Timestamp, e.IsAcknowledged,
                   COALESCE(e.Severity, 'medium') AS Severity,
                   COALESCE(e.Status, 'active') AS Status,
                   e.GeofenceId, g.Name AS GeofenceName,
                   e.DriverId, d.FullName AS DriverName,
                   e.ReadAt, e.ReadBy, e.AcknowledgedAt, e.AcknowledgedBy,
                   e.ResolvedAt, e.ResolvedBy, e.ResolutionNotes, e.ArchivedAt, e.ArchivedBy,
                   e.AssignedToUserId, e.AssignedToName, e.AssignedAt, e.AssignedBy
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
            LEFT JOIN Geofences g ON g.Id = e.GeofenceId
            LEFT JOIN Drivers d ON d.Id = e.DriverId
            WHERE e.Id = @Id AND e.IsDeleted = 0
            """;
        if (allowedEventTypes is not null)
        {
            sql += " AND LOWER(e.EventType) IN @AllowedEventTypes";
        }

        var row = await connection.QueryFirstOrDefaultAsync<GpsAlertEventDto>(new CommandDefinition(
            sql,
            new { request.Id, TenantId = tenantId, AllowedEventTypes = allowedEventTypes },
            cancellationToken: cancellationToken));

        return row is not null
            ? ApiResponse<GpsAlertEventDto>.SuccessResponse(GpsAlertQueryProjection.Decorate(row, currentUser))
            : ApiResponse<GpsAlertEventDto>.FailResponse("Alert event not found.");
        }

    public async Task<ApiResponse<GpsAlertStatsDto>> GetGpsAlertStatsAsync(GetGpsAlertStatsQuery request, CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanView(currentUser))
            return ApiResponse<GpsAlertStatsDto>.FailResponse("Insufficient permission to view alerts.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        // Match listEvents: merge allowed types across all role claims.
        var allowedEventTypes = GpsAlertAccess.AllowedEventTypesForRoles(currentUser.Roles);

        var clauses = new List<string>
        {
            "e.IsDeleted = 0",
            "v.TenantId = @TenantId",
            "v.IsDeleted = 0"
        };
        var parameters = new DynamicParameters();
        parameters.Add("TenantId", tenantId);
        parameters.Add("TodayStart", await TenantTodayStartUtcAsync(tenantId, cancellationToken));

        if (currentUser.UserId is int userId)
        {
            var scope = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);
            DataScopeSqlBuilder.ApplyVehicleScope(parameters, scope, "v", clauses);
        }

        if (allowedEventTypes is not null)
        {
            clauses.Add("LOWER(e.EventType) IN @AllowedEventTypes");
            parameters.Add("AllowedEventTypes", allowedEventTypes);
        }

        var sql = $"""
            SELECT
                COUNT(*) AS Total,
                SUM(CASE WHEN e.Timestamp >= @TodayStart THEN 1 ELSE 0 END) AS Today,
                SUM(CASE WHEN e.ReadAt IS NULL AND e.Status <> 'archived' THEN 1 ELSE 0 END) AS Unread,
                SUM(CASE WHEN e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Active,
                SUM(CASE WHEN e.Status = 'resolved' THEN 1 ELSE 0 END) AS Resolved,
                SUM(CASE WHEN e.Severity = 'critical' AND e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Critical,
                SUM(CASE WHEN e.Status = 'archived' THEN 1 ELSE 0 END) AS Archived,
                SUM(CASE WHEN e.Severity IN ('high', 'medium') AND e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Warning,
                SUM(CASE WHEN e.Severity = 'low' AND e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Info,
                SUM(CASE WHEN e.IsAcknowledged = 0 AND e.Status NOT IN ('resolved', 'archived') THEN 1 ELSE 0 END) AS Unacknowledged
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE {string.Join(" AND ", clauses)}
            """;

        var stats = await connection.QueryFirstAsync<GpsAlertStatsDto>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));

        return ApiResponse<GpsAlertStatsDto>.SuccessResponse(stats);
        }

    public async Task<ApiResponse<List<GpsAlertEventDto>>> GetPlatformGpsAlertEventsAsync(
        GetPlatformGpsAlertEventsQuery request,
        CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanView(currentUser))
            return ApiResponse<List<GpsAlertEventDto>>.FailResponse("Insufficient permission to view alerts.");

        using var connection = dbFactory.CreateConnection();
        var allowedEventTypes = GpsAlertAccess.AllowedEventTypesForRoles(currentUser.Roles);
        var (from, to) = await ResolveDateRangeAsync(request.DatePreset, request.From, request.To, request.TenantId, cancellationToken);

        var clauses = new List<string> { "e.IsDeleted = 0", "v.IsDeleted = 0" };
        var parameters = new DynamicParameters();

        if (request.TenantId.HasValue)
        {
            clauses.Add("v.TenantId = @TenantId");
            parameters.Add("TenantId", request.TenantId.Value);
        }

        if (request.VehicleId.HasValue)
        {
            clauses.Add("e.VehicleId = @VehicleId");
            parameters.Add("VehicleId", request.VehicleId.Value);
        }

        if (request.UnacknowledgedOnly == true)
            clauses.Add("e.IsAcknowledged = 0");

        if (from.HasValue)
        {
            clauses.Add("e.Timestamp >= @From");
            parameters.Add("From", from.Value);
        }

        if (to.HasValue)
        {
            clauses.Add("e.Timestamp <= @To");
            parameters.Add("To", to.Value);
        }

        if (request.DriverId.HasValue)
        {
            clauses.Add("e.DriverId = @DriverId");
            parameters.Add("DriverId", request.DriverId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.EventType))
        {
            var typeAliases = TraccarAlertEventMapper.ExpandFilterAliases(request.EventType);
            clauses.Add("LOWER(e.EventType) IN @EventTypes");
            parameters.Add("EventTypes", typeAliases.Select(t => t.ToLowerInvariant()).ToList());
        }

        if (request.GeofenceId.HasValue)
        {
            clauses.Add("e.GeofenceId = @GeofenceId");
            parameters.Add("GeofenceId", request.GeofenceId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Severity))
        {
            clauses.Add("e.Severity = @Severity");
            parameters.Add("Severity", request.Severity);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var normalizedStatus = request.Status.Trim().ToLowerInvariant();
            switch (normalizedStatus)
            {
                case "unread":
                    clauses.Add("e.Status = 'active' AND e.ReadAt IS NULL");
                    break;
                case "read":
                    clauses.Add("e.Status = 'active' AND e.ReadAt IS NOT NULL");
                    break;
                case "open":
                    clauses.Add("e.Status IN ('active', 'acknowledged')");
                    break;
                default:
                    clauses.Add("e.Status = @Status");
                    parameters.Add("Status", normalizedStatus);
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.ReadState))
        {
            switch (request.ReadState.Trim().ToLowerInvariant())
            {
                case "unread":
                    clauses.Add("e.ReadAt IS NULL AND e.Status <> 'archived'");
                    break;
                case "read":
                    clauses.Add("e.ReadAt IS NOT NULL");
                    break;
            }
        }

        if (allowedEventTypes is not null)
        {
            clauses.Add("LOWER(e.EventType) IN @AllowedEventTypes");
            parameters.Add("AllowedEventTypes", allowedEventTypes);
        }

        var sql = $"""
            SELECT {PlatformAlertSelectColumns}
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            INNER JOIN Tenants tn ON tn.Id = v.TenantId
            LEFT JOIN Geofences g ON g.Id = e.GeofenceId
            LEFT JOIN Drivers d ON d.Id = e.DriverId
            WHERE {string.Join(" AND ", clauses)}
            ORDER BY e.Timestamp DESC
            """;

        var rows = await connection.QueryAsync<GpsAlertEventDto>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsAlertEventDto>>.SuccessResponse(GpsAlertQueryProjection.Decorate(rows, currentUser).ToList());
    }

    public async Task<ApiResponse<GpsAlertStatsDto>> GetPlatformGpsAlertStatsAsync(
        GetPlatformGpsAlertStatsQuery request,
        CancellationToken cancellationToken = default)
    {
        if (!GpsAlertAccess.CanView(currentUser))
            return ApiResponse<GpsAlertStatsDto>.FailResponse("Insufficient permission to view alerts.");

        using var connection = dbFactory.CreateConnection();
        var allowedEventTypes = GpsAlertAccess.AllowedEventTypesForRoles(currentUser.Roles);

        var clauses = new List<string>
        {
            "e.IsDeleted = 0",
            "v.IsDeleted = 0"
        };
        var parameters = new DynamicParameters();

        if (request.TenantId.HasValue)
        {
            clauses.Add("v.TenantId = @TenantId");
            parameters.Add("TenantId", request.TenantId.Value);
        }
        // Platform view across tenants uses the platform default timezone for "today".
        parameters.Add("TodayStart", request.TenantId.HasValue
            ? await TenantTodayStartUtcAsync(request.TenantId.Value, cancellationToken)
            : TenantTimeZoneHelper.LocalTodayStartUtc(
                TenantTimeZoneHelper.Resolve(timeZoneResolver.DefaultTimeZoneId, timeZoneResolver.DefaultTimeZoneId),
                DateTime.UtcNow));

        if (allowedEventTypes is not null)
        {
            clauses.Add("LOWER(e.EventType) IN @AllowedEventTypes");
            parameters.Add("AllowedEventTypes", allowedEventTypes);
        }

        var sql = $"""
            SELECT
                COUNT(*) AS Total,
                SUM(CASE WHEN e.Timestamp >= @TodayStart THEN 1 ELSE 0 END) AS Today,
                SUM(CASE WHEN e.ReadAt IS NULL AND e.Status <> 'archived' THEN 1 ELSE 0 END) AS Unread,
                SUM(CASE WHEN e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Active,
                SUM(CASE WHEN e.Status = 'resolved' THEN 1 ELSE 0 END) AS Resolved,
                SUM(CASE WHEN e.Severity = 'critical' AND e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Critical,
                SUM(CASE WHEN e.Status = 'archived' THEN 1 ELSE 0 END) AS Archived,
                SUM(CASE WHEN e.Severity IN ('high', 'medium') AND e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Warning,
                SUM(CASE WHEN e.Severity = 'low' AND e.Status IN ('active', 'acknowledged') THEN 1 ELSE 0 END) AS Info,
                SUM(CASE WHEN e.IsAcknowledged = 0 AND e.Status NOT IN ('resolved', 'archived') THEN 1 ELSE 0 END) AS Unacknowledged
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId
            WHERE {string.Join(" AND ", clauses)}
            """;

        var stats = await connection.QueryFirstAsync<GpsAlertStatsDto>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));

        return ApiResponse<GpsAlertStatsDto>.SuccessResponse(stats);
    }

    public async Task<ApiResponse<List<AlertSettingDto>>> GetAlertSettingsAsync(GetAlertSettingsQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var saved = (await connection.QueryAsync<AlertSettingDto>(new CommandDefinition(
            """
            SELECT AlertType, InAppEnabled, EmailEnabled, PushEnabled, SmsEnabled
            FROM AlertSettings
            WHERE UserId = @UserId
            """,
            new { UserId = currentUser.UserId },
            cancellationToken: cancellationToken)))
            .ToDictionary(s => s.AlertType, StringComparer.OrdinalIgnoreCase);

        // A type that was never saved is sent by SMS (the server allows what has no row), so show it as on.
        var settings = AlertTypeCatalog.Types
            .Select(t => saved.TryGetValue(t, out var s) ? s : new AlertSettingDto(t, true, false, false, true))
            .ToList();

        return ApiResponse<List<AlertSettingDto>>.SuccessResponse(settings);
        }

    public async Task<ApiResponse<GpsEtaDto>> GetGpsEtaAsync(GetGpsEtaQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // SG-01 Step 6a: the booking, its route, trip, vehicle and live position must all be the caller's
        // tenant. Another company's booking id gets the same "not found" answer as a missing one.
        var tenantId = tenantContext.GetRequiredTenantId();
        var booking = await connection.QueryFirstOrDefaultAsync<(int Id, int? VehicleId, string? RouteSource, double? PickupLat, double? PickupLng, double? DropLat, double? DropLng, int? TripStatus)>(
            new CommandDefinition(
                @"SELECT b.Id, b.VehicleId, r.Source AS RouteSource, b.PickupLat, b.PickupLng, b.DropLat, b.DropLng,
                         (SELECT TOP 1 t.Status FROM Trips t
                          WHERE t.BookingId = b.Id AND t.TenantId = b.TenantId AND t.IsDeleted = 0
                          ORDER BY t.Id DESC) AS TripStatus
                  FROM Bookings b
                  LEFT JOIN Routes r ON r.Id = b.RouteId AND r.TenantId = b.TenantId
                  WHERE b.Id = @Id AND b.TenantId = @TenantId AND b.IsDeleted = 0",
                new { Id = request.BookingId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (booking.Id == 0 || !booking.VehicleId.HasValue)
        {
            return ApiResponse<GpsEtaDto>.FailResponse("Booking not found or no vehicle assigned.");
        }

        var position = await connection.QueryFirstOrDefaultAsync<(double Lat, double Lng)>(
            new CommandDefinition(
                @"SELECT vcl.Latitude, vcl.Longitude
                  FROM VehicleCurrentLocation vcl
                  INNER JOIN Vehicles v ON v.Id = vcl.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                  WHERE vcl.VehicleId = @VehicleId",
                new { VehicleId = booking.VehicleId.Value, TenantId = tenantId },
                cancellationToken: cancellationToken));

        if (position.Lat == 0 && position.Lng == 0)
        {
            return ApiResponse<GpsEtaDto>.FailResponse("No GPS position available for assigned vehicle.");
        }

        var (pickupLat, pickupLng) = booking.PickupLat.HasValue && booking.PickupLng.HasValue
            ? (booking.PickupLat.Value, booking.PickupLng.Value)
            : ResolvePickupCoordinates(booking.RouteSource);

        var toDrop = booking.TripStatus is int ts
            && TrafficRouteHelper.ShouldNavigateToDropoff((TripStatus)ts);
        var (targetLat, targetLng) = toDrop
            && booking.DropLat is double dlat && booking.DropLng is double dlng
            && !(dlat == 0 && dlng == 0)
            ? (dlat, dlng)
            : (pickupLat, pickupLng);

        var distanceKm = GpsGeoHelper.HaversineKm(position.Lat, position.Lng, targetLat, targetLng);
        var etaMinutes = distanceKm > 0 ? (int)Math.Ceiling(distanceKm / 40.0 * 60) : 0;

        var vehicleName = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT Name FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = booking.VehicleId.Value, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return ApiResponse<GpsEtaDto>.SuccessResponse(new GpsEtaDto(
            request.BookingId,
            booking.VehicleId.Value,
            vehicleName,
            Math.Round(distanceKm, 2),
            etaMinutes,
            position.Lat,
            position.Lng,
            pickupLat,
            pickupLng,
            TargetLatitude: targetLat,
            TargetLongitude: targetLng,
            EtaSource: TrafficRouteHelper.HaversineEstimate,
            RegionCode: MapTrafficRegions.InferRegionCode(targetLat, targetLng)));
        }

    public async Task<ApiResponse<int>> GetGeofenceBreachCountAsync(GetGeofenceBreachCountQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        // Dashboard badge: tenants without the geofencing add-on get 0 rather than a 403.
        var count = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS (
                       SELECT 1 FROM TenantFeatures
                       WHERE TenantId = @TenantId AND FeatureKey = @FeatureKey AND IsEnabled = 1)
                   THEN (SELECT COUNT(*) FROM GpsAlertEvents e
                         INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                         WHERE e.EventType IN ('geofence_enter', 'geofence_exit') AND e.IsAcknowledged = 0
                           AND e.IsDeleted = 0 AND e.Timestamp > DATEADD(HOUR, -24, GETUTCDATE()))
                   ELSE 0 END
            """,
            new { TenantId = tenantId, FeatureKey = GpsAddOnFeatureCatalog.Geofencing },
            cancellationToken: cancellationToken));

        return ApiResponse<int>.SuccessResponse(count);
        }

    public async Task<ApiResponse<List<GeofenceVehicleStateDto>>> GetGeofenceVehicleStatesAsync(GetGeofenceVehicleStatesQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<GeofenceVehicleStateDto>(new CommandDefinition(
            """
            SELECT s.GeofenceId, s.VehicleId, v.Name AS VehicleName, v.RegistrationNumber,
                   s.IsInside, s.SinceUtc, s.LastEvaluatedUtc, c.LastUpdate AS LastPositionUtc
            FROM VehicleGeofenceState s
            INNER JOIN Geofences g ON g.Id = s.GeofenceId AND g.TenantId = @TenantId AND g.IsDeleted = 0
            INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            LEFT JOIN VehicleCurrentLocation c ON c.VehicleId = s.VehicleId
            WHERE s.TenantId = @TenantId
              AND (@GeofenceId IS NULL OR s.GeofenceId = @GeofenceId)
              AND (@VehicleId IS NULL OR s.VehicleId = @VehicleId)
            ORDER BY s.GeofenceId, v.Name
            """,
            new { TenantId = tenantContext.GetRequiredTenantId(), request.GeofenceId, request.VehicleId },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GeofenceVehicleStateDto>>.SuccessResponse(rows.ToList());
    }

    public async Task<ApiResponse<TripDeviceContextDto>> GetTripContextAsync(GetTripContextQuery request, CancellationToken cancellationToken = default)
    {
        var context = await tripVehicleQuery.BuildContextAsync(
            request.VehicleId, cancellationToken);
        if (context is null)
        {
            return ApiResponse<TripDeviceContextDto>.FailResponse("Vehicle not found.");
        }

        return ApiResponse<TripDeviceContextDto>.SuccessResponse(context);
        }

    public async Task<ApiResponse<GpsFleetStatusLocalDto>> GetGpsFleetStatusLocalAsync(GetGpsFleetStatusLocalQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        DataScopeResult? scope = null;
        if (currentUser.UserId is int userId)
            scope = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);

        var result = await fleetStatusCalculator.ComputeAsync(
            connection,
            tenantId,
            gpsSettings,
            traccarOptions,
            cancellationToken,
            scope);
        return ApiResponse<GpsFleetStatusLocalDto>.SuccessResponse(result);
        }

    public async Task<ApiResponse<GpsOperatorDashboardDto>> GetGpsOperatorDashboardAsync(GetGpsOperatorDashboardQuery request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var offlineStaleMinutes = gpsSettings.Value.OfflineStaleMinutes <= 0
            ? GpsFleetStatusBuckets.DefaultOfflineStaleMinutes
            : gpsSettings.Value.OfflineStaleMinutes;
        var movingThresholdKmh = traccarOptions.Value.MovingSpeedKmh > 0
            ? traccarOptions.Value.MovingSpeedKmh
            : gpsSettings.Value.FleetMovingSpeedKmh;
        var fleet = await fleetStatusCalculator.ComputeAsync(
            connection,
            tenantId,
            gpsSettings,
            traccarOptions,
            cancellationToken);
        var todayStart = await TenantTodayStartUtcAsync(tenantId, cancellationToken);

        var health = await connection.QuerySingleAsync<(int Healthy, int Offline, int WeakGsm, int LowBattery, int NoGps, int IgnitionOn)>(
            new CommandDefinition(
                """
                SELECT
                  ISNULL(SUM(CASE
                    WHEN v.GpsDeviceId IS NOT NULL
                     AND vcl.VehicleId IS NOT NULL
                     AND DATEDIFF(MINUTE, vcl.LastUpdate, GETUTCDATE()) <= @OfflineStaleMinutes
                     AND ISNULL(vcl.BatteryLevel, 100) >= @LowBatteryThreshold
                     AND ISNULL(vcl.GsmSignal, 99) >= @WeakGsmThreshold
                     AND vcl.Latitude IS NOT NULL AND vcl.Longitude IS NOT NULL
                    THEN 1 ELSE 0 END), 0) AS Healthy,
                  ISNULL(SUM(CASE
                    WHEN v.GpsDeviceId IS NOT NULL
                     AND (vcl.VehicleId IS NULL
                          OR DATEDIFF(MINUTE, vcl.LastUpdate, GETUTCDATE()) > @OfflineStaleMinutes)
                    THEN 1 ELSE 0 END), 0) AS Offline,
                  ISNULL(SUM(CASE
                    WHEN vcl.VehicleId IS NOT NULL
                     AND DATEDIFF(MINUTE, vcl.LastUpdate, GETUTCDATE()) <= @OfflineStaleMinutes
                     AND ISNULL(vcl.GsmSignal, 0) < @WeakGsmThreshold
                    THEN 1 ELSE 0 END), 0) AS WeakGsm,
                  ISNULL(SUM(CASE
                    WHEN vcl.VehicleId IS NOT NULL
                     AND vcl.BatteryLevel IS NOT NULL
                     AND vcl.BatteryLevel < @LowBatteryThreshold
                    THEN 1 ELSE 0 END), 0) AS LowBattery,
                  ISNULL(SUM(CASE
                    WHEN v.GpsDeviceId IS NOT NULL
                     AND (vcl.VehicleId IS NULL OR vcl.Latitude IS NULL OR vcl.Longitude IS NULL)
                    THEN 1 ELSE 0 END), 0) AS NoGps,
                  ISNULL(SUM(CASE
                    WHEN vcl.Ignition = 1
                     AND DATEDIFF(MINUTE, vcl.LastUpdate, GETUTCDATE()) <= @OfflineStaleMinutes
                    THEN 1 ELSE 0 END), 0) AS IgnitionOn
                FROM Vehicles v
                LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
                """,
                new
                {
                    TenantId = tenantId,
                    OfflineStaleMinutes = offlineStaleMinutes,
                    MovingThresholdKmh = movingThresholdKmh,
                    WeakGsmThreshold,
                    LowBatteryThreshold,
                },
                cancellationToken: cancellationToken));

        var alertCounts = await connection.QuerySingleAsync<(int Overspeed, int Sos, int Geofence, int Offline, int PowerCut)>(
            new CommandDefinition(
                """
                SELECT
                  ISNULL(SUM(CASE WHEN LOWER(e.EventType) IN ('overspeed','speed_exceeded') THEN 1 ELSE 0 END), 0),
                  ISNULL(SUM(CASE WHEN LOWER(e.EventType) IN ('sos','panic') THEN 1 ELSE 0 END), 0),
                  ISNULL(SUM(CASE WHEN LOWER(e.EventType) IN ('geofence_enter','geofence_exit') THEN 1 ELSE 0 END), 0),
                  ISNULL(SUM(CASE WHEN LOWER(e.EventType) IN ('gps_offline','vehicle_offline','offline') THEN 1 ELSE 0 END), 0),
                  ISNULL(SUM(CASE WHEN LOWER(e.EventType) IN ('power_cut','power_off') THEN 1 ELSE 0 END), 0)
                FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.IsDeleted = 0 AND e.Timestamp >= @TodayStart
                """,
                new { TenantId = tenantId, TodayStart = todayStart },
                cancellationToken: cancellationToken));

        var tripsToday = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM GpsTrips t
            INNER JOIN Vehicles v ON v.Id = t.VehicleId AND v.TenantId = @TenantId
            WHERE t.StartTime >= @TodayStart
            """,
            new { TenantId = tenantId, TodayStart = todayStart },
            cancellationToken: cancellationToken));

        var todayDistance = await connection.ExecuteScalarAsync<decimal?>(new CommandDefinition(
            """
            SELECT SUM(ISNULL(t.DistanceKm, 0))
            FROM GpsTrips t
            INNER JOIN Vehicles v ON v.Id = t.VehicleId AND v.TenantId = @TenantId
            WHERE t.StartTime >= @TodayStart
            """,
            new { TenantId = tenantId, TodayStart = todayStart },
            cancellationToken: cancellationToken));

        return ApiResponse<GpsOperatorDashboardDto>.SuccessResponse(new GpsOperatorDashboardDto(
            fleet,
            health.Healthy,
            health.Offline,
            health.WeakGsm,
            health.LowBattery,
            health.NoGps,
            health.IgnitionOn,
            alertCounts.Overspeed,
            alertCounts.Sos,
            alertCounts.Geofence,
            alertCounts.Offline,
            alertCounts.PowerCut,
            tripsToday,
            todayDistance.HasValue ? (double?)Math.Round(todayDistance.Value, 1) : null));
        }

    public async Task<ApiResponse<GpsOperatorInsightDto>> PostGpsOperatorInsightsAsync(PostGpsOperatorInsightsCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var key = (request.QueryKey ?? string.Empty).Trim().ToLowerInvariant();

        if (key.Contains("offline") || key.Contains("15"))
        {
            var rows = await connection.QueryAsync<(string Name, string Plate, int Minutes)>(
                new CommandDefinition(
                    """
                    SELECT v.Name, v.RegistrationNumber AS Plate,
                           DATEDIFF(MINUTE, vcl.LastUpdate, GETUTCDATE()) AS Minutes
                    FROM Vehicles v
                    INNER JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                    WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
                      AND DATEDIFF(MINUTE, vcl.LastUpdate, GETUTCDATE()) >= @OfflineStaleMinutes
                    ORDER BY Minutes DESC
                    """,
                    new { TenantId = tenantId, OfflineStaleMinutes },
                    cancellationToken: cancellationToken));
            var bullets = rows.Take(20)
                .Select(r => $"{r.Name} ({r.Plate}) — offline {r.Minutes} min")
                .ToList();
            return ApiResponse<GpsOperatorInsightDto>.SuccessResponse(
                new GpsOperatorInsightDto(
                    "Vehicles offline > 15 minutes",
                    bullets.Count == 0
                        ? "All tracked vehicles have communicated within 15 minutes."
                        : $"{bullets.Count} vehicle(s) exceed 15 minutes without updates.",
                    bullets));
        }

        if (key.Contains("overspeed") || key.Contains("speed"))
        {
            var rows = await connection.QueryAsync<(string Name, string Plate, decimal Speed)>(
                new CommandDefinition(
                    """
                    SELECT v.Name, v.RegistrationNumber AS Plate, vcl.Speed
                    FROM Vehicles v
                    INNER JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                    WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
                      AND vcl.Speed >= 90
                    ORDER BY vcl.Speed DESC
                    """,
                    new { TenantId = tenantId },
                    cancellationToken: cancellationToken));
            var bullets = rows.Take(20)
                .Select(r => $"{r.Name} ({r.Plate}) — {r.Speed:0} km/h")
                .ToList();
            return ApiResponse<GpsOperatorInsightDto>.SuccessResponse(
                new GpsOperatorInsightDto(
                    "Overspeed now (≥ 90 km/h)",
                    bullets.Count == 0 ? "No vehicles above threshold right now." : $"{bullets.Count} vehicle(s) overspeeding.",
                    bullets));
        }

        if (key.Contains("battery"))
        {
            var rows = await connection.QueryAsync<(string Name, decimal Batt)>(
                new CommandDefinition(
                    """
                    SELECT v.Name, vcl.BatteryLevel AS Batt
                    FROM Vehicles v
                    INNER JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                    WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
                      AND vcl.BatteryLevel IS NOT NULL AND vcl.BatteryLevel < 25
                    ORDER BY vcl.BatteryLevel
                    """,
                    new { TenantId = tenantId },
                    cancellationToken: cancellationToken));
            var bullets = rows.Take(20)
                .Select(r => $"{r.Name} — {r.Batt:0}% battery")
                .ToList();
            return ApiResponse<GpsOperatorInsightDto>.SuccessResponse(
                new GpsOperatorInsightDto(
                    "Low battery trackers",
                    bullets.Count == 0 ? "No low-battery trackers." : $"{bullets.Count} tracker(s) below 25%.",
                    bullets));
        }

        if (key.Contains("alert") || key.Contains("summarize"))
        {
            var todayStart = await TenantTodayStartUtcAsync(tenantId, cancellationToken);
            var stats = await connection.QuerySingleAsync<(int Total, int Critical, int Unread)>(
                new CommandDefinition(
                    """
                    SELECT COUNT(*),
                           ISNULL(SUM(CASE WHEN LOWER(Severity) IN ('critical','high') THEN 1 ELSE 0 END), 0),
                           ISNULL(SUM(CASE WHEN e.ReadAt IS NULL AND e.Status <> 'archived' THEN 1 ELSE 0 END), 0)
                    FROM GpsAlertEvents e
                    INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                    WHERE e.IsDeleted = 0 AND e.Timestamp >= @TodayStart
                    """,
                    new { TenantId = tenantId, TodayStart = todayStart },
                    cancellationToken: cancellationToken));
            var bullets = new List<string>
            {
                $"Total today: {stats.Total}",
                $"Critical/high: {stats.Critical}",
                $"Unread: {stats.Unread}",
            };
            return ApiResponse<GpsOperatorInsightDto>.SuccessResponse(
                new GpsOperatorInsightDto("Today's GPS alerts", "Summary for today (UTC).", bullets));
        }

        if (key.Contains("geofence"))
        {
            var todayStart = await TenantTodayStartUtcAsync(tenantId, cancellationToken);
            var count = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM GpsAlertEvents e
                INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
                WHERE e.IsDeleted = 0 AND e.Timestamp >= @TodayStart
                  AND LOWER(e.EventType) IN ('geofence_enter','geofence_exit')
                """,
                new { TenantId = tenantId, TodayStart = todayStart },
                cancellationToken: cancellationToken));
            return ApiResponse<GpsOperatorInsightDto>.SuccessResponse(
                new GpsOperatorInsightDto(
                    "Geofence violations today",
                    count == 0 ? "No geofence enter/exit alerts today." : $"{count} geofence alert(s) today.",
                    count == 0 ? new List<string>() : new List<string> { $"Count: {count}" }));
        }

        return ApiResponse<GpsOperatorInsightDto>.SuccessResponse(
            new GpsOperatorInsightDto(
                "Fleet insight",
                "Try a canned query from the list (offline, overspeed, alerts, battery, geofence).",
                new List<string>()));
        }

    public async Task<ApiResponse<List<GpsFleetStatusSnapshotDto>>> GetGpsFleetStatusHistoryAsync(GetGpsFleetStatusHistoryQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        if (fromDate > toDate)
        {
            return ApiResponse<List<GpsFleetStatusSnapshotDto>>.FailResponse("'from' must be before 'to'.");
        }

        if (toDate - fromDate > FleetHistoryMaxRange)
        {
            return ApiResponse<List<GpsFleetStatusSnapshotDto>>.FailResponse("Date range cannot exceed 90 days.");
        }

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var rows = await connection.QueryAsync<GpsFleetStatusSnapshotDto>(new CommandDefinition(
            """
            SELECT SnapshotAt, TotalVehicles, Online, Offline, Moving, Idle, Parked, NeverSeen, Sos, AlertsToday
            FROM GpsFleetStatusSnapshots
            WHERE TenantId = @TenantId AND SnapshotAt BETWEEN @FromDate AND @ToDate
            ORDER BY SnapshotAt ASC
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
            cancellationToken: cancellationToken));

        return ApiResponse<List<GpsFleetStatusSnapshotDto>>.SuccessResponse(rows.ToList());
        }


    public async Task<ApiResponse<bool>> IngestPositionAsync(IngestPositionCommand request, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var dto = request.Position;
        var qualityOptions = gpsSettings.Value.PositionQuality;

        // SG-01 Step 6a: classify the caller (driver identity claim, not role name) and prove that the
        // vehicle, device, booking and driver all belong to one tenant before anything is read or written.
        var caller = GpsIngestScopePolicy.Classify(
            currentUser.UserId,
            currentUser.DriverId,
            isTrustedTraccarIngest: SheikhTravelSystem.Infrastructure.Traccar.TraccarIngestProvenance.IsActive);

        if (caller == GpsIngestCaller.Driver)
            dto = dto with { DriverId = currentUser.DriverId!.Value };

        var callerTenantId = caller is GpsIngestCaller.User or GpsIngestCaller.Driver
            ? tenantContext.TenantId
            : null;

        var scope = GpsIngestScopePolicy.Decide(
            caller,
            callerTenantId,
            await GpsIngestScopeSql.LoadAsync(connection, dto, cancellationToken));

        if (!scope.Allowed)
        {
            logger.LogWarning(
                "GPS ingest rejected for vehicle {VehicleId} (caller {Caller}): {Reason}",
                dto.VehicleId, caller, scope.Rejection);
            return ApiResponse<bool>.FailResponse(scope.Rejection!);
        }

        var tenantId = scope.TenantId;

        var recordedAt = request.Source?.FixTimeUtc is { } fixTime
            ? GpsUtcDateTime.AsUtc(fixTime)
            : DateTime.UtcNow;

        // Read the previous state before ingestion overwrites the row — both previousSpeed (for
        // trip-persistence detection below) and previousIgnition (for the ignition-transition
        // alert) depend on this happening first; a future reordering of these calls would
        // silently break both.
        var previous = await connection.QueryFirstOrDefaultAsync<(
            decimal? Speed, bool? Ignition, double? Latitude, double? Longitude, string? Address,
            int? IdenticalCoordinateStreak, bool? IsGpsValid, DateTime? LastUpdate, double? Heading)>(new CommandDefinition(
            @"SELECT vcl.Speed, vcl.Ignition, vcl.Latitude, vcl.Longitude, vcl.Address,
                     vcl.IdenticalCoordinateStreak, vcl.IsGpsValid, vcl.LastUpdate, vcl.Heading
              FROM VehicleCurrentLocation vcl
              INNER JOIN Vehicles v ON v.Id = vcl.VehicleId AND v.TenantId = @TenantId
              WHERE vcl.VehicleId = @VehicleId",
            new { dto.VehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken));
        var previousSpeed = previous.Speed;
        var previousIgnition = previous.Ignition;

        var previousSnapshot = new VehicleLocationSnapshot(
            previous.Speed,
            previous.Ignition,
            previous.Latitude,
            previous.Longitude,
            previous.Address,
            previous.IdenticalCoordinateStreak,
            previous.IsGpsValid,
            previous.LastUpdate is { } lu ? GpsUtcDateTime.AsUtc(lu) : null);

        var ingestPlan = GpsPositionQualityEvaluator.Evaluate(
            dto,
            previousSnapshot,
            request.Source,
            qualityOptions,
            recordedAt);

        if (ingestPlan.RejectEntireIngest)
        {
            if (dto.GpsDeviceId == 1)
            {
                logger.LogWarning(
                    "Rejected Traccar position for GpsDeviceId=1 vehicle {VehicleId}: {Quality}",
                    dto.VehicleId,
                    ingestPlan.QualityCode);
            }

            if (dto.GpsDeviceId.HasValue)
            {
                await telemetryUpdater.UpdateAsync(
                    connection,
                    dto.GpsDeviceId.Value,
                    recordedAt,
                    dto.Ignition,
                    dto.Speed,
                    dto.BatteryLevel,
                    dto.GsmSignal,
                    clearStickyIgnition: ingestPlan.ClearStickyIgnition,
                    expectedVehicleId: dto.VehicleId,
                    cancellationToken: cancellationToken);
            }

            return ApiResponse<bool>.SuccessResponse(
                true,
                $"Position skipped ({ingestPlan.QualityCode ?? "invalid_fix"}).");
        }

        var vclDto = dto;
        if (!ingestPlan.UpdateVclCoordinates
            && previous.Latitude is double pLat
            && previous.Longitude is double pLng)
        {
            vclDto = vclDto with { Latitude = pLat, Longitude = pLng };
        }

        // Frozen coords (full freeze or early warning): never show bogus movement speed on the live pin.
        if (ingestPlan.QualityCode == GpsPositionQualityEvaluator.QualityFrozenCoordinates)
        {
            vclDto = vclDto with { Speed = 0m };
        }
        else if (!ingestPlan.UpdateVclKinematics)
        {
            if (previous.Speed is decimal ps)
                vclDto = vclDto with { Speed = ps };
            if (previous.Heading is double ph)
                vclDto = vclDto with { Heading = ph };
        }

        var coordinatesMoved = previous.Latitude is double prevLat
                               && previous.Longitude is double prevLng
                               && DistanceMeters(prevLat, prevLng, dto.Latitude, dto.Longitude) >= 150;
        if (ingestPlan.UpdateVclCoordinates && coordinatesMoved)
        {
            vclDto = vclDto with { Address = dto.Address };
        }

        await positionIngestion.IngestAsync(
            connection,
            dto,
            recordedAt,
            ingestPlan,
            vclDto,
            cancellationToken);

        // Traccar often supplies city-only strings (e.g. "Pasrur, Punjab, PK") — upgrade via queue.
        var addressNeedsUpgrade = string.IsNullOrWhiteSpace(dto.Address)
            || TripReplayAddressEnricher.IsCoarseAddress(dto.Address);
        var previousNeedsUpgrade = string.IsNullOrWhiteSpace(previous.Address)
            || TripReplayAddressEnricher.IsCoarseAddress(previous.Address);
        var needsGeocode = addressNeedsUpgrade
            && (previousNeedsUpgrade
                || previous.Latitude is null
                || previous.Longitude is null
                || DistanceMeters(previous.Latitude.Value, previous.Longitude.Value, dto.Latitude, dto.Longitude) >= 150);

        if (needsGeocode)
        {
            addressBackfill.Enqueue(dto.VehicleId, dto.Latitude, dto.Longitude);
        }

        var bookingId = await positionIngestion.ResolveActiveBookingIdAsync(
            connection, tenantId, dto.VehicleId, dto.BookingId, cancellationToken);

        if (dto.GpsDeviceId.HasValue)
        {
            await telemetryUpdater.UpdateAsync(
                connection,
                dto.GpsDeviceId.Value,
                recordedAt,
                dto.Ignition,
                dto.Speed,
                clearStickyIgnition: ingestPlan.ClearStickyIgnition,
                expectedVehicleId: dto.VehicleId,
                cancellationToken: cancellationToken);
        }

        var ingestDto = vclDto with { BookingId = bookingId };

        if (!ingestPlan.IsGpsValid)
        {
            if (dto.GpsDeviceId == 1)
            {
                logger.LogWarning(
                    "GPS unreliable GpsDeviceId=1 vehicle {VehicleId}: {Quality} streak={Streak}",
                    dto.VehicleId,
                    ingestPlan.QualityCode,
                    ingestPlan.IdenticalCoordinateStreak);
            }

            await EvaluateGpsUnreliableAsync(connection, tenantId, ingestDto, ingestPlan, recordedAt, cancellationToken);
        }

        if (!ingestPlan.SkipMovementAlerts)
        {
            try
            {
                await EvaluateAlertsAsync(connection, ingestDto, recordedAt, ingestPlan.IsGpsValid, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Speed/geofence rules must not stop SOS, ignition and the other evaluators below for this fix.
                logger.LogError(ex, "Speed/geofence alert evaluation failed for vehicle {VehicleId}", dto.VehicleId);
            }
            try
            {
                await roadSpeedAlertEvaluator.EvaluateAsync(
                    connection, ingestDto, previous.Latitude, previous.Longitude, recordedAt, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Road speed alert evaluation failed for vehicle {VehicleId}", dto.VehicleId);
            }
            await EvaluateSosAsync(connection, ingestDto, recordedAt, cancellationToken);
            await EvaluateHarshBrakingFromPositionAsync(connection, ingestDto, recordedAt, cancellationToken);
            await EvaluateIgnitionTransitionAsync(connection, ingestDto, previousIgnition, recordedAt, cancellationToken);
            await EvaluateLowFuelAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
            try
            {
                await fuelStationStopEvaluator.EvaluateAsync(connection, ingestDto, recordedAt, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Fuel station stop evaluation failed for vehicle {VehicleId}", dto.VehicleId);
            }
            try
            {
                await fuelFraudVerifier.EvaluateAsync(connection, ingestDto, recordedAt, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Fuel fraud verification failed for vehicle {VehicleId}", dto.VehicleId);
            }
            await EvaluateLowBatteryAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
            await guardianInlineIngest.EvaluateMovementAsync(
                connection, tenantId, ingestDto.VehicleId, ingestDto.Latitude, ingestDto.Longitude, ingestDto.Speed, recordedAt, cancellationToken);
            try
            {
                await fleetAnomalyEvaluator.EvaluateAsync(
                    connection, ingestDto, previousSpeed, recordedAt, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Fleet anomaly evaluation failed for vehicle {VehicleId}", dto.VehicleId);
            }

            await EvaluateWhatsAppTripProximityAsync(ingestDto, recordedAt, cancellationToken);
        }

        // Hardware & tamper alarms fire even when coordinates are degraded/frozen (e.g. jamming or power cut inside a garage).
        await EvaluatePowerCutAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
        await EvaluateTamperAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
        await EvaluateTowAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
        await EvaluateGpsLostAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
        await LogUnknownAlarmIfUnrecognizedAsync(connection, tenantId, ingestDto, recordedAt, cancellationToken);
        await guardianInlineIngest.EvaluateTelemetryAnomalyAsync(
            connection, tenantId, ingestDto.VehicleId,
            previous.Latitude, previous.Longitude, previous.LastUpdate,
            dto.Latitude, dto.Longitude, recordedAt, ingestPlan.IsGpsValid, cancellationToken);

        // A position just arrived for this vehicle, so it's no longer offline — clear any
        // outstanding offline alert the background detector raised while it was unreachable, and
        // fire a one-time "online" event (rows affected > 0 means it actually was flagged offline).
        var clearedOffline = await connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE GpsAlertEvents
              SET IsAcknowledged = 1,
                  Status = 'resolved',
                  AcknowledgedAt = GETUTCDATE(),
                  AcknowledgedBy = 'system',
                  ResolvedAt = GETUTCDATE(),
                  ResolvedBy = 'system',
                  ResolutionNotes = N'Vehicle back online'
              WHERE VehicleId = @VehicleId
                AND EventType IN ('vehicle_offline', 'offline', 'device_offline', 'gps_offline')
                AND IsAcknowledged = 0 AND IsDeleted = 0
                AND EXISTS (SELECT 1 FROM Vehicles v WHERE v.Id = @VehicleId AND v.TenantId = @TenantId)",
            new { dto.VehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        if (clearedOffline > 0)
        {
            var onlineAlertId = await InsertAlertAsync(connection, null, ingestDto, null, "online",
                "Vehicle has reconnected to the tracking server.", recordedAt, cancellationToken);
            await NotifyAlertAsync(connection, tenantId, ingestDto, onlineAlertId, "online",
                "Vehicle has reconnected to the tracking server.", recordedAt, cancellationToken);
        }

        var hasPowerCutAlarm = !string.IsNullOrWhiteSpace(dto.AlarmType)
            && PowerCutAlarmValues.Contains(dto.AlarmType.ToLowerInvariant());
        await guardianInlineIngest.EvaluateRestorationAsync(
            connection, tenantId, ingestDto.VehicleId,
            communicationRestored: clearedOffline > 0,
            hasPowerCutAlarm: hasPowerCutAlarm,
            occurredAtUtc: recordedAt,
            ct: cancellationToken);

        if (!ingestPlan.SkipMovementAlerts
            && GpsPositionIngestionRules.ShouldAttemptTripPersistence(vclDto.Speed, vclDto.Ignition, previousSpeed))
        {
            await tripPersistence.TryPersistRecentTripsAsync(connection, dto.VehicleId, cancellationToken);
        }

        var broadcastAddress = coordinatesMoved
            ? vclDto.Address
            : vclDto.Address ?? previous.Address;

        await broadcaster.BroadcastLocationUpdateAsync(
            dto.VehicleId,
            bookingId,
            vclDto.Latitude,
            vclDto.Longitude,
            vclDto.Speed,
            vclDto.Ignition,
            recordedAt,
            vclDto.Heading,
            vclDto.FuelLevel,
            vclDto.BatteryLevel,
            vclDto.GsmSignal,
            vclDto.TotalDistanceKm,
            broadcastAddress,
            vclDto.AlarmType,
            vclDto.Temperature,
            ingestPlan.IsGpsValid,
            ingestPlan.QualityCode,
            cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, "Position recorded.");
        }

    public async Task<ApiResponse<FuelAnalyticsDto>> GetFuelAnalyticsAsync(GetFuelAnalyticsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var sql = """
            SELECT f.VehicleId, v.Name AS VehicleName, f.Liters, f.TotalCost AS Cost, f.FuelDate
            FROM FuelLogs f
            INNER JOIN Vehicles v ON v.Id = f.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE f.TenantId = @TenantId AND f.IsDeleted = 0 AND f.FuelDate BETWEEN @FromDate AND @ToDate
            """;

        var parameters = new DynamicParameters();
        parameters.Add("TenantId", tenantId);
        parameters.Add("FromDate", fromDate);
        parameters.Add("ToDate", toDate);

        if (request.BranchId.HasValue)
        {
            sql += " AND v.BranchId = @BranchId";
            parameters.Add("BranchId", request.BranchId.Value);
        }

        if (request.DepartmentId.HasValue)
        {
            sql += " AND v.DepartmentId = @DepartmentId";
            parameters.Add("DepartmentId", request.DepartmentId.Value);
        }

        if (request.DriverId.HasValue)
        {
            sql += " AND f.DriverId = @DriverId";
            parameters.Add("DriverId", request.DriverId.Value);
        }

        var logs = (await connection.QueryAsync<(int VehicleId, string? VehicleName, decimal Liters, decimal Cost, DateTime FuelDate)>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))).ToList();

        var daily = logs
            .GroupBy(l => l.FuelDate.Date)
            .OrderBy(g => g.Key)
            .Select(g => new DailyFuelDto(g.Key, g.Sum(l => l.Liters), g.Sum(l => l.Cost)))
            .ToList();

        // Lightweight distance aggregate — do NOT call GetGpsTripsQuery(Unpaged)
        // (that path loads every trip and reverse-geocodes addresses; Overview hangs / Dio times out).
        var distanceSql = """
            SELECT t.VehicleId, SUM(ISNULL(t.DistanceKm, 0)) AS DistanceKm
            FROM GpsTrips t
            INNER JOIN Vehicles v ON v.Id = t.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE t.StartTime BETWEEN @FromDate AND @ToDate
            """;
        var distanceParams = new DynamicParameters();
        distanceParams.Add("TenantId", tenantId);
        distanceParams.Add("FromDate", fromDate);
        distanceParams.Add("ToDate", toDate);
        if (request.BranchId.HasValue)
        {
            distanceSql += " AND v.BranchId = @BranchId";
            distanceParams.Add("BranchId", request.BranchId.Value);
        }
        if (request.DepartmentId.HasValue)
        {
            distanceSql += " AND v.DepartmentId = @DepartmentId";
            distanceParams.Add("DepartmentId", request.DepartmentId.Value);
        }
        // GpsTrips has no DriverId column; driver-scoped distance is omitted (Overview never passes it).
        distanceSql += " GROUP BY t.VehicleId";

        var distanceByVehicle = (await connection.QueryAsync<(int VehicleId, decimal DistanceKm)>(
                new CommandDefinition(distanceSql, distanceParams, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.VehicleId, r => r.DistanceKm);

        var byVehicle = logs
            .GroupBy(l => l.VehicleId)
            .Select(g =>
            {
                var distance = distanceByVehicle.GetValueOrDefault(g.Key);
                var liters = g.Sum(l => l.Liters);
                var litersPer100Km = distance > 0 ? Math.Round(liters / distance * 100, 2) : (decimal?)null;
                return new VehicleFuelDto(g.Key, g.First().VehicleName, liters, g.Sum(l => l.Cost), distance > 0 ? distance : null, litersPer100Km);
            })
            .OrderByDescending(v => v.Liters)
            .ToList();

        var totalLiters = logs.Sum(l => l.Liters);
        var totalDistance = distanceByVehicle.Values.Sum();
        var fleetLitersPer100Km = totalDistance > 0 ? Math.Round(totalLiters / totalDistance * 100, 2) : (decimal?)null;

        var dto = new FuelAnalyticsDto(totalLiters, logs.Sum(l => l.Cost), fleetLitersPer100Km, daily, byVehicle);
        return ApiResponse<FuelAnalyticsDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<CostAnalyticsDto>> GetCostAnalyticsAsync(GetCostAnalyticsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var branchClause = request.BranchId.HasValue ? " AND v.BranchId = @BranchId" : "";
        var departmentClause = request.DepartmentId.HasValue ? " AND v.DepartmentId = @DepartmentId" : "";

        var fuelCost = await connection.ExecuteScalarAsync<decimal>(new CommandDefinition(
            $"""
            SELECT ISNULL(SUM(f.TotalCost), 0)
            FROM FuelLogs f
            INNER JOIN Vehicles v ON v.Id = f.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE f.TenantId = @TenantId AND f.IsDeleted = 0
              AND f.FuelDate >= @FromDate AND f.FuelDate < @ToDate {branchClause} {departmentClause}
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate, request.BranchId, request.DepartmentId },
            cancellationToken: cancellationToken));

        var maintenanceCost = await connection.ExecuteScalarAsync<decimal>(new CommandDefinition(
            $"""
            SELECT ISNULL(SUM(m.Cost + ISNULL(m.LaborCost,0) + ISNULL(m.PartsCost,0)), 0)
            FROM Maintenance m
            INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE m.IsDeleted = 0 AND m.MaintenanceDate >= @FromDate AND m.MaintenanceDate < @ToDate {branchClause} {departmentClause}
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate, request.BranchId, request.DepartmentId },
            cancellationToken: cancellationToken));

        // SQL aggregate — do not route through GetGpsTripsQuery (30-day MaxRange + reverse-geocode cost).
        var totalDistance = await connection.ExecuteScalarAsync<decimal>(new CommandDefinition(
            $"""
            SELECT ISNULL(SUM(t.DistanceKm), 0)
            FROM GpsTrips t
            INNER JOIN Vehicles v ON v.Id = t.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE t.StartTime >= @FromDate AND t.StartTime < @ToDate {branchClause} {departmentClause}
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate, request.BranchId, request.DepartmentId },
            cancellationToken: cancellationToken));

        var totalCost = fuelCost + maintenanceCost;
        var costPerKm = totalDistance > 0 ? Math.Round(totalCost / totalDistance, 2) : (decimal?)null;

        var dto = new CostAnalyticsDto(fuelCost, maintenanceCost, totalCost, Math.Round(totalDistance, 2), costPerKm, BasisNote);
        return ApiResponse<CostAnalyticsDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<List<DriverScoreDto>>> GetDriverScoreRankingAsync(GetDriverScoreRankingQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        var tripsResponse = await mediator.Send(
            new GetGpsTripsQuery(request.VehicleId, fromDate, toDate, request.BranchId, request.DepartmentId, null, Unpaged: true,
                PersistedOnly: true),
            cancellationToken);

        if (!tripsResponse.Success || tripsResponse.Data is null)
            return ApiResponse<List<DriverScoreDto>>.FailResponse(tripsResponse.Message ?? "Failed to load trips.");

        var trips = tripsResponse.Data.Items;
        if (trips.Count == 0)
            return ApiResponse<List<DriverScoreDto>>.SuccessResponse([]);

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var vehicleIds = trips.Select(t => t.VehicleId).Distinct().ToList();

        // AssignmentHistory windows overlapping the range for these vehicles — the join a trip (or
        // a Traccar stop/event, keyed by the same VehicleId+timestamp) is attributed to a driver through.
        var assignments = (await connection.QueryAsync<(int VehicleId, int? DriverId, DateTime StartAt, DateTime? EndAt)>(
            new CommandDefinition(
                """
                SELECT VehicleId, DriverId, StartAt, EndAt
                FROM AssignmentHistory
                WHERE TenantId = @TenantId AND IsDeleted = 0 AND DriverId IS NOT NULL
                  AND VehicleId IN @VehicleIds
                  AND StartAt <= @ToDate AND (EndAt IS NULL OR EndAt >= @FromDate)
                """,
                new { TenantId = tenantId, VehicleIds = vehicleIds, FromDate = fromDate, ToDate = toDate },
                cancellationToken: cancellationToken))).ToList();

        int? ResolveDriver(int vehicleId, DateTime at) =>
            assignments.FirstOrDefault(a => a.VehicleId == vehicleId && a.StartAt <= at && (a.EndAt == null || a.EndAt >= at)).DriverId;

        var attributedTrips = trips
            .Select(t => (Trip: t, DriverId: ResolveDriver(t.VehicleId, t.StartTime)))
            .Where(x => x.DriverId.HasValue)
            .ToList();

        if (attributedTrips.Count == 0)
            return ApiResponse<List<DriverScoreDto>>.SuccessResponse([]);

        var driverNames = (await connection.QueryAsync<(int Id, string FullName)>(new CommandDefinition(
            "SELECT Id, FullName FROM Drivers WHERE TenantId = @TenantId AND IsDeleted = 0",
            new { TenantId = tenantId },
            cancellationToken: cancellationToken))).ToDictionary(d => d.Id, d => d.FullName);

        var vehicleTypes = (await connection.QueryAsync<(int Id, string? VehicleType)>(new CommandDefinition(
            """
            SELECT Id, NULLIF(LTRIM(RTRIM(VehicleType)), '') AS VehicleType
            FROM Vehicles
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN @VehicleIds
            """,
            new { TenantId = tenantId, VehicleIds = vehicleIds },
            cancellationToken: cancellationToken))).ToDictionary(v => v.Id, v => v.VehicleType);

        var overspeedByDriver = (await connection.QueryAsync<(int DriverId, int Count)>(new CommandDefinition(
            """
            SELECT e.DriverId, COUNT(*) AS Count
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
            WHERE e.EventType IN ('overspeed', 'speed_exceeded') AND e.IsDeleted = 0
              AND e.DriverId IS NOT NULL AND e.Timestamp BETWEEN @FromDate AND @ToDate
            GROUP BY e.DriverId
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
            cancellationToken: cancellationToken))).ToDictionary(r => r.DriverId, r => r.Count);

        // Prefer locally persisted harsh events (Traccar sync → GpsAlertEvents) over live Traccar fan-out.
        var localHarshByDriver = (await connection.QueryAsync<(int DriverId, int Count)>(new CommandDefinition(
            """
            SELECT e.DriverId, COUNT(*) AS Count
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
            WHERE e.EventType IN ('harsh_braking', 'harsh_acceleration') AND e.IsDeleted = 0
              AND e.DriverId IS NOT NULL AND e.Timestamp BETWEEN @FromDate AND @ToDate
            GROUP BY e.DriverId
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
            cancellationToken: cancellationToken))).ToDictionary(r => r.DriverId, r => r.Count);

        var fuelByDriver = (await connection.QueryAsync<(int DriverId, decimal Liters)>(new CommandDefinition(
            """
            SELECT DriverId, SUM(Liters) AS Liters
            FROM FuelLogs
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND DriverId IS NOT NULL
              AND FuelDate BETWEEN @FromDate AND @ToDate
            GROUP BY DriverId
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate },
            cancellationToken: cancellationToken))).ToDictionary(r => r.DriverId, r => r.Liters);

        var idleMinutesByDriver = new Dictionary<int, int>();
        var liveHarshByDriver = new Dictionary<int, int>();
        var traccarGap = false;

        var opts = traccarOptions.Value;
        // KPI / list path skips live Traccar fan-out: Overall = Safety+Fuel+On-time from SQL only.
        // Idle (SecondaryBehaviorScore) and live harsh fallback require IncludeTraccarEnrichment.
        if (request.IncludeTraccarEnrichment && opts.IsConfigured && opts.Enabled)
        {
            var deviceMap = await traccarFleetFetcher.ResolveVehicleToDeviceMapAsync(tenantId, vehicleIds, cancellationToken);
            traccarGap = await traccarFleetFetcher.HasNonTraccarVehicleAsync(tenantId, vehicleIds, cancellationToken);

            if (deviceMap.Count > 0)
            {
                var deviceToVehicle = deviceMap.ToDictionary(kv => kv.Value, kv => kv.Key);
                var stopsTasks = deviceMap.Values.Select(id => traccar.GetStopsAsync(id, fromDate, toDate, cancellationToken));
                var allStops = (await Task.WhenAll(stopsTasks)).SelectMany(s => s).ToList();

                foreach (var stop in allStops)
                {
                    if (!deviceToVehicle.TryGetValue(stop.DeviceId, out var vehicleId)) continue;
                    var driverId = ResolveDriver(vehicleId, stop.StartTime);
                    if (!driverId.HasValue) continue;

                    var minutes = stop.Duration >= 100_000 ? stop.Duration / 60_000 : Math.Max(1, stop.Duration / 60);
                    idleMinutesByDriver[driverId.Value] = idleMinutesByDriver.GetValueOrDefault(driverId.Value) + minutes;
                }

                // Live harsh fallback only when local sync has no harsh rows yet for this range.
                if (localHarshByDriver.Count == 0)
                {
                    var eventsTasks = deviceMap.Values
                        .Select(id => traccar.GetEventsAsync(id, fromDate, toDate, ct: cancellationToken));
                    var allEvents = (await Task.WhenAll(eventsTasks)).SelectMany(e => e).ToList();

                    foreach (var evt in allEvents)
                    {
                        if (!IsHarshEvent(evt.Type) && !TraccarHarshEventMapper.LooksLikeHarsh(evt.Attributes?.Alarm))
                            continue;
                        if (!deviceToVehicle.TryGetValue(evt.DeviceId, out var vehicleId)) continue;
                        var driverId = ResolveDriver(vehicleId, evt.EventTime);
                        if (!driverId.HasValue) continue;

                        liveHarshByDriver[driverId.Value] = liveHarshByDriver.GetValueOrDefault(driverId.Value) + 1;
                    }
                }
            }
        }
        else if (opts.IsConfigured && opts.Enabled)
        {
            // SQL path: cheap device-gap flag only (no per-device stops/events).
            traccarGap = await traccarFleetFetcher.HasNonTraccarVehicleAsync(tenantId, vehicleIds, cancellationToken);
        }
        else
        {
            traccarGap = true;
        }

        var harshCountByDriver = new Dictionary<int, int>(localHarshByDriver);
        foreach (var (driverId, count) in liveHarshByDriver)
        {
            if (!harshCountByDriver.ContainsKey(driverId))
                harshCountByDriver[driverId] = count;
        }

        var results = new List<DriverScoreDto>();
        var primaryCategoryByDriver = new Dictionary<int, string?>();
        var kmPerLiterCandidates = new List<(int DriverId, string Category, decimal KmPerLiter)>();

        foreach (var group in attributedTrips.GroupBy(x => x.DriverId!.Value))
        {
            var driverId = group.Key;
            var driverTrips = group.Select(x => x.Trip).ToList();
            var distanceKm = (decimal)driverTrips.Sum(t => t.DistanceKm);
            var nightTrips = driverTrips.Count(t => t.StartTime.Hour >= NightStartHour || t.StartTime.Hour < NightEndHour);
            var nightPercent = driverTrips.Count > 0 ? Math.Round(nightTrips * 100m / driverTrips.Count, 1) : 0;
            var idleMinutes = idleMinutesByDriver.GetValueOrDefault(driverId);
            var drivingMinutes = driverTrips.Sum(t => t.DurationMinutes);
            var idlePercent = (drivingMinutes + idleMinutes) > 0
                ? Math.Round(idleMinutes * 100m / (drivingMinutes + idleMinutes), 1)
                : 0;

            var factors = new DriverScoreFactorsDto(
                driverTrips.Count,
                Math.Round(distanceKm, 2),
                overspeedByDriver.GetValueOrDefault(driverId),
                idleMinutes,
                harshCountByDriver.GetValueOrDefault(driverId),
                nightPercent,
                fuelByDriver.TryGetValue(driverId, out var liters) ? liters : null);

            var behavior = DriverScoreCalculator.ComputeBehaviorScore(factors, idlePercent);

            var categoryCounts = driverTrips
                .Select(t => vehicleTypes.GetValueOrDefault(t.VehicleId))
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .GroupBy(c => c!, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Category: g.Key, Count: g.Count()))
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Category)
                .ToList();
            var primaryCategory = categoryCounts.FirstOrDefault().Category;
            primaryCategoryByDriver[driverId] = primaryCategory;

            if (!string.IsNullOrWhiteSpace(primaryCategory)
                && factors.FuelLiters is > 0
                && factors.DistanceKm > 0)
            {
                kmPerLiterCandidates.Add((driverId, primaryCategory!, factors.DistanceKm / factors.FuelLiters.Value));
            }

            // Score placeholder — EnrichAndRank replaces with weighted Overall.
            results.Add(new DriverScoreDto(
                driverId,
                driverNames.GetValueOrDefault(driverId, $"Driver #{driverId}"),
                behavior,
                DriverScoreCalculator.RatingFor(behavior),
                factors,
                traccarGap,
                SecondaryBehaviorScore: behavior));
        }

        var peerMedianByCategory = kmPerLiterCandidates
            .GroupBy(x => x.Category, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= 2)
            .ToDictionary(
                g => g.Key,
                g => DriverScoreCalculator.Median(g.Select(x => x.KmPerLiter).ToList())!.Value,
                StringComparer.OrdinalIgnoreCase);

        var weights = await driverPerformanceScoring.GetOrCreateWeightsAsync(tenantId, cancellationToken);
        var ordered = results.OrderByDescending(r => r.SecondaryBehaviorScore).ToList();
        var onTimeByDriver = await driverPerformanceScoring.GetOnTimeCountsAsync(
            tenantId,
            ordered.Select(r => r.DriverId).ToList(),
            fromDate,
            toDate,
            cancellationToken);
        var enriched = DriverPerformanceEnricher.EnrichAndRank(
            ordered,
            onTimeByDriver,
            weights,
            primaryCategoryByDriver,
            peerMedianByCategory);

        await driverPerformanceScoring.RecordScoreHistoryAsync(
            tenantId, enriched, fromDate, toDate, cancellationToken);

        return ApiResponse<List<DriverScoreDto>>.SuccessResponse(enriched);
        }

    public async Task<ApiResponse<IdleAnalyticsDto>> GetIdleAnalyticsAsync(GetIdleAnalyticsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        var tripsResponse = await mediator.Send(
            new GetGpsTripsQuery(null, fromDate, toDate, request.BranchId, request.DepartmentId, request.DriverId, Unpaged: true),
            cancellationToken);

        if (!tripsResponse.Success || tripsResponse.Data is null)
            return ApiResponse<IdleAnalyticsDto>.FailResponse(tripsResponse.Message ?? "Failed to load trips.");

        var trips = tripsResponse.Data.Items;
        var vehicleNames = trips.GroupBy(t => t.VehicleId).ToDictionary(g => g.Key, g => g.First().VehicleName);

        var opts = traccarOptions.Value;
        if (!opts.IsConfigured || !opts.Enabled || trips.Count == 0)
        {
            return ApiResponse<IdleAnalyticsDto>.SuccessResponse(new IdleAnalyticsDto(0, 0, [], trips.Count > 0));
        }

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var vehicleIds = trips.Select(t => t.VehicleId).Distinct().ToList();

        var deviceMap = await traccarFleetFetcher.ResolveVehicleToDeviceMapAsync(tenantId, vehicleIds, cancellationToken);
        var isPartial = await traccarFleetFetcher.HasNonTraccarVehicleAsync(tenantId, vehicleIds, cancellationToken);

        if (deviceMap.Count == 0)
        {
            return ApiResponse<IdleAnalyticsDto>.SuccessResponse(new IdleAnalyticsDto(0, 0, [], true));
        }

        var deviceToVehicle = deviceMap.ToDictionary(kv => kv.Value, kv => kv.Key);
        var stopsTasks = deviceMap.Values.Select(id => traccar.GetStopsAsync(id, fromDate, toDate, cancellationToken));
        var allStops = (await Task.WhenAll(stopsTasks)).SelectMany(s => s).ToList();

        var perVehicleMinutes = new Dictionary<int, int>();
        var longest = 0;
        foreach (var stop in allStops)
        {
            var minutes = stop.Duration >= 100_000 ? stop.Duration / 60_000 : Math.Max(1, stop.Duration / 60);
            longest = Math.Max(longest, minutes);
            if (deviceToVehicle.TryGetValue(stop.DeviceId, out var vehicleId))
            {
                perVehicleMinutes[vehicleId] = perVehicleMinutes.GetValueOrDefault(vehicleId) + minutes;
            }
        }

        var topIdle = perVehicleMinutes
            .OrderByDescending(kv => kv.Value)
            .Take(10)
            .Select(kv => new VehicleIdleDto(kv.Key, vehicleNames.GetValueOrDefault(kv.Key), kv.Value))
            .ToList();

        var dto = new IdleAnalyticsDto(perVehicleMinutes.Values.Sum(), longest, topIdle, isPartial);
        return ApiResponse<IdleAnalyticsDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<StopAnalyticsDto>> GetStopAnalyticsAsync(GetStopAnalyticsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        var tripsResponse = await mediator.Send(
            new GetGpsTripsQuery(null, fromDate, toDate, request.BranchId, request.DepartmentId, request.DriverId, Unpaged: true),
            cancellationToken);

        if (!tripsResponse.Success || tripsResponse.Data is null)
            return ApiResponse<StopAnalyticsDto>.FailResponse(tripsResponse.Message ?? "Failed to load trips.");

        var trips = tripsResponse.Data.Items;
        var opts = traccarOptions.Value;
        if (!opts.IsConfigured || !opts.Enabled || trips.Count == 0)
        {
            return ApiResponse<StopAnalyticsDto>.SuccessResponse(new StopAnalyticsDto(0, 0, 0, trips.Count > 0));
        }

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var vehicleIds = trips.Select(t => t.VehicleId).Distinct().ToList();

        var deviceMap = await traccarFleetFetcher.ResolveVehicleToDeviceMapAsync(tenantId, vehicleIds, cancellationToken);
        var isPartial = await traccarFleetFetcher.HasNonTraccarVehicleAsync(tenantId, vehicleIds, cancellationToken);

        if (deviceMap.Count == 0)
        {
            return ApiResponse<StopAnalyticsDto>.SuccessResponse(new StopAnalyticsDto(0, 0, 0, true));
        }

        var stopsTasks = deviceMap.Values.Select(id => traccar.GetStopsAsync(id, fromDate, toDate, cancellationToken));
        var allStops = (await Task.WhenAll(stopsTasks)).SelectMany(s => s).ToList();

        if (allStops.Count == 0)
        {
            return ApiResponse<StopAnalyticsDto>.SuccessResponse(new StopAnalyticsDto(0, 0, 0, isPartial));
        }

        var durations = allStops
            .Select(s => s.Duration >= 100_000 ? s.Duration / 60_000 : Math.Max(1, s.Duration / 60))
            .ToList();

        var dto = new StopAnalyticsDto(
            allStops.Count,
            Math.Round((decimal)durations.Average(), 1),
            durations.Max(),
            isPartial);

        return ApiResponse<StopAnalyticsDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<AnalyticsOverviewDto>> GetAnalyticsOverviewAsync(GetAnalyticsOverviewQuery request, CancellationToken cancellationToken = default)
    {
        var todayStart = await TenantTodayStartUtcAsync(tenantContext.GetRequiredTenantId(), cancellationToken);
        var now = DateTime.UtcNow;

        var fleetStatusTask = mediator.Send(new GetGpsFleetStatusLocalQuery(), cancellationToken);
        var rangeSummaryTask = mediator.Send(
            new GetFleetTripSummaryQuery(request.FromDate, request.ToDate, request.BranchId, request.DepartmentId, request.DriverId),
            cancellationToken);
        var todaySummaryTask = mediator.Send(
            new GetFleetTripSummaryQuery(todayStart, now, request.BranchId, request.DepartmentId, request.DriverId),
            cancellationToken);
        var geofenceStatsTask = mediator.Send(new GetGeofenceStatsQuery(), cancellationToken);
        var overspeedTodayTask = CountOverspeedTodayAsync(cancellationToken);

        await Task.WhenAll(fleetStatusTask, rangeSummaryTask, todaySummaryTask, geofenceStatsTask, overspeedTodayTask);

        var fleetStatus = await fleetStatusTask;
        var rangeSummary = await rangeSummaryTask;

        if (!fleetStatus.Success || fleetStatus.Data is null)
            return ApiResponse<AnalyticsOverviewDto>.FailResponse(fleetStatus.Message ?? "Failed to load fleet status.");

        if (!rangeSummary.Success || rangeSummary.Data is null)
            return ApiResponse<AnalyticsOverviewDto>.FailResponse(rangeSummary.Message ?? "Failed to load trip summary.");

        var status = fleetStatus.Data;
        var range = rangeSummary.Data;

        var todaySummary = await todaySummaryTask;
        var geofenceStats = await geofenceStatsTask;
        var overspeedToday = await overspeedTodayTask;

        var tripsToday = todaySummary is { Success: true, Data: not null } ? todaySummary.Data.TripCount : 0;
        var stopsToday = todaySummary is { Success: true, Data: not null } ? todaySummary.Data.StopCount : 0;
        var geofenceEntriesToday = geofenceStats is { Success: true, Data: not null } ? geofenceStats.Data.TodayEntries : 0;

        var utilizationPercent = status.TotalVehicles > 0
            ? Math.Round((status.Moving + status.Idle) * 100m / status.TotalVehicles, 1)
            : (decimal?)null;

        var dto = new AnalyticsOverviewDto(
            status.TotalVehicles, status.Online, status.Offline, status.Moving, status.Idle, status.Parked,
            (decimal)range.DistanceKm, range.DrivingMinutes, range.IdleMinutes, range.AvgSpeedKmh, range.MaxSpeedKmh,
            range.FuelLiters, range.EngineHours,
            tripsToday, stopsToday, geofenceEntriesToday, overspeedToday,
            utilizationPercent);

        return ApiResponse<AnalyticsOverviewDto>.SuccessResponse(dto);
        }

    public async Task<ApiResponse<ComparativeAnalyticsDto>> GetComparativeAnalyticsAsync(
        GetComparativeAnalyticsQuery request,
        CancellationToken cancellationToken = default)
    {
        if (request.ToDateA < request.FromDateA)
            return ApiResponse<ComparativeAnalyticsDto>.FailResponse("'toA' must be on or after 'fromA'.");

        if (request.FromDateB.HasValue && request.ToDateB.HasValue && request.ToDateB < request.FromDateB)
            return ApiResponse<ComparativeAnalyticsDto>.FailResponse("'toB' must be on or after 'fromB'.");

        // Allow full calendar months (and a bit more) without the trip-list 30-day cap.
        var maxRange = TimeSpan.FromDays(400);
        if (request.ToDateA - request.FromDateA > maxRange)
            return ApiResponse<ComparativeAnalyticsDto>.FailResponse("Period A cannot exceed 400 days.");
        if (request.FromDateB.HasValue && request.ToDateB.HasValue && request.ToDateB.Value - request.FromDateB.Value > maxRange)
            return ApiResponse<ComparativeAnalyticsDto>.FailResponse("Period B cannot exceed 400 days.");

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var periodA = await LoadComparativePeriodAsync(
            connection, tenantId, "This period", request.FromDateA, request.ToDateA,
            request.BranchId, request.DepartmentId, cancellationToken);

        ComparativePeriodDto? periodB = null;
        if (request.FromDateB.HasValue && request.ToDateB.HasValue)
        {
            periodB = await LoadComparativePeriodAsync(
                connection, tenantId, "Prior period", request.FromDateB.Value, request.ToDateB.Value,
                request.BranchId, request.DepartmentId, cancellationToken);
        }

        return ApiResponse<ComparativeAnalyticsDto>.SuccessResponse(new ComparativeAnalyticsDto(periodA, periodB));
    }

    private async Task<ComparativePeriodDto> LoadComparativePeriodAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        string label,
        DateTime fromDate,
        DateTime toDate,
        int? branchId,
        int? departmentId,
        CancellationToken cancellationToken)
    {
        var branchClause = branchId.HasValue ? " AND v.BranchId = @BranchId" : "";
        var departmentClause = departmentId.HasValue ? " AND v.DepartmentId = @DepartmentId" : "";
        var args = new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate, BranchId = branchId, DepartmentId = departmentId };

        var tripStats = await connection.QuerySingleAsync<(int TripCount, decimal DistanceKm, decimal AvgSpeedKmh)>(new CommandDefinition(
            $"""
            SELECT
                COUNT(1) AS TripCount,
                ISNULL(SUM(t.DistanceKm), 0) AS DistanceKm,
                ISNULL(AVG(CASE WHEN t.AvgSpeedKmh > 0 THEN t.AvgSpeedKmh END), 0) AS AvgSpeedKmh
            FROM GpsTrips t
            INNER JOIN Vehicles v ON v.Id = t.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE t.StartTime >= @FromDate AND t.StartTime <= @ToDate {branchClause} {departmentClause}
            """,
            args, cancellationToken: cancellationToken));

        var overspeedCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(1)
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE e.IsDeleted = 0
              AND e.EventType IN ('overspeed', 'speed_exceeded')
              AND e.Timestamp >= @FromDate AND e.Timestamp <= @ToDate
              {branchClause} {departmentClause}
            """,
            args, cancellationToken: cancellationToken));

        return new ComparativePeriodDto(
            label,
            Math.Round(tripStats.DistanceKm, 1),
            tripStats.TripCount,
            Math.Round(tripStats.AvgSpeedKmh, 1),
            overspeedCount);
    }

    public async Task<ApiResponse<List<VehicleRankingDto>>> GetVehicleRankingAsync(GetVehicleRankingQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        var tripsResponse = await mediator.Send(
            new GetGpsTripsQuery(null, fromDate, toDate, request.BranchId, request.DepartmentId, null, Unpaged: true),
            cancellationToken);

        if (!tripsResponse.Success || tripsResponse.Data is null)
            return ApiResponse<List<VehicleRankingDto>>.FailResponse(tripsResponse.Message ?? "Failed to load trips.");

        var trips = tripsResponse.Data.Items;

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();
        var branchClause = request.BranchId.HasValue ? " AND v.BranchId = @BranchId" : "";
        var departmentClause = request.DepartmentId.HasValue ? " AND v.DepartmentId = @DepartmentId" : "";

        var costs = (await connection.QueryAsync<(int VehicleId, decimal FuelCost, decimal MaintenanceCost)>(new CommandDefinition(
            $"""
            SELECT v.Id AS VehicleId,
                ISNULL((SELECT SUM(f.TotalCost) FROM FuelLogs f WHERE f.VehicleId = v.Id AND f.TenantId = @TenantId AND f.IsDeleted = 0
                    AND f.FuelDate >= @FromDate AND f.FuelDate < @ToDate), 0) AS FuelCost,
                ISNULL((SELECT SUM(m.Cost + ISNULL(m.LaborCost,0) + ISNULL(m.PartsCost,0)) FROM Maintenance m
                    WHERE m.VehicleId = v.Id AND m.TenantId = @TenantId AND m.IsDeleted = 0 AND m.MaintenanceDate >= @FromDate AND m.MaintenanceDate < @ToDate), 0) AS MaintenanceCost
            FROM Vehicles v
            WHERE v.IsDeleted = 0 AND v.TenantId = @TenantId {branchClause} {departmentClause}
            """,
            new { TenantId = tenantId, FromDate = fromDate, ToDate = toDate, request.BranchId, request.DepartmentId },
            cancellationToken: cancellationToken))).ToDictionary(c => c.VehicleId);

        var ranking = trips
            .GroupBy(t => new { t.VehicleId, t.VehicleName })
            .Select(g =>
            {
                var distance = (decimal)g.Sum(t => t.DistanceKm);
                var costEntry = costs.GetValueOrDefault(g.Key.VehicleId);
                var totalCost = costEntry.FuelCost + costEntry.MaintenanceCost;
                return new VehicleRankingDto(
                    g.Key.VehicleId,
                    g.Key.VehicleName ?? $"Vehicle #{g.Key.VehicleId}",
                    Math.Round(distance, 2),
                    g.Count(),
                    Math.Round(g.Average(t => t.AvgSpeedKmh), 1),
                    costEntry.FuelCost,
                    costEntry.MaintenanceCost,
                    distance > 0 ? Math.Round(totalCost / distance, 2) : null);
            })
            .OrderByDescending(v => v.DistanceKm)
            .ToList();

        return ApiResponse<List<VehicleRankingDto>>.SuccessResponse(ranking);
        }

    public async Task<ApiResponse<PagedResult<PositionDto>>> GetLivePositionsAsync(GetLivePositionsQuery request, CancellationToken cancellationToken = default)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 500 : Math.Min(request.PageSize, MaxPageSize);

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        const string whereClause = """
              FROM VehicleCurrentLocation vcl
              INNER JOIN Vehicles v ON v.Id = vcl.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
              OUTER APPLY (
                  -- AssignmentHistory is the current ownership source. VehicleCurrentLocation is
                  -- telemetry and can retain the driver from the previous position report.
                  SELECT TOP 1 a.DriverId
                  FROM AssignmentHistory a
                  WHERE a.VehicleId = vcl.VehicleId AND a.IsDeleted = 0
                    AND a.Status IN (N'Active', N'Scheduled') AND a.DriverId IS NOT NULL
                  ORDER BY CASE WHEN a.Status = N'Active' THEN 0 ELSE 1 END, a.StartAt DESC
              ) assignDrv
              LEFT JOIN Drivers dr ON dr.Id = COALESCE(assignDrv.DriverId, vcl.DriverId) AND dr.IsDeleted = 0
              WHERE vcl.Latitude IS NOT NULL
                AND vcl.Longitude IS NOT NULL
                AND NOT (vcl.Latitude = 0 AND vcl.Longitude = 0)
            """;

        var totalCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(*) {whereClause}",
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));

        var rows = await connection.QueryAsync<LivePositionRow>(new CommandDefinition(
            $"""
              SELECT CAST(vcl.VehicleId AS BIGINT) AS Id,
                     vcl.VehicleId,
                     COALESCE(assignDrv.DriverId, vcl.DriverId) AS DriverId,
                     vcl.BookingId,
                     vcl.GpsDeviceId,
                     vcl.Latitude,
                     vcl.Longitude,
                     ISNULL(vcl.Speed, 0) AS Speed,
                     vcl.Heading,
                     CAST(NULL AS FLOAT) AS Altitude,
                     vcl.Ignition,
                     vcl.LastUpdate AS Timestamp,
                     vcl.FuelLevel,
                     vcl.BatteryLevel,
                     vcl.GsmSignal,
                     vcl.TotalDistanceKm,
                     vcl.Address,
                     vcl.AlarmType,
                     dr.Phone AS DriverPhone,
                     vcl.Temperature,
                     ISNULL(vcl.IsGpsValid, CAST(1 AS BIT)) AS IsGpsValid,
                     vcl.GpsQualityCode
              {whereClause}
              ORDER BY vcl.VehicleId
              OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            new { TenantId = tenantId, Offset = (page - 1) * pageSize, PageSize = pageSize },
            cancellationToken: cancellationToken));

        var items = rows
            .Select(GpsPositionHistoryMapper.ToPositionDto)
            .ToList();

        items = await EnrichLiveAddressesAsync(connection, items, cancellationToken);

        return ApiResponse<PagedResult<PositionDto>>.SuccessResponse(new PagedResult<PositionDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        });
        }

    public async Task<ApiResponse<List<PositionDto>>> GetPositionHistoryAsync(GetPositionHistoryQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-1);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        if (fromDate.Kind == DateTimeKind.Unspecified)
            fromDate = DateTime.SpecifyKind(fromDate, DateTimeKind.Utc);
        if (toDate.Kind == DateTimeKind.Unspecified)
            toDate = DateTime.SpecifyKind(toDate, DateTimeKind.Utc);

        if (fromDate > toDate)
        {
            return ApiResponse<List<PositionDto>>.FailResponse("'from' must be before 'to'.");
        }

        if (toDate - fromDate > TripVehicleQueryValidation.MaxHistoryRange)
        {
            return ApiResponse<List<PositionDto>>.FailResponse("Date range cannot exceed 366 days.");
        }

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        var vehicleOwned = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            @"SELECT CASE WHEN EXISTS(
                  SELECT 1 FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
              ) THEN 1 ELSE 0 END",
            new { request.VehicleId, TenantId = tenantId },
            cancellationToken: cancellationToken));
        if (!vehicleOwned)
            return ApiResponse<List<PositionDto>>.FailResponse("Vehicle not found.");

        var toExclusive = toDate.AddTicks(1);
        var localRows = await connection.QueryAsync<GpsPositionHistoryRow>(new CommandDefinition(
            @"SELECT p.Id, p.VehicleId, p.DriverId, p.BookingId, p.GpsDeviceId, p.Latitude, p.Longitude, p.Speed,
                     p.Heading, p.Altitude, p.Ignition, p.RecordedAt AS Timestamp, p.Address
              FROM GpsPositions p
              INNER JOIN Vehicles v ON v.Id = p.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
              WHERE p.VehicleId = @VehicleId
                AND p.RecordedAt >= @FromDate
                AND p.RecordedAt < @ToExclusive
              ORDER BY p.RecordedAt ASC",
            new { request.VehicleId, FromDate = fromDate, ToExclusive = toExclusive, TenantId = tenantId },
            cancellationToken: cancellationToken));

        var local = localRows.Select(GpsPositionHistoryMapper.ToPositionDto).ToList();

        // Prefer Traccar when the device is linked — local GpsPositions is only as complete as
        // our ingest window and often under-reports weekly mileage vs Traccar's full archive.
        if (traccarOptions.Value.Enabled)
        {
            var link = await connection.QuerySingleOrDefaultAsync<(int? GpsDeviceId, int? TraccarDeviceId)>(
                new CommandDefinition(
                    $"""
                    SELECT TOP 1 d.Id AS GpsDeviceId, d.TraccarDeviceId
                    FROM GpsDevices d
                    LEFT JOIN Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
                    WHERE d.VehicleId = @VehicleId AND d.IsDeleted = 0 AND d.TraccarDeviceId IS NOT NULL
                      {TrackerTenantSql.DeviceScopeFilter}
                    ORDER BY d.Id DESC
                    """,
                    new { request.VehicleId, TenantId = tenantId },
                    cancellationToken: cancellationToken));

            if (link.TraccarDeviceId is int traccarDeviceId)
            {
                var route = await traccar.GetRouteAsync(traccarDeviceId, fromDate, toDate, cancellationToken);
                if (route.Count < SparseRemoteThreshold)
                {
                    var remotePositions = await traccar.GetPositionsByDeviceAsync(
                        traccarDeviceId, fromDate, toDate, cancellationToken);
                    if (remotePositions.Count > route.Count)
                        route = remotePositions;
                }

                if (route.Count > 0)
                {
                    var remote = route
                        .Select(p => GpsPositionHistoryMapper.FromTraccar(p, request.VehicleId, link.GpsDeviceId))
                        .OrderBy(p => p.Timestamp)
                        .ToList();

                    return ApiResponse<List<PositionDto>>.SuccessResponse(
                        GpsPositionHistoryMapper.DownsampleForPlayback(remote));
                }
            }
        }

        return ApiResponse<List<PositionDto>>.SuccessResponse(
            GpsPositionHistoryMapper.DownsampleForPlayback(local));
        }

    public async Task<ApiResponse<PagedResult<GpsTripDto>>> GetGpsTripsAsync(GetGpsTripsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        if (fromDate > toDate)
        {
            return ApiResponse<PagedResult<GpsTripDto>>.FailResponse("'from' must be before 'to'.");
        }

        if (toDate - fromDate > TripVehicleQueryValidation.MaxRange)
        {
            return ApiResponse<PagedResult<GpsTripDto>>.FailResponse("Date range cannot exceed 30 days.");
        }

        using var connection = dbFactory.CreateConnection();
        var tenantId = tenantContext.GetRequiredTenantId();

        List<GpsTripDto> allTrips;
        if (request.VehicleId.HasValue)
        {
            var single = await HandleSingleVehicleAsync(connection, tenantId, request.VehicleId.Value, fromDate, toDate, cancellationToken, request.PersistedOnly);
            if (!single.Success || single.Data is null)
            {
                return ApiResponse<PagedResult<GpsTripDto>>.FailResponse(single.Message ?? "Failed to load trips.");
            }

            allTrips = single.Data;
        }
        else
        {
            var fleet = await HandleFleetWideAsync(connection, tenantId, request, fromDate, toDate, cancellationToken);
            if (!fleet.Success || fleet.Data is null)
            {
                return ApiResponse<PagedResult<GpsTripDto>>.FailResponse(fleet.Message ?? "Failed to load trips.");
            }

            allTrips = fleet.Data;
        }

        allTrips = ApplyFilters(allTrips, request);
        allTrips = ApplySort(allTrips, request.SortBy, request.SortDir);
        if (!request.PersistedOnly)
        {
            allTrips = await EnrichTripEndpointsFromPositionsAsync(allTrips, cancellationToken);
            allTrips = await EnrichTripAddressesAsync(allTrips, cancellationToken);
        }
        return ApiResponse<PagedResult<GpsTripDto>>.SuccessResponse(ToPage(allTrips, request));
        }

    public async Task<ApiResponse<HistoryReplayBundleDto>> GetHistoryReplayAsync(GetHistoryReplayQuery request, CancellationToken cancellationToken = default)
    {
        // Default 1 day (was 7) — unbounded week-long replays spiked to ~34s under VM memory pressure.
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-1);
        var toDate = request.ToDate ?? DateTime.UtcNow;
        fromDate = GpsUtcDateTime.AsUtc(fromDate);
        toDate = GpsUtcDateTime.AsUtc(toDate);

        var validation = TripVehicleQueryValidation.ValidateHistoryRequest<HistoryReplayBundleDto>(
            request.VehicleId, fromDate, toDate, request.DeviceId);
        if (validation is not null) return validation;

        // Stats run over the elapsed window: a range ending tonight must not count the
        // hours that have not happened yet as non-moving time.
        var effectiveTo = GpsUtcDateTime.ClampToNow(toDate, DateTime.UtcNow);
        if (effectiveTo <= fromDate)
            return ApiResponse<HistoryReplayBundleDto>.FailResponse("No tracking points in this period.");

        VehicleTripSource? source;
        if (request.VehicleId.HasValue)
        {
            source = await tripVehicleQuery.ResolveVehicleAsync(request.VehicleId.Value, cancellationToken);
        }
        else
        {
            source = await tripVehicleQuery.ResolveVehicleByTraccarDeviceIdAsync(request.DeviceId!.Value, cancellationToken);
        }

        if (source is null)
            return ApiResponse<HistoryReplayBundleDto>.FailResponse(
                request.DeviceId.HasValue ? "GPS device not found." : "Vehicle not found.");

        var vehicleId = source.VehicleId;

        var vehicleContext = await tripVehicleQuery.BuildContextAsync(vehicleId, cancellationToken);
        if (vehicleContext is null)
            return ApiResponse<HistoryReplayBundleDto>.FailResponse("Vehicle context unavailable.");
        var tenantId = tenantContext.GetRequiredTenantId();
        var routeMaxPoints = request.RouteMaxPoints;
        var playbackMaxPoints = request.PlaybackMaxPoints;
        var includeRaw = request.IncludeRaw;

        // The timeline's days are the vehicle's local days, so the zone is part of what is cached.
        var timeZoneId = await timeZoneResolver.GetVehicleTimeZoneIdAsync(vehicleId, tenantId, cancellationToken);
        var timeZone = TenantTimeZoneHelper.Resolve(timeZoneId, timeZoneResolver.DefaultTimeZoneId);

        // "Last 7 days" ends at the app's clock, so the exact instant differs on every tap and the
        // cache never hit, not even on a retry. Keyed to the minute, a retry reuses the bundle.
        static DateTime ToCacheMinute(DateTime d) =>
            new(d.Ticks - d.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
        var cacheKey = $"gps:history-replay:{tenantId}:{vehicleId}:{ToCacheMinute(fromDate):O}:{ToCacheMinute(toDate):O}:{routeMaxPoints?.ToString() ?? "default"}:{playbackMaxPoints?.ToString() ?? "default"}:{includeRaw}:{timeZoneId}";

        var response = await cache.GetOrCreateAsync(
            cacheKey,
            ReplayCacheTtl,
            async ct => await BuildReplayResponseAsync(
                source,
                vehicleContext!,
                vehicleId,
                fromDate,
                effectiveTo,
                routeMaxPoints,
                playbackMaxPoints,
                includeRaw,
                timeZone,
                ct),
            cancellationToken);

        // New object: never mutate the cached response.
        return response.Success && response.Data is { } data
            ? ApiResponse<HistoryReplayBundleDto>.SuccessResponse(
                data with { TimeZoneId = timeZoneId },
                response.Message)
            : response;
        }

    public async Task<ApiResponse<HistoryExportFileDto>> GetHistoryExportAsync(GetHistoryExportQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-1);
        var toDate = request.ToDate ?? DateTime.UtcNow;
        fromDate = GpsUtcDateTime.AsUtc(fromDate);
        toDate = GpsUtcDateTime.AsUtc(toDate);

        if (fromDate > toDate)
            return ApiResponse<HistoryExportFileDto>.FailResponse("'from' must be before 'to'.");
        if (toDate - fromDate > TripVehicleQueryValidation.MaxHistoryRange)
            return ApiResponse<HistoryExportFileDto>.FailResponse("Date range cannot exceed 366 days.");

        var format = (request.Format ?? "csv").Trim().ToLowerInvariant();
        if (format is not ("csv" or "gpx" or "geojson" or "kml"))
            return ApiResponse<HistoryExportFileDto>.FailResponse("Format must be csv, gpx, geojson, or kml.");

        // SG-01 Step 6a: export only the caller's own vehicle. Another company's vehicle id gets the same
        // answer as a non-existent one, before any position or Traccar call is made.
        var tenantId = tenantContext.GetRequiredTenantId();
        using (var scopeConnection = dbFactory.CreateConnection())
        {
            var ownsVehicle = await scopeConnection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT CASE WHEN EXISTS(SELECT 1 FROM Vehicles WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0) THEN 1 ELSE 0 END",
                new { Id = request.VehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));
            if (!ownsVehicle)
                return ApiResponse<HistoryExportFileDto>.FailResponse("Vehicle not found.");
        }

        var positions = await LoadFullPositionsAsync(
            dbFactory, traccar, traccarOptions.Value, tenantId, request.VehicleId, fromDate, toDate, cancellationToken);

        if (positions.Count == 0)
            return ApiResponse<HistoryExportFileDto>.FailResponse("No tracking points in this period.");

        if (positions.Count > MaxExportRows)
            positions = positions.Take(MaxExportRows).ToList();

        var stamp = fromDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var stampTo = toDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var baseName = $"gps-history-{request.VehicleId}-{stamp}-{stampTo}";

        var (bytes, contentType, fileName) = format switch
        {
            "gpx" => (
                Encoding.UTF8.GetBytes(HistoryExportFormatter.ToGpx(positions, request.VehicleId)),
                "application/gpx+xml",
                $"{baseName}.gpx"),
            "kml" => (
                Encoding.UTF8.GetBytes(HistoryExportFormatter.ToKml(positions, request.VehicleId)),
                "application/vnd.google-earth.kml+xml",
                $"{baseName}.kml"),
            "geojson" => (
                Encoding.UTF8.GetBytes(HistoryExportFormatter.ToGeoJson(positions)),
                "application/geo+json",
                $"{baseName}.geojson"),
            _ => (
                Encoding.UTF8.GetBytes(HistoryExportFormatter.ToCsv(positions)),
                "text/csv",
                $"{baseName}.csv")
        };

        string? storageKey = null;
        string? signedUrl = null;
        DateTimeOffset? signedExpiresOn = null;

        // Persist coordinate export into private gps-playbacks and issue a short-lived SAS when
        // the client requests signed delivery (or when explicitly persisting for archival).
        if (request.PersistToBlob || string.Equals(request.Delivery, "signed", StringComparison.OrdinalIgnoreCase))
        {
            var folder = $"tenant-{tenantId}/vehicle-{request.VehicleId}/{fromDate:yyyy}/{fromDate:MM}";
            await using var stream = new MemoryStream(bytes);
            var stored = await playbackCoordinateStorage.SaveAsync(
                stream, fileName, contentType, folder, cancellationToken);
            storageKey = stored.StorageKey;
            signedUrl = stored.SignedUrl;
            signedExpiresOn = stored.ExpiresOn;
        }

        return ApiResponse<HistoryExportFileDto>.SuccessResponse(
            new HistoryExportFileDto(bytes, contentType, fileName, storageKey, signedUrl, signedExpiresOn));
        }

    public async Task<ApiResponse<TripAnalyticsBundleDto>> GetTripAnalyticsAsync(GetTripAnalyticsQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;
        var validation = TripVehicleQueryValidation.ValidateTripRequest<TripAnalyticsBundleDto>(request.VehicleId, fromDate, toDate);
        if (validation is not null) return validation;

        var vehicleId = request.VehicleId!.Value;
        var source = await tripVehicleQuery.ResolveVehicleAsync(vehicleId, cancellationToken);
        if (source is null) return ApiResponse<TripAnalyticsBundleDto>.FailResponse("Vehicle not found.");

        var tripsTask = mediator.Send(new GetGpsTripsQuery(vehicleId, fromDate, toDate, Unpaged: true), cancellationToken);
        var summaries = Array.Empty<TraccarSummary>();
        var stops = Array.Empty<TraccarStop>();
        var events = Array.Empty<TraccarEvent>();

        var opts = traccarOptions.Value;
        if (opts.IsConfigured && opts.Enabled && source.TraccarDeviceId.HasValue)
        {
            var deviceId = source.TraccarDeviceId.Value;
            var summaryTask = traccar.GetSummaryAsync(deviceId, fromDate, toDate, cancellationToken);
            var stopsTask = traccar.GetStopsAsync(deviceId, fromDate, toDate, cancellationToken);
            var eventsTask = traccar.GetEventsAsync(deviceId, fromDate, toDate, ct: cancellationToken);
            await Task.WhenAll(tripsTask, summaryTask, stopsTask, eventsTask);
            summaries = (await summaryTask).ToArray();
            stops = (await stopsTask).ToArray();
            events = (await eventsTask).ToArray();
        }
        else
        {
            await tripsTask;
        }

        var tripsResponse = await tripsTask;
        if (!tripsResponse.Success || tripsResponse.Data is null)
        {
            return ApiResponse<TripAnalyticsBundleDto>.FailResponse(tripsResponse.Message ?? "Failed to load trips.");
        }

        var trips = tripsResponse.Data.Items;
        var summary = TripAnalyticsMapper.BuildSummary(trips, summaries, stops, events);
        var alertCounts = await CountSafetyAlertsInRangeAsync([vehicleId], fromDate, toDate, cancellationToken);
        summary = TripAnalyticsMapper.WithSafetyAlertCounts(summary, alertCounts.Overspeed, alertCounts.HarshBrake, alertCounts.HarshAccel);
        var eventDtos = events.Select(e => TripAnalyticsMapper.ToEventDto(e)).OrderByDescending(e => e.Time).ToList();
        var stopDtos = stops.Select(TripAnalyticsMapper.ToStopDto).OrderByDescending(s => s.EndTime).ToList();

        return ApiResponse<TripAnalyticsBundleDto>.SuccessResponse(
            new TripAnalyticsBundleDto(summary, eventDtos, stopDtos));
        }

    public async Task<ApiResponse<TripReplayBundleDto>> GetTripReplayAsync(GetTripReplayQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-1);
        var toDate = request.ToDate ?? DateTime.UtcNow;
        var validation = TripVehicleQueryValidation.ValidateTripRequest<TripReplayBundleDto>(request.VehicleId, fromDate, toDate);
        if (validation is not null) return validation;

        var vehicleId = request.VehicleId!.Value;
        var source = await tripVehicleQuery.ResolveVehicleAsync(vehicleId, cancellationToken);
        if (source is null) return ApiResponse<TripReplayBundleDto>.FailResponse("Vehicle not found.");

        var opts = traccarOptions.Value;
        if (opts.IsConfigured && opts.Enabled && source.TraccarDeviceId.HasValue)
        {
            var bundle = await TripReplayLoader.LoadFromTraccarAsync(
                traccar,
                source.TraccarDeviceId.Value,
                fromDate,
                toDate,
                cancellationToken,
                routeMaxPoints: request.RouteMaxPoints,
                playbackMaxPoints: request.PlaybackMaxPoints,
                includeRaw: request.IncludeRaw);
            bundle = await TripReplayAddressEnricher.EnrichAsync(
                bundle,
                geocoder,
                cancellationToken);
            return ApiResponse<TripReplayBundleDto>.SuccessResponse(bundle with
            {
                TimeZoneId = await timeZoneResolver.GetVehicleTimeZoneIdAsync(
                    vehicleId, tenantContext.GetRequiredTenantId(), cancellationToken)
            });
        }

        var localBundle = await TripReplayLoader.LoadFromLocalHistoryAsync(
            mediator, vehicleId, fromDate, toDate, cancellationToken,
            routeMaxPoints: request.RouteMaxPoints,
            playbackMaxPoints: request.PlaybackMaxPoints,
            includeRaw: request.IncludeRaw);
        if (localBundle.Route.Count == 0 && localBundle.Playback.Count == 0)
        {
            return ApiResponse<TripReplayBundleDto>.FailResponse("Failed to load replay positions.");
        }

        localBundle = await TripReplayAddressEnricher.EnrichAsync(
            localBundle,
            geocoder,
            cancellationToken);

        return ApiResponse<TripReplayBundleDto>.SuccessResponse(localBundle with
        {
            TimeZoneId = await timeZoneResolver.GetVehicleTimeZoneIdAsync(
                vehicleId, tenantContext.GetRequiredTenantId(), cancellationToken)
        });
        }

    public async Task<ApiResponse<TripAnalyticsSummaryDto>> GetFleetTripSummaryAsync(GetFleetTripSummaryQuery request, CancellationToken cancellationToken = default)
    {
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        var tripsResponse = await mediator.Send(
            new GetGpsTripsQuery(null, fromDate, toDate, request.BranchId, request.DepartmentId, request.DriverId, Unpaged: true),
            cancellationToken);

        if (!tripsResponse.Success || tripsResponse.Data is null)
        {
            return ApiResponse<TripAnalyticsSummaryDto>.FailResponse(tripsResponse.Message ?? "Failed to load trips.");
        }

        var trips = tripsResponse.Data.Items;
        var summaries = Array.Empty<TraccarSummary>();
        var stops = Array.Empty<TraccarStop>();
        var events = Array.Empty<TraccarEvent>();

        var opts = traccarOptions.Value;
        if (opts.IsConfigured && opts.Enabled && trips.Count > 0)
        {
            using var connection = dbFactory.CreateConnection();
            var tenantId = tenantContext.GetRequiredTenantId();

            var deviceIds = (await connection.QueryAsync<int>(new CommandDefinition(
                """
                SELECT DISTINCT d.TraccarDeviceId
                FROM Vehicles v
                INNER JOIN GpsDevices d ON d.Id = v.GpsDeviceId AND d.IsDeleted = 0
                WHERE v.TenantId = @TenantId AND v.IsDeleted = 0 AND d.TraccarDeviceId IS NOT NULL
                  AND v.Id IN @VehicleIds
                """,
                new { TenantId = tenantId, VehicleIds = trips.Select(t => t.VehicleId).Distinct().ToList() },
                cancellationToken: cancellationToken))).ToList();

            if (deviceIds.Count > 0)
            {
                var summaryTasks = deviceIds.Select(id => traccar.GetSummaryAsync(id, fromDate, toDate, cancellationToken));
                var stopsTasks = deviceIds.Select(id => traccar.GetStopsAsync(id, fromDate, toDate, cancellationToken));
                var eventsTasks = deviceIds.Select(id => traccar.GetEventsAsync(id, fromDate, toDate, ct: cancellationToken));

                var allSummaries = await Task.WhenAll(summaryTasks);
                var allStops = await Task.WhenAll(stopsTasks);
                var allEvents = await Task.WhenAll(eventsTasks);

                summaries = allSummaries.SelectMany(s => s).ToArray();
                stops = allStops.SelectMany(s => s).ToArray();
                events = allEvents.SelectMany(e => e).ToArray();
            }
        }

        var summary = TripAnalyticsMapper.BuildSummary(trips, summaries, stops, events);
        var vehicleIds = trips.Select(t => t.VehicleId).Distinct().ToList();
        var alertCounts = await CountSafetyAlertsInRangeAsync(vehicleIds, fromDate, toDate, cancellationToken);
        summary = TripAnalyticsMapper.WithSafetyAlertCounts(summary, alertCounts.Overspeed, alertCounts.HarshBrake, alertCounts.HarshAccel);

        return ApiResponse<TripAnalyticsSummaryDto>.SuccessResponse(summary);
        }

}
