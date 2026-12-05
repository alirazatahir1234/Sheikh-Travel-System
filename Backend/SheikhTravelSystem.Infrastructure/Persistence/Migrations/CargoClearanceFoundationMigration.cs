using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// CargoClear ERP foundation: isolated Cargo schema, sequence allocator table, core shipment/importer tables,
/// CARGO_CLEARANCE module registration, Cargo.* permissions, and primary ERP menus.
/// </summary>
public static class CargoClearanceFoundationMigration
{
    private static readonly (string Module, string Code, string Desc)[] Permissions =
    [
        ("CargoClearance", CargoClearancePermissions.View, "View cargo shipments, importers, documents, and tracking"),
        ("CargoClearance", CargoClearancePermissions.Manage, "Create and manage cargo bookings, importers, packages, and follow-ups"),
        ("CargoClearance", CargoClearancePermissions.DocumentsManage, "Upload, verify, and reject import shipment documents"),
        ("CargoClearance", CargoClearancePermissions.CustomsManage, "Manage customs declarations, assessments, and release orders"),
        ("CargoClearance", CargoClearancePermissions.FinanceView, "View cargo invoices, duties, and payment summaries"),
        ("CargoClearance", CargoClearancePermissions.FinanceManage, "Create cargo invoices and record duty or customer payments"),
        ("CargoClearance", CargoClearancePermissions.PiiView, "View unmasked importer CNIC and sensitive identity fields"),
    ];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'Cargo')
                EXEC(N'CREATE SCHEMA [Cargo]');
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'Cargo.NumberSequences', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.NumberSequences (
                    TenantId INT NOT NULL,
                    SequenceKey NVARCHAR(40) NOT NULL,
                    NextValue INT NOT NULL,
                    CONSTRAINT PK_Cargo_NumberSequences PRIMARY KEY (TenantId, SequenceKey),
                    CONSTRAINT FK_Cargo_NumberSequences_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
            END

            IF OBJECT_ID(N'Cargo.Importers', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Importers (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Importers PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ImporterCode NVARCHAR(30) NOT NULL,
                    CompanyName NVARCHAR(200) NOT NULL,
                    ContactPerson NVARCHAR(150) NULL,
                    NTN NVARCHAR(30) NULL,
                    STRN NVARCHAR(30) NULL,
                    CNIC NVARCHAR(20) NULL,
                    Email NVARCHAR(150) NULL,
                    Mobile NVARCHAR(30) NULL,
                    WhatsApp NVARCHAR(30) NULL,
                    Address NVARCHAR(500) NULL,
                    City NVARCHAR(100) NULL,
                    Country NVARCHAR(100) NOT NULL CONSTRAINT DF_Cargo_Importers_Country DEFAULT (N'Pakistan'),
                    CustomerType NVARCHAR(30) NOT NULL CONSTRAINT DF_Cargo_Importers_Type DEFAULT (N'Company'),
                    CreditLimit DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Importers_CreditLimit DEFAULT (0),
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Importers_Currency DEFAULT (N'PKR'),
                    PaymentTermsDays INT NOT NULL CONSTRAINT DF_Cargo_Importers_Terms DEFAULT (0),
                    IsActive BIT NOT NULL CONSTRAINT DF_Cargo_Importers_IsActive DEFAULT (1),
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Importers_IsDeleted DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Importers_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy INT NULL,
                    CONSTRAINT UQ_Cargo_Importers_Tenant_Code UNIQUE (TenantId, ImporterCode),
                    CONSTRAINT FK_Cargo_Importers_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_Cargo_Importers_Type CHECK (CustomerType IN (N'Individual', N'Company'))
                );
                EXEC(N'CREATE INDEX IX_Cargo_Importers_Tenant_Active ON Cargo.Importers (TenantId, IsActive) WHERE IsDeleted = 0;');
            END

            IF OBJECT_ID(N'Cargo.Shipments', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Shipments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Shipments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentNo NVARCHAR(40) NOT NULL,
                    ImporterId INT NOT NULL,
                    BranchId INT NULL,
                    TransportMode NVARCHAR(20) NOT NULL,
                    CargoDescription NVARCHAR(1000) NULL,
                    OriginCountry NVARCHAR(100) NULL,
                    OriginCity NVARCHAR(100) NULL,
                    DestinationCity NVARCHAR(100) NOT NULL,
                    AwbNumber NVARCHAR(60) NULL,
                    BlNumber NVARCHAR(60) NULL,
                    RoadConsignmentNo NVARCHAR(60) NULL,
                    FreightPartnerName NVARCHAR(200) NULL,
                    GrossWeight DECIMAL(18,3) NULL,
                    NetWeight DECIMAL(18,3) NULL,
                    VolumeCbm DECIMAL(18,3) NULL,
                    PackageCount INT NOT NULL CONSTRAINT DF_Cargo_Shipments_PkgCount DEFAULT (0),
                    BookingDate DATE NOT NULL,
                    EstimatedArrival DATETIME2 NULL,
                    ActualArrival DATETIME2 NULL,
                    Status NVARCHAR(40) NOT NULL CONSTRAINT DF_Cargo_Shipments_Status DEFAULT (N'Draft'),
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Shipments_Currency DEFAULT (N'PKR'),
                    AssignedAgentUserId INT NULL,
                    Notes NVARCHAR(2000) NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Shipments_IsDeleted DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Shipments_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy INT NULL,
                    RowVersion ROWVERSION NOT NULL,
                    CONSTRAINT UQ_Cargo_Shipments_Tenant_No UNIQUE (TenantId, ShipmentNo),
                    CONSTRAINT FK_Cargo_Shipments_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Shipments_Importers FOREIGN KEY (ImporterId) REFERENCES Cargo.Importers(Id),
                    CONSTRAINT CK_Cargo_Shipments_TransportMode CHECK (TransportMode IN (N'Air', N'Sea', N'Road')),
                    CONSTRAINT CK_Cargo_Shipments_Status CHECK (Status IN (
                        N'Draft', N'BookingConfirmed', N'DocumentsPending', N'DocumentsVerified',
                        N'InTransit', N'Arrived', N'UnderAssessment', N'DutyPending',
                        N'Examination', N'CustomsApproved', N'CargoReleased', N'DeliveryPending',
                        N'OutForDelivery', N'Delivered', N'OnHold', N'Cancelled'
                    ))
                );
                CREATE INDEX IX_Cargo_Shipments_Tenant_Status
                    ON Cargo.Shipments (TenantId, Status, BookingDate DESC) WHERE IsDeleted = 0;
                CREATE INDEX IX_Cargo_Shipments_Tenant_Importer
                    ON Cargo.Shipments (TenantId, ImporterId, BookingDate DESC) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Cargo.CargoPackages', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.CargoPackages (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Packages PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    PackageType NVARCHAR(50) NOT NULL,
                    Quantity INT NOT NULL CONSTRAINT DF_Cargo_Packages_Qty DEFAULT (1),
                    WeightKg DECIMAL(18,3) NULL,
                    VolumeCbm DECIMAL(18,3) NULL,
                    MarksAndNumbers NVARCHAR(200) NULL,
                    Description NVARCHAR(500) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Packages_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT FK_Cargo_Packages_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Packages_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id)
                );
                CREATE INDEX IX_Cargo_Packages_Tenant_Shipment
                    ON Cargo.CargoPackages (TenantId, ShipmentId);
            END

            IF OBJECT_ID(N'Cargo.ShipmentTracking', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ShipmentTracking (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ShipmentTracking PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    PreviousStatus NVARCHAR(40) NULL,
                    NewStatus NVARCHAR(40) NOT NULL,
                    Remarks NVARCHAR(1000) NULL,
                    Location NVARCHAR(200) NULL,
                    Source NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_Tracking_Source DEFAULT (N'Web'),
                    EventDate DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Tracking_EventDate DEFAULT (SYSUTCDATETIME()),
                    UpdatedBy INT NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Tracking_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT FK_Cargo_Tracking_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Tracking_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_Tracking_Source CHECK (Source IN (N'Web', N'Mobile', N'System'))
                );
                CREATE INDEX IX_Cargo_Tracking_Tenant_Shipment
                    ON Cargo.ShipmentTracking (TenantId, ShipmentId, EventDate DESC);
            END

            IF OBJECT_ID(N'Cargo.ShipmentDocuments', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ShipmentDocuments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ShipmentDocuments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    DocumentType NVARCHAR(60) NOT NULL,
                    FileName NVARCHAR(260) NOT NULL,
                    StorageKey NVARCHAR(500) NOT NULL,
                    MimeType NVARCHAR(100) NULL,
                    SizeBytes BIGINT NOT NULL CONSTRAINT DF_Cargo_Docs_Size DEFAULT (0),
                    VerificationStatus NVARCHAR(30) NOT NULL CONSTRAINT DF_Cargo_Docs_Status DEFAULT (N'Uploaded'),
                    RejectionRemarks NVARCHAR(500) NULL,
                    ExpiryDate DATE NULL,
                    UploadedBy INT NULL,
                    VerifiedBy INT NULL,
                    VerifiedAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Docs_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Docs_IsDeleted DEFAULT (0),
                    CONSTRAINT FK_Cargo_Docs_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Docs_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_Docs_Status CHECK (VerificationStatus IN (N'Uploaded', N'UnderReview', N'Verified', N'Rejected', N'Superseded'))
                );
                CREATE INDEX IX_Cargo_Docs_Tenant_Shipment
                    ON Cargo.ShipmentDocuments (TenantId, ShipmentId) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Cargo.FollowUpTasks', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.FollowUpTasks (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_FollowUpTasks PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    TaskTitle NVARCHAR(200) NOT NULL,
                    TargetParty NVARCHAR(40) NOT NULL CONSTRAINT DF_Cargo_Tasks_Party DEFAULT (N'Importer'),
                    AssignedToUserId INT NULL,
                    Priority NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_Tasks_Priority DEFAULT (N'Medium'),
                    DueDate DATETIME2 NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Cargo_Tasks_Status DEFAULT (N'Open'),
                    Remarks NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Tasks_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CompletedAt DATETIME2 NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Tasks_IsDeleted DEFAULT (0),
                    CONSTRAINT FK_Cargo_Tasks_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Tasks_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_Tasks_Priority CHECK (Priority IN (N'Low', N'Medium', N'High', N'Urgent')),
                    CONSTRAINT CK_Cargo_Tasks_Status CHECK (Status IN (N'Open', N'InProgress', N'Completed', N'Cancelled'))
                );
                CREATE INDEX IX_Cargo_Tasks_Tenant_Status
                    ON Cargo.FollowUpTasks (TenantId, Status, DueDate) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Cargo.Invoices', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Invoices (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Invoices PRIMARY KEY,
                    TenantId INT NOT NULL,
                    InvoiceNo NVARCHAR(40) NOT NULL,
                    ShipmentId INT NOT NULL,
                    ImporterId INT NOT NULL,
                    InvoiceType NVARCHAR(40) NOT NULL CONSTRAINT DF_Cargo_Invoices_Type DEFAULT (N'ServiceInvoice'),
                    InvoiceDate DATE NOT NULL,
                    DueDate DATE NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Invoices_Currency DEFAULT (N'PKR'),
                    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Cargo_Invoices_ExRate DEFAULT (1),
                    SubTotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Invoices_SubTotal DEFAULT (0),
                    TaxAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Invoices_Tax DEFAULT (0),
                    DiscountAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Invoices_Discount DEFAULT (0),
                    TotalAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Invoices_Total DEFAULT (0),
                    PaidAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Invoices_Paid DEFAULT (0),
                    BalanceAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Invoices_Balance DEFAULT (0),
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_Invoices_Status DEFAULT (N'Unpaid'),
                    Notes NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Invoices_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    UpdatedAt DATETIME2 NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Invoices_IsDeleted DEFAULT (0),
                    CONSTRAINT UQ_Cargo_Invoices_Tenant_No UNIQUE (TenantId, InvoiceNo),
                    CONSTRAINT FK_Cargo_Invoices_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Invoices_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT FK_Cargo_Invoices_Importers FOREIGN KEY (ImporterId) REFERENCES Cargo.Importers(Id),
                    CONSTRAINT CK_Cargo_Invoices_Status CHECK (Status IN (N'Unpaid', N'PartiallyPaid', N'Paid', N'Overdue', N'Void'))
                );
                CREATE INDEX IX_Cargo_Invoices_Tenant_Status
                    ON Cargo.Invoices (TenantId, Status, DueDate) WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.Modules', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM Modules WHERE ModuleCode = N'CARGO_CLEARANCE')
                    INSERT INTO Modules (ModuleCode, ModuleName, DisplayName, Description, Category, Icon, Route, SortOrder,
                        DependenciesJson, Visible, IsMobileSupported, IsAISupported, IsGPSSupported, Status, LegacyKeysJson)
                    VALUES (N'CARGO_CLEARANCE', N'CargoClear ERP', N'Cargo & Customs',
                        N'Cargo booking, customs clearance, duty & tax, release and delivery',
                        N'Logistics', N'local_shipping', N'/cargo-clearance', 56,
                        N'["DASHBOARD"]', 1, 1, 1, 0, N'Active', N'["cargo-clearance"]');
                ELSE
                    UPDATE Modules SET
                        ModuleName = N'CargoClear ERP', DisplayName = N'Cargo & Customs',
                        Route = N'/cargo-clearance', Status = N'Active', IsAISupported = 1, LegacyKeysJson = N'["cargo-clearance"]'
                    WHERE ModuleCode = N'CARGO_CLEARANCE';
            END
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.FeatureDefinitions', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM FeatureDefinitions WHERE FeatureKey = N'cargo-clearance')
                    INSERT INTO FeatureDefinitions (
                        FeatureKey, ModuleKey, Name, Description, SortOrder, IsActive,
                        DisplayName, Category, Icon, Route, Visible, Status)
                    VALUES (
                        N'cargo-clearance', N'CARGO_CLEARANCE', N'CargoClear ERP',
                        N'Cargo booking, customs clearance, duty & tax, release and delivery',
                        56, 1, N'Cargo & Customs', N'Logistics', N'local_shipping', N'/cargo-clearance', 1, N'ModuleLegacy');
            END
            """, cancellationToken: cancellationToken));

        foreach (var (module, code, desc) in Permissions)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
                AND NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
                INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                VALUES (@Module, @Code, @Desc);
                """, new { Module = module, Code = code, Desc = desc },
                cancellationToken: cancellationToken));
        }

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "SUPER_ADMIN", CargoClearancePermissions.All, cancellationToken);
        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "TENANT_ADMIN", CargoClearancePermissions.All, cancellationToken);
        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "OWNER", CargoClearancePermissions.All, cancellationToken);

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformMenus'
            ) AND EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformModules'
            ) THEN 1 ELSE 0 END
            """, cancellationToken: cancellationToken)) == 1)
        {
            const string platformModuleKey = "cargo-clearance";
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM PlatformModules WHERE ModuleKey = @ModuleKey)
                BEGIN
                    INSERT INTO PlatformModules (Name, ModuleKey, Icon, SortOrder, IsCollapsible,
                        DisplayName, Description, Visible)
                    VALUES (N'Cargo & Customs', @ModuleKey, N'local_shipping', 36, 1,
                        N'Cargo & Customs', N'Cargo booking, customs clearance, and delivery', 1);
                END
                """, new { ModuleKey = platformModuleKey }, cancellationToken: cancellationToken));

            var menus = new (string Name, string Route, string Icon, string Perm, int Sort, string Display)[]
            {
                ("Cargo Dashboard", "/cargo-clearance", "dashboard", CargoClearancePermissions.View, 10, "Cargo Dashboard"),
                ("Importers", "/cargo-clearance/importers", "groups", CargoClearancePermissions.View, 20, "Importers"),
                ("Shipments", "/cargo-clearance/shipments", "local_shipping", CargoClearancePermissions.View, 30, "Shipments"),
                ("Follow-ups", "/cargo-clearance/follow-ups", "task_alt", CargoClearancePermissions.View, 40, "Follow-ups"),
            };

            foreach (var m in menus)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    IF NOT EXISTS (SELECT 1 FROM PlatformMenus WHERE Route = @Route)
                    INSERT INTO PlatformMenus (
                        ModuleId, ParentId, Name, Route, Icon, PermissionCode, SortOrder, IsActive,
                        DisplayName, Description, Category, Visible, FeatureKey, ModuleKey,
                        IsMobileSupported, UpdatedAt)
                    SELECT mod.Id, NULL, @Name, @Route, @Icon, @Perm, @Sort, 1,
                           @Display, NULL, N'Logistics', 1, N'cargo-clearance', N'CARGO_CLEARANCE', 1, SYSUTCDATETIME()
                    FROM PlatformModules mod
                    WHERE mod.ModuleKey = @PlatformModule;
                    """,
                    new
                    {
                        PlatformModule = platformModuleKey,
                        m.Name,
                        m.Route,
                        m.Icon,
                        m.Perm,
                        m.Sort,
                        m.Display
                    },
                    cancellationToken: cancellationToken));
            }
        }

        logger.LogInformation("CargoClearanceFoundationMigration applied.");
    }
}
