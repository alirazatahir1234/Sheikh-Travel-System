using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Drivers.DTOs;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>Step 1 (Super Admin only): List active companies so the user can pick one.</summary>
public sealed class OnboardingListCompaniesTool(
    IDbConnectionFactory dbFactory,
    AiTurnSuggestedPrompts suggestedPrompts,
    AiTurnGuidedFlow? guided = null) : IAiCallableTool
{
    public string Name => "onboarding_list_companies";
    public string Description =>
        "Super Admin only. Step 1 of guided tracker onboarding: list active companies (tenants) so the user can select which company to register a vehicle/driver/tracker for.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool SuperAdminOnly => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["search"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional company name or code filter." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        if (!context.IsPlatformSuperAdmin)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Restricted to Super Admin only.");

        var search = AiToolArgs.Text(args, "search");
        using var connection = dbFactory.CreateConnection();
        var rows = (await connection.QueryAsync<CompanyRow>(new CommandDefinition("""
            SELECT TOP 20 Id, Name, Code, TenantType, IsActive
            FROM Tenants
            WHERE IsActive = 1
              AND (@Search IS NULL OR Name LIKE N'%' + @Search + N'%' OR Code LIKE N'%' + @Search + N'%' OR Slug LIKE N'%' + @Search + N'%')
            ORDER BY Name ASC
            """, new { Search = search }, cancellationToken: cancellationToken))).ToList();

        suggestedPrompts.Set(rows.Take(4).Select(c => $"Select company: {c.Name} (ID {c.Id})"));
        guided?.SetChoices(rows.Select(c => new AiChoiceDto(
            c.Name, c.Code, $"Select company: {c.Name} (ID {c.Id})")));
        guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Company));

        return new AiToolExecutionResult(Name, true,
            $"Found {rows.Count} active company(s). Ask the user to select one.",
            new
            {
                step = "1_select_company",
                count = rows.Count,
                companies = rows.Select(c => new
                {
                    companyId = c.Id,
                    name = c.Name,
                    code = c.Code,
                    type = c.TenantType,
                    active = c.IsActive
                })
            });
    }

    private sealed record CompanyRow(int Id, string Name, string? Code, string? TenantType, bool IsActive);
}

/// <summary>Step 2a (Super Admin only): List vehicles in the selected company.</summary>
public sealed class OnboardingListVehiclesTool(
    IDbConnectionFactory dbFactory,
    AiTurnSuggestedPrompts suggestedPrompts,
    AiTurnGuidedFlow? guided = null) : IAiCallableTool
{
    public string Name => "onboarding_list_vehicles";
    public string Description =>
        "Super Admin only. Step 2 of guided tracker onboarding: list vehicles for the selected companyId so the user can pick an existing vehicle or choose to register a new one.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool SuperAdminOnly => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["companyId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Selected company (tenant) ID." },
        ["search"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional plate or vehicle name filter." }
    }, "companyId");

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        if (!context.IsPlatformSuperAdmin)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Restricted to Super Admin only.");

        var companyId = AiToolArgs.Int(args, "companyId", 0, 0, int.MaxValue);
        if (companyId <= 0)
            return new AiToolExecutionResult(Name, true, "Company selection is required first. Call onboarding_list_companies and ask the user to select a company.",
                new { needsInput = true, missingFields = new[] { "companyId" } });

        var search = AiToolArgs.Text(args, "search");
        using var connection = dbFactory.CreateConnection();
        var rows = (await connection.QueryAsync<VehicleRow>(new CommandDefinition("""
            SELECT TOP 20 v.Id, v.Name, v.RegistrationNumber, v.VehicleType, v.Status,
                   CASE WHEN v.Status NOT IN (4, 5) THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsActive,
                   CASE WHEN v.GpsDeviceId IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS HasTracker
            FROM Vehicles v
            WHERE v.TenantId = @CompanyId AND v.IsDeleted = 0
              AND (@Search IS NULL OR v.Name LIKE N'%' + @Search + N'%' OR v.RegistrationNumber LIKE N'%' + @Search + N'%')
            ORDER BY v.Id DESC
            """, new { CompanyId = companyId, Search = search }, cancellationToken: cancellationToken))).ToList();

        var chips = new List<string> { $"Register a new vehicle for company {companyId}" };
        chips.AddRange(rows.Where(v => !v.HasTracker).Take(3).Select(v => $"Use vehicle: {v.RegistrationNumber} (ID {v.Id})"));
        chips.Add("Skip vehicle and register tracker directly");
        suggestedPrompts.Set(chips);
        guided?.SetChoices(rows.Take(TrackerOnboardingFlow.MaxListedRows)
            .Select(v => new AiChoiceDto(
                v.RegistrationNumber,
                v.HasTracker ? "Already has a tracker" : v.Name + " · " + (v.VehicleType ?? "Type not set"),
                $"Use vehicle: {v.RegistrationNumber} (ID {v.Id})",
                AiChoiceKinds.Primary,
                Enabled: !v.HasTracker))
            .Append(new AiChoiceDto("Register a new vehicle", null,
                $"Register a new vehicle for company {companyId}", AiChoiceKinds.Secondary))
            .Append(new AiChoiceDto("Skip, assign later", null,
                "Skip vehicle and register tracker directly", AiChoiceKinds.Secondary)));
        guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Vehicle));

        return new AiToolExecutionResult(Name, true,
            $"Found {rows.Count} vehicle(s) for company {companyId}. Ask the user to select a vehicle, register a new vehicle, or skip.",
            new
            {
                step = "2_select_or_create_vehicle",
                companyId,
                count = rows.Count,
                vehicles = rows.Select(v => new
                {
                    vehicleId = v.Id,
                    name = v.Name,
                    plate = v.RegistrationNumber,
                    vehicleType = v.VehicleType,
                    active = v.IsActive,
                    hasTracker = v.HasTracker
                })
            });
    }

    private sealed record VehicleRow(int Id, string Name, string RegistrationNumber, string? VehicleType, int Status, bool IsActive, bool HasTracker);
}

/// <summary>Step 2b (Super Admin only): Create a new vehicle in the selected company (no auto-populated guesses).</summary>
public sealed class OnboardingCreateVehicleTool(
    IVehicleRepository vehicleRepository,
    IDbConnectionFactory dbFactory,
    AiTurnSuggestedPrompts suggestedPrompts,
    AiTurnGuidedFlow? guided = null) : IAiCallableTool
{
    public string Name => "onboarding_create_vehicle";
    public string Description =>
        "Super Admin only. Register a new vehicle in the selected company. Never guess or auto-populate plateNumber, name, or vehicleType — ask the user for any missing value first.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool SuperAdminOnly => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["companyId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Target company (tenant) ID." },
        ["name"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Vehicle display name provided by the user (e.g. 'Toyota Corolla GLi' or 'Hino 500')." },
        ["plateNumber"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Registration / plate number provided by the user (e.g. 'LEA-2024')." },
        ["vehicleType"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Vehicle type selected by the user: Car, Bus, Truck, Van, Motorcycle, or Other." },
        ["make"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional manufacturer name." },
        ["model"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional model name." },
        ["year"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Optional model year (1950-next year)." }
    }, "companyId", "name", "plateNumber", "vehicleType");

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        if (!context.IsPlatformSuperAdmin)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Restricted to Super Admin only.");

        var companyId = AiToolArgs.Int(args, "companyId", 0, 0, int.MaxValue);
        var name = AiToolArgs.Text(args, "name");
        var plate = AiToolArgs.Text(args, "plateNumber") ?? AiToolArgs.Text(args, "registrationNumber");
        var vehicleType = AiToolArgs.Text(args, "vehicleType");

        if (companyId <= 0 || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(plate) || string.IsNullOrWhiteSpace(vehicleType))
        {
            suggestedPrompts.Set(["Vehicle type: Car", "Vehicle type: Truck", "Vehicle type: Bus", "Vehicle type: Van"]);
            if (string.IsNullOrWhiteSpace(vehicleType))
                guided?.SetChoices(TrackerOnboardingFlow.VehicleTypeChoices());
            guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Vehicle));
            return new AiToolExecutionResult(Name, true,
                "Company ID, vehicle name, plate number, and vehicle type are all required. Ask the user to provide any missing values explicitly.",
                new { needsInput = true, companyId, name, plate, vehicleType });
        }

        using var connection = dbFactory.CreateConnection();
        var companyExists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM Tenants WHERE Id = @Id AND IsActive = 1) THEN 1 ELSE 0 END",
            new { Id = companyId }, cancellationToken: cancellationToken));
        if (!companyExists)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: $"Company {companyId} was not found.");

        var normalizedPlate = plate.Trim().ToUpperInvariant();
        var dto = new CreateVehicleDto(
            Name: name.Trim(),
            RegistrationNumber: normalizedPlate,
            Model: AiToolArgs.Text(args, "model"),
            Year: args.ContainsKey("year") ? AiToolArgs.Int(args, "year", DateTime.UtcNow.Year, 1950, DateTime.UtcNow.Year + 1) : null,
            SeatingCapacity: 4,
            FuelAverage: 10m,
            FuelType: FuelType.Petrol,
            CurrentMileage: 0m,
            InsuranceExpiryDate: null,
            Make: AiToolArgs.Text(args, "make"),
            VehicleType: vehicleType.Trim());

        var vehicleId = await vehicleRepository.CreateAsync(companyId, dto, saveAsDraft: false, cancellationToken);
        suggestedPrompts.Set([
            $"List drivers for company {companyId}",
            $"Register a new driver for company {companyId}",
            "Skip driver assignment and proceed to tracker"
        ]);
        guided?.SetChoices([
            new AiChoiceDto("Choose a driver", null, $"List drivers for company {companyId}"),
            new AiChoiceDto("Register a new driver", null,
                $"Register a new driver for company {companyId}", AiChoiceKinds.Secondary),
            new AiChoiceDto("Skip driver", null,
                "Skip driver assignment and proceed to tracker", AiChoiceKinds.Secondary)
        ]);
        guided?.SetTask(TrackerOnboardingFlow.At(
            TrackerOnboardingFlow.Driver,
            new Dictionary<string, string> { [TrackerOnboardingFlow.Vehicle] = dto.RegistrationNumber }));

        return new AiToolExecutionResult(Name, true,
            $"Vehicle '{dto.Name}' ({dto.RegistrationNumber}) registered in company {companyId} with ID {vehicleId}.",
            new
            {
                step = "2_vehicle_created",
                companyId,
                vehicleId,
                name = dto.Name,
                plate = dto.RegistrationNumber,
                vehicleType = dto.VehicleType
            });
    }
}

/// <summary>Step 3a (Super Admin only): List drivers in the selected company.</summary>
public sealed class OnboardingListDriversTool(
    IDbConnectionFactory dbFactory,
    AiTurnSuggestedPrompts suggestedPrompts,
    AiTurnGuidedFlow? guided = null) : IAiCallableTool
{
    public string Name => "onboarding_list_drivers";
    public string Description =>
        "Super Admin only. Step 3 of guided tracker onboarding: list drivers in the selected companyId so the user can pick an existing driver, register a new driver, or skip driver assignment.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool SuperAdminOnly => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["companyId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Selected company (tenant) ID." }
    }, "companyId");

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        if (!context.IsPlatformSuperAdmin)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Restricted to Super Admin only.");

        var companyId = AiToolArgs.Int(args, "companyId", 0, 0, int.MaxValue);
        if (companyId <= 0)
            return new AiToolExecutionResult(Name, true, "companyId is required. Ask the user which company to list drivers for.",
                new { needsInput = true, missingFields = new[] { "companyId" } });

        using var connection = dbFactory.CreateConnection();
        var rows = (await connection.QueryAsync<DriverRow>(new CommandDefinition("""
            SELECT TOP 20 Id, FullName, Phone, LicenseNumber, IsActive
            FROM Drivers
            WHERE TenantId = @CompanyId AND IsDeleted = 0
            ORDER BY Id DESC
            """, new { CompanyId = companyId }, cancellationToken: cancellationToken))).ToList();

        var chips = new List<string> { $"Register a new driver for company {companyId}" };
        chips.AddRange(rows.Take(2).Select(d => $"Assign driver: {d.FullName} (ID {d.Id})"));
        chips.Add("Skip driver assignment and proceed to tracker");
        suggestedPrompts.Set(chips);
        guided?.SetChoices(rows.Take(TrackerOnboardingFlow.MaxListedRows)
            .Select(d => new AiChoiceDto(d.FullName, null, $"Assign driver: {d.FullName} (ID {d.Id})"))
            .Append(new AiChoiceDto("Register a new driver", null,
                $"Register a new driver for company {companyId}", AiChoiceKinds.Secondary))
            .Append(new AiChoiceDto("Skip driver", null,
                "Skip driver assignment and proceed to tracker", AiChoiceKinds.Secondary)));
        guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Driver));

        return new AiToolExecutionResult(Name, true,
            $"Found {rows.Count} driver(s) in company {companyId}. Ask the user to select a driver, register a new one, or skip.",
            new
            {
                step = "3_select_or_create_driver",
                companyId,
                count = rows.Count,
                drivers = rows.Select(d => new
                {
                    driverId = d.Id,
                    fullName = d.FullName,
                    phone = d.Phone,
                    licenseNumber = d.LicenseNumber,
                    active = d.IsActive
                })
            });
    }

    private sealed record DriverRow(int Id, string FullName, string? Phone, string? LicenseNumber, bool IsActive);
}

/// <summary>Step 3b (Super Admin only): Create a new driver in the selected company (no auto-populated guesses).</summary>
public sealed class OnboardingCreateDriverTool(
    IDriverRepository driverRepository,
    IDbConnectionFactory dbFactory,
    AiTurnSuggestedPrompts suggestedPrompts,
    AiTurnGuidedFlow? guided = null) : IAiCallableTool
{
    public string Name => "onboarding_create_driver";
    public string Description =>
        "Super Admin only. Register a new driver in the selected company. Never guess or auto-populate firstName, lastName, phone, or licenseNumber — ask the user explicitly.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool SuperAdminOnly => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["companyId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Target company (tenant) ID." },
        ["firstName"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Driver first name." },
        ["lastName"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Driver last name." },
        ["phone"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Driver phone number." },
        ["licenseNumber"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Driving license number." },
        ["cnic"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional CNIC." }
    }, "companyId", "firstName", "lastName", "phone", "licenseNumber");

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        if (!context.IsPlatformSuperAdmin)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Restricted to Super Admin only.");

        var companyId = AiToolArgs.Int(args, "companyId", 0, 0, int.MaxValue);
        var firstName = AiToolArgs.Text(args, "firstName");
        var lastName = AiToolArgs.Text(args, "lastName");
        var phone = AiToolArgs.Text(args, "phone");
        var licenseNumber = AiToolArgs.Text(args, "licenseNumber");

        if (companyId <= 0 || string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName)
            || string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(licenseNumber))
        {
            return new AiToolExecutionResult(Name, true,
                "Company ID, first name, last name, phone, and license number are required. Ask the user to provide any missing details explicitly.",
                new { needsInput = true, companyId, firstName, lastName, phone, licenseNumber });
        }

        using var connection = dbFactory.CreateConnection();
        var companyExists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM Tenants WHERE Id = @Id AND IsActive = 1) THEN 1 ELSE 0 END",
            new { Id = companyId }, cancellationToken: cancellationToken));
        if (!companyExists)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: $"Company {companyId} was not found.");

        var dto = new CreateDriverDto(
            FirstName: firstName.Trim(),
            LastName: lastName.Trim(),
            Phone: phone.Trim(),
            LicenseNumber: licenseNumber.Trim(),
            LicenseExpiryDate: DateTime.UtcNow.AddYears(2),
            CNIC: AiToolArgs.Text(args, "cnic"));

        var fullName = string.IsNullOrWhiteSpace(dto.LastName)
            ? dto.FirstName
            : $"{dto.FirstName} {dto.LastName}";
        var driverCode = $"DRV-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        var driverId = await driverRepository.CreateAsync(
            companyId, dto, fullName, driverCode, cancellationToken);

        suggestedPrompts.Set([
            "Model: jimi_vg03",
            "Model: jimi_gt06",
            "Model: teltonika_fmb920",
            "Model: concox_gt06n"
        ]);
        guided?.SetChoices(TrackerOnboardingFlow.ModelChoices());
        guided?.SetTask(TrackerOnboardingFlow.At(
            TrackerOnboardingFlow.Tracker,
            new Dictionary<string, string> { [TrackerOnboardingFlow.Driver] = fullName }));

        return new AiToolExecutionResult(Name, true,
            $"Driver '{fullName}' registered in company {companyId} with ID {driverId}. Now ask for tracker IMEI, tracker name, model, and category.",
            new
            {
                step = "3_driver_created",
                companyId,
                driverId,
                fullName,
                phone = dto.Phone,
                licenseNumber = dto.LicenseNumber
            });
    }
}

/// <summary>Step 5 (Super Admin only): Check live active/deactivated/online status of a registered tracker.</summary>
public sealed class OnboardingTrackerStatusTool(IDbConnectionFactory dbFactory) : IAiCallableTool
{
    public string Name => "onboarding_tracker_status";
    public string Description =>
        "Super Admin only. Check the full status of a tracker by IMEI or trackerId: whether it is Active or Deactivated, Disabled on Traccar, Online/Offline, assigned Company, Vehicle, and Driver.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool SuperAdminOnly => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["imei"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "15-digit IMEI of the tracker." },
        ["trackerId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Optional tracker database ID." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        if (!context.IsPlatformSuperAdmin)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Restricted to Super Admin only.");

        var imei = AiToolArgs.Text(args, "imei");
        var trackerId = AiToolArgs.Int(args, "trackerId", 0, 0, int.MaxValue);
        if (string.IsNullOrWhiteSpace(imei) && trackerId <= 0)
            return new AiToolExecutionResult(Name, true, "Ask the user to provide either the 15-digit IMEI or trackerId.",
                new { needsInput = true, missingFields = new[] { "imei" } });

        using var connection = dbFactory.CreateConnection();
        var row = await connection.QueryFirstOrDefaultAsync<TrackerStatusRow>(new CommandDefinition("""
            SELECT TOP 1
                g.Id, g.UniqueId, g.Name, g.Protocol, g.Model, g.Category,
                g.IsActive, g.Disabled, g.CurrentStatus, g.TraccarDeviceId, g.LastSeenAt,
                CASE WHEN g.LastSeenAt IS NOT NULL AND g.LastSeenAt > DATEADD(minute, -30, GETUTCDATE())
                     THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsOnline,
                t.Name AS CompanyName,
                v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                d.FullName AS DriverName
            FROM GpsDevices g
            LEFT JOIN Tenants t ON t.Id = g.TenantId
            LEFT JOIN Vehicles v ON v.Id = g.VehicleId
            LEFT JOIN Drivers d ON d.Id = g.DriverId
            WHERE g.IsDeleted = 0
              AND ((@TrackerId > 0 AND g.Id = @TrackerId) OR (@Imei IS NOT NULL AND g.UniqueId = @Imei))
            """, new { TrackerId = trackerId, Imei = imei }, cancellationToken: cancellationToken));

        if (row is null)
            return new AiToolExecutionResult(Name, true, "No tracker found matching that IMEI or ID.", new { found = false });

        var activeLabel = row.IsActive && !row.Disabled ? "Active" : "Deactivated";
        var connectionLabel = row.IsOnline ? "Online" : (row.LastSeenAt.HasValue ? "Offline" : "Waiting for first GPS signal");

        return new AiToolExecutionResult(Name, true,
            $"Tracker '{row.Name}' (IMEI {row.UniqueId}) is {activeLabel} ({connectionLabel}).",
            new
            {
                found = true,
                trackerId = row.Id,
                imei = row.UniqueId,
                name = row.Name,
                model = row.Model,
                protocol = row.Protocol,
                category = row.Category,
                activeStatus = activeLabel,
                isActive = row.IsActive,
                disabledOnTraccar = row.Disabled,
                connectionStatus = connectionLabel,
                currentStatus = row.CurrentStatus,
                traccarDeviceId = row.TraccarDeviceId,
                lastSeenAt = row.LastSeenAt,
                company = row.CompanyName,
                vehicle = row.VehicleName,
                plate = row.PlateNumber,
                driver = row.DriverName
            });
    }

    private sealed record TrackerStatusRow(
        int Id, string UniqueId, string Name, string? Protocol, string? Model, string? Category,
        bool IsActive, bool Disabled, string? CurrentStatus, int? TraccarDeviceId, DateTime? LastSeenAt, bool IsOnline,
        string? CompanyName, string? VehicleName, string? PlateNumber, string? DriverName);
}
