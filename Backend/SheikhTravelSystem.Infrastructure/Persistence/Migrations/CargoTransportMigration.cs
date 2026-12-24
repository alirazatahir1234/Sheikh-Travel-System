using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Goods transport by road: customers, bilties (consignments), their packages, loads on vehicles, the record of
/// where every package has been, and <c>Vehicles.PayloadKg</c>. A package is where its vehicle is, so no table
/// stores a position of its own. Additive and idempotent; changes no existing company's data.
/// </summary>
public static class CargoTransportMigration
{
    private static readonly (string Code, string Desc)[] Permissions =
    [
        (CargoTransportPermissions.View, "View bilties, their packages and the vehicles carrying them"),
        (CargoTransportPermissions.Manage, "Create, change and cancel bilties, and add cargo customers"),
        (CargoTransportPermissions.LoadsManage, "Load goods on vehicles, take them off and mark them delivered"),
    ];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        Task Run(string sql, object? args = null)
            => connection.ExecuteAsync(new CommandDefinition(sql, args, cancellationToken: cancellationToken));

        await Run("""
            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'Cargo')
                EXEC(N'CREATE SCHEMA [Cargo]');
            """);

        await Run("""
            IF COL_LENGTH(N'dbo.Vehicles', N'PayloadKg') IS NULL
                ALTER TABLE dbo.Vehicles ADD PayloadKg DECIMAL(10,2) NULL
                    CONSTRAINT CK_Vehicles_PayloadKg CHECK (PayloadKg IS NULL OR PayloadKg > 0);
            """);

        await Run("""
            IF OBJECT_ID(N'Cargo.Parties', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Parties (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Parties PRIMARY KEY,
                    TenantId INT NOT NULL,
                    Name NVARCHAR(200) NOT NULL,
                    Phone NVARCHAR(30) NULL,
                    City NVARCHAR(100) NOT NULL,
                    Address NVARCHAR(300) NULL,
                    Ntn NVARCHAR(30) NULL,
                    Latitude FLOAT NULL,
                    Longitude FLOAT NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Parties_CreatedAt DEFAULT SYSUTCDATETIME(),
                    CreatedBy INT NULL,
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy INT NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Parties_IsDeleted DEFAULT 0,
                    CONSTRAINT FK_Cargo_Parties_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
                CREATE INDEX IX_Cargo_Parties_Tenant_Name ON Cargo.Parties (TenantId, Name) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Cargo.Consignments', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Consignments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Consignments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    BiltyNo NVARCHAR(20) NOT NULL,
                    PublicCode NVARCHAR(40) NOT NULL,
                    ClientRequestId UNIQUEIDENTIFIER NOT NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_Consignments_Status DEFAULT N'Waiting',

                    SenderPartyId INT NULL,
                    SenderName NVARCHAR(200) NOT NULL,
                    SenderPhone NVARCHAR(30) NULL,
                    SenderNtn NVARCHAR(30) NULL,
                    OriginCity NVARCHAR(100) NOT NULL,
                    OriginAddress NVARCHAR(300) NULL,
                    OriginLatitude FLOAT NULL,
                    OriginLongitude FLOAT NULL,

                    ReceiverPartyId INT NULL,
                    ReceiverName NVARCHAR(200) NOT NULL,
                    ReceiverPhone NVARCHAR(30) NULL,
                    ReceiverNtn NVARCHAR(30) NULL,
                    DestinationCity NVARCHAR(100) NOT NULL,
                    DestinationAddress NVARCHAR(300) NULL,
                    DestinationLatitude FLOAT NULL,
                    DestinationLongitude FLOAT NULL,

                    -- Where the goods wait. While they are on a vehicle, the vehicle's position is the answer.
                    CurrentPlace NVARCHAR(300) NOT NULL,
                    CurrentLatitude FLOAT NULL,
                    CurrentLongitude FLOAT NULL,

                    Goods NVARCHAR(300) NOT NULL,
                    Packing NVARCHAR(30) NOT NULL,
                    PackageCount INT NOT NULL,
                    WeightKg DECIMAL(12,2) NOT NULL,
                    GoodsValue DECIMAL(18,2) NULL,
                    Reason NVARCHAR(50) NULL,
                    Freight DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(3) NOT NULL,
                    PaymentTerm NVARCHAR(20) NOT NULL,

                    DeliveredAt DATETIME2 NULL,
                    ReceivedBy NVARCHAR(150) NULL,
                    ReceivedByPhone NVARCHAR(30) NULL,
                    DeliveryNote NVARCHAR(500) NULL,
                    CancelledAt DATETIME2 NULL,
                    CancelReason NVARCHAR(300) NULL,

                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Consignments_CreatedAt DEFAULT SYSUTCDATETIME(),
                    CreatedBy INT NULL,
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy INT NULL,
                    CONSTRAINT FK_Cargo_Consignments_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Consignments_Sender FOREIGN KEY (SenderPartyId) REFERENCES Cargo.Parties(Id),
                    CONSTRAINT FK_Cargo_Consignments_Receiver FOREIGN KEY (ReceiverPartyId) REFERENCES Cargo.Parties(Id),
                    CONSTRAINT CK_Cargo_Consignments_Status CHECK (Status IN (N'Waiting', N'OnTheWay', N'Delivered', N'Cancelled')),
                    CONSTRAINT CK_Cargo_Consignments_PaymentTerm CHECK (PaymentTerm IN (N'ToPay', N'Paid', N'OnAccount')),
                    CONSTRAINT CK_Cargo_Consignments_Amounts CHECK (PackageCount > 0 AND WeightKg > 0 AND Freight >= 0 AND (GoodsValue IS NULL OR GoodsValue >= 0))
                );
                CREATE UNIQUE INDEX UX_Cargo_Consignments_Tenant_BiltyNo ON Cargo.Consignments (TenantId, BiltyNo);
                CREATE UNIQUE INDEX UX_Cargo_Consignments_PublicCode ON Cargo.Consignments (PublicCode);
                CREATE UNIQUE INDEX UX_Cargo_Consignments_Tenant_Request ON Cargo.Consignments (TenantId, ClientRequestId);
                CREATE INDEX IX_Cargo_Consignments_Tenant_Status ON Cargo.Consignments (TenantId, Status, CreatedAt DESC);
            END

            IF OBJECT_ID(N'Cargo.ConsignmentPackages', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ConsignmentPackages (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ConsignmentPackages PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ConsignmentId INT NOT NULL,
                    PackageNo INT NOT NULL,
                    Label NVARCHAR(30) NOT NULL,
                    CONSTRAINT FK_Cargo_ConsignmentPackages_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_ConsignmentPackages_Consignments FOREIGN KEY (ConsignmentId) REFERENCES Cargo.Consignments(Id)
                );
                CREATE UNIQUE INDEX UX_Cargo_ConsignmentPackages_No ON Cargo.ConsignmentPackages (ConsignmentId, PackageNo);
                CREATE UNIQUE INDEX UX_Cargo_ConsignmentPackages_Label ON Cargo.ConsignmentPackages (TenantId, Label);
            END
            """);

        await Run("""
            IF OBJECT_ID(N'Cargo.Loads', N'U') IS NULL
            BEGIN
                -- Plate, type and driver name are kept as they were on the day, whatever happens to the vehicle later.
                CREATE TABLE Cargo.Loads (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Loads PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ClientRequestId UNIQUEIDENTIFIER NOT NULL,
                    VehicleId INT NOT NULL,
                    VehiclePlate NVARCHAR(50) NOT NULL,
                    VehicleType NVARCHAR(100) NULL,
                    DriverId INT NULL,
                    DriverName NVARCHAR(200) NULL,
                    Status NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Loads_Status DEFAULT N'Open',
                    FromPlace NVARCHAR(300) NOT NULL,
                    FromLatitude FLOAT NULL,
                    FromLongitude FLOAT NULL,
                    LoadedAt DATETIME2 NOT NULL,
                    LoadedBy INT NULL,
                    LeftAt DATETIME2 NULL,
                    ClosedAt DATETIME2 NULL,
                    -- Last road route asked from the route service, reused for ten minutes.
                    RouteCheckedAt DATETIME2 NULL,
                    RouteKm DECIMAL(9,1) NULL,
                    RouteMinutes INT NULL,
                    RouteStraightKm DECIMAL(9,1) NULL,
                    RoutePolyline NVARCHAR(MAX) NULL,
                    CONSTRAINT FK_Cargo_Loads_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Loads_Vehicles FOREIGN KEY (VehicleId) REFERENCES dbo.Vehicles(Id),
                    CONSTRAINT FK_Cargo_Loads_Drivers FOREIGN KEY (DriverId) REFERENCES dbo.Drivers(Id),
                    CONSTRAINT CK_Cargo_Loads_Status CHECK (Status IN (N'Open', N'Closed'))
                );
                CREATE UNIQUE INDEX UX_Cargo_Loads_OpenVehicle ON Cargo.Loads (VehicleId) WHERE Status = N'Open';
                CREATE UNIQUE INDEX UX_Cargo_Loads_Tenant_Request ON Cargo.Loads (TenantId, ClientRequestId);
                CREATE INDEX IX_Cargo_Loads_Tenant_Status ON Cargo.Loads (TenantId, Status, LoadedAt DESC);
            END

            IF OBJECT_ID(N'Cargo.LoadPackages', N'U') IS NULL
            BEGIN
                -- One row per package per vehicle: the record of where every package has been.
                CREATE TABLE Cargo.LoadPackages (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_LoadPackages PRIMARY KEY,
                    TenantId INT NOT NULL,
                    LoadId INT NOT NULL,
                    ConsignmentId INT NOT NULL,
                    PackageId INT NOT NULL,
                    FromPlace NVARCHAR(300) NOT NULL,
                    LoadedAt DATETIME2 NOT NULL,
                    ToPlace NVARCHAR(300) NULL,
                    UnloadedAt DATETIME2 NULL,
                    IsDelivery BIT NOT NULL CONSTRAINT DF_Cargo_LoadPackages_IsDelivery DEFAULT 0,
                    CONSTRAINT FK_Cargo_LoadPackages_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_LoadPackages_Loads FOREIGN KEY (LoadId) REFERENCES Cargo.Loads(Id),
                    CONSTRAINT FK_Cargo_LoadPackages_Consignments FOREIGN KEY (ConsignmentId) REFERENCES Cargo.Consignments(Id),
                    CONSTRAINT FK_Cargo_LoadPackages_Packages FOREIGN KEY (PackageId) REFERENCES Cargo.ConsignmentPackages(Id)
                );
                CREATE UNIQUE INDEX UX_Cargo_LoadPackages_OnBoard ON Cargo.LoadPackages (PackageId) WHERE UnloadedAt IS NULL;
                CREATE INDEX IX_Cargo_LoadPackages_Load ON Cargo.LoadPackages (TenantId, LoadId) INCLUDE (ConsignmentId, UnloadedAt);
                CREATE INDEX IX_Cargo_LoadPackages_Consignment ON Cargo.LoadPackages (TenantId, ConsignmentId) INCLUDE (LoadId, UnloadedAt);
            END

            IF OBJECT_ID(N'Cargo.ConsignmentEvents', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ConsignmentEvents (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ConsignmentEvents PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ConsignmentId INT NOT NULL,
                    LoadId INT NULL,
                    EventType NVARCHAR(20) NOT NULL,
                    Place NVARCHAR(300) NULL,
                    PackageCount INT NULL,
                    Note NVARCHAR(500) NULL,
                    OccurredAt DATETIME2 NOT NULL,
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_ConsignmentEvents_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_ConsignmentEvents_Consignments FOREIGN KEY (ConsignmentId) REFERENCES Cargo.Consignments(Id),
                    CONSTRAINT FK_Cargo_ConsignmentEvents_Loads FOREIGN KEY (LoadId) REFERENCES Cargo.Loads(Id),
                    CONSTRAINT CK_Cargo_ConsignmentEvents_Type CHECK (EventType IN
                        (N'Created', N'Edited', N'Loaded', N'Left', N'Reached', N'Unloaded', N'Delivered', N'Cancelled'))
                );
                CREATE INDEX IX_Cargo_ConsignmentEvents_Consignment ON Cargo.ConsignmentEvents (TenantId, ConsignmentId, OccurredAt);
                -- The background job writes these two; one of each per bilty and load, however often it runs.
                CREATE UNIQUE INDEX UX_Cargo_ConsignmentEvents_Once ON Cargo.ConsignmentEvents (LoadId, ConsignmentId, EventType)
                    WHERE EventType IN (N'Left', N'Reached');
            END
            """);

        // A company without GPS & Fleet writes down its own vehicles, their usual drivers and who drove one trip.
        await Run("""
            IF COL_LENGTH(N'Cargo.Loads', N'DriverPhone') IS NULL
                ALTER TABLE Cargo.Loads ADD DriverPhone NVARCHAR(30) NULL;

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cargo_Loads_Vehicle' AND object_id = OBJECT_ID(N'Cargo.Loads'))
                CREATE INDEX IX_Cargo_Loads_Vehicle ON Cargo.Loads (VehicleId, Id DESC) INCLUDE (TenantId, Status);

            IF OBJECT_ID(N'Cargo.VehicleDrivers', N'U') IS NULL
                -- A name and a phone, not a row in Drivers: no login, no licence, and not counted in the plan.
                -- No foreign key to Vehicles: a vehicle moved to another company must not take this row along or be held by it.
                CREATE TABLE Cargo.VehicleDrivers (
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    Name NVARCHAR(150) NULL,
                    Phone NVARCHAR(30) NULL,
                    UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_VehicleDrivers_UpdatedAt DEFAULT SYSUTCDATETIME(),
                    UpdatedBy INT NULL,
                    CONSTRAINT PK_Cargo_VehicleDrivers PRIMARY KEY (TenantId, VehicleId),
                    CONSTRAINT FK_Cargo_VehicleDrivers_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
            """);

        foreach (var (code, desc) in Permissions)
        {
            await Run("""
                IF OBJECT_ID(N'dbo.Permissions', N'U') IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
                    INSERT INTO Permissions (ModuleName, PermissionCode, Description) VALUES (N'CargoTransport', @Code, @Desc);
                """, new { Code = code, Desc = desc });
        }

        // Same soft mapping the other cargo permissions have, so the role editor shows them with the module.
        await Run("""
            IF COL_LENGTH(N'dbo.Permissions', N'ModuleKey') IS NOT NULL
                UPDATE Permissions SET ModuleKey = @Module WHERE PermissionCode IN @Codes AND (ModuleKey IS NULL OR ModuleKey = N'');
            """, new { Module = TenantModuleCatalog.CargoClearanceModuleCode, Codes = CargoTransportPermissions.All });

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "SUPER_ADMIN", CargoTransportPermissions.All, cancellationToken);

        // Only companies that already have the module; others get them when it is switched on (ModulePermissionGrants).
        foreach (var role in ModulePermissionGrants.GrantsFor([TenantModuleCatalog.CargoClearanceModuleCode]).Select(g => g.Role).Distinct())
        {
            await Run("""
                IF OBJECT_ID(N'dbo.TenantModules', N'U') IS NOT NULL
                INSERT INTO RolePermissions (RoleId, PermissionId)
                SELECT r.Id, p.Id
                FROM TenantModules tm
                INNER JOIN Modules m ON m.Id = tm.ModuleId AND m.ModuleCode = @Module
                INNER JOIN Roles r ON r.TenantId = tm.TenantId AND r.Code = @Role
                INNER JOIN Permissions p ON p.PermissionCode IN @Codes
                WHERE NOT EXISTS (SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id);
                """, new { Module = TenantModuleCatalog.CargoClearanceModuleCode, Role = role, Codes = CargoTransportPermissions.All });
        }

        await Run("""
            IF OBJECT_ID(N'dbo.PlatformMenus', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.PlatformModules', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM PlatformMenus WHERE Route = N'/cargo')
                INSERT INTO PlatformMenus (
                    ModuleId, ParentId, Name, Route, Icon, PermissionCode, SortOrder, IsActive,
                    DisplayName, Description, Category, Visible, FeatureKey, ModuleKey, IsMobileSupported, UpdatedAt)
                SELECT mod.Id, NULL, N'Bilties', N'/cargo', N'inventory_2', @View, 5, 1,
                       N'Bilties', NULL, N'Logistics', 1, N'cargo-clearance', N'CARGO_CLEARANCE', 1, SYSUTCDATETIME()
                FROM PlatformModules mod
                WHERE mod.ModuleKey = N'cargo-clearance';
            """, new { CargoTransportPermissions.View });

        logger.LogInformation("CargoTransportMigration applied.");
    }
}
