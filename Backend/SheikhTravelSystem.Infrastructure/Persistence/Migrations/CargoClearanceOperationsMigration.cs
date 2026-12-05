using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// CargoClear ERP operations, compliance &amp; configuration: Deliveries, WarehouseReceipts,
/// DemurrageRecords, DocumentOcrResults, PswAuthorizations, NotificationRules, ExchangeRates,
/// ChargeCategories, and ERP navigation menus.
/// </summary>
public static class CargoClearanceOperationsMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'Cargo.Deliveries', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Deliveries (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Deliveries PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    DeliveryAddress NVARCHAR(500) NOT NULL,
                    City NVARCHAR(100) NULL,
                    VehicleNo NVARCHAR(50) NULL,
                    DriverName NVARCHAR(150) NULL,
                    DriverPhone NVARCHAR(30) NULL,
                    ScheduledDate DATETIME2 NULL,
                    DispatchedAt DATETIME2 NULL,
                    DeliveredAt DATETIME2 NULL,
                    ReceivedBy NVARCHAR(150) NULL,
                    SignatureStorageKey NVARCHAR(500) NULL,
                    PhotoStorageKey NVARCHAR(500) NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Cargo_Deliveries_Status DEFAULT (N'Scheduled'),
                    Remarks NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Deliveries_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_Deliveries_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Deliveries_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_Deliveries_Status CHECK (Status IN (N'Pending', N'Scheduled', N'Dispatched', N'Delivered', N'Failed'))
                );
                CREATE INDEX IX_Cargo_Deliveries_Tenant_Shipment
                    ON Cargo.Deliveries (TenantId, ShipmentId);
            END

            IF OBJECT_ID(N'Cargo.WarehouseReceipts', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.WarehouseReceipts (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_WarehouseReceipts PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    WarehouseName NVARCHAR(150) NOT NULL,
                    StorageLocation NVARCHAR(100) NULL,
                    ReceivedPackages INT NOT NULL CONSTRAINT DF_Cargo_Wh_Received DEFAULT (0),
                    DamagedPackages INT NOT NULL CONSTRAINT DF_Cargo_Wh_Damaged DEFAULT (0),
                    ShortPackages INT NOT NULL CONSTRAINT DF_Cargo_Wh_Short DEFAULT (0),
                    ConditionNotes NVARCHAR(500) NULL,
                    HandedOverTo NVARCHAR(150) NULL,
                    HandedOverAt DATETIME2 NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Cargo_Wh_Status DEFAULT (N'Received'),
                    ReceivedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Wh_ReceivedAt DEFAULT (SYSUTCDATETIME()),
                    ReceivedBy INT NULL,
                    CONSTRAINT FK_Cargo_Wh_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Wh_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_Wh_Status CHECK (Status IN (N'Received', N'Stored', N'HandedOver', N'Dispatched'))
                );
                CREATE INDEX IX_Cargo_Wh_Tenant_Shipment
                    ON Cargo.WarehouseReceipts (TenantId, ShipmentId);
            END

            IF OBJECT_ID(N'Cargo.DemurrageRecords', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.DemurrageRecords (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_DemurrageRecords PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    PortOrAirport NVARCHAR(150) NOT NULL,
                    FreeDays INT NOT NULL CONSTRAINT DF_Cargo_Demurrage_FreeDays DEFAULT (3),
                    ArrivedAt DATETIME2 NOT NULL,
                    FreeDaysExpiry DATETIME2 NOT NULL,
                    DailyRate DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Demurrage_Currency DEFAULT (N'PKR'),
                    AccruedAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Demurrage_Accrued DEFAULT (0),
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_Demurrage_Status DEFAULT (N'Active'),
                    Remarks NVARCHAR(500) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Demurrage_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_Demurrage_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Demurrage_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_Demurrage_Status CHECK (Status IN (N'Active', N'Settled', N'Waived'))
                );
                CREATE INDEX IX_Cargo_Demurrage_Tenant_Status
                    ON Cargo.DemurrageRecords (TenantId, Status, FreeDaysExpiry);
            END

            IF OBJECT_ID(N'Cargo.DocumentOcrResults', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.DocumentOcrResults (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_DocumentOcrResults PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DocumentId INT NOT NULL,
                    InvoiceNumber NVARCHAR(80) NULL,
                    SupplierName NVARCHAR(200) NULL,
                    ItemDescription NVARCHAR(1000) NULL,
                    Quantity DECIMAL(18,3) NULL,
                    TotalValue DECIMAL(18,2) NULL,
                    CurrencyCode NVARCHAR(10) NULL,
                    SuggestedHsCode NVARCHAR(30) NULL,
                    RequiresHumanVerification BIT NOT NULL CONSTRAINT DF_Cargo_Ocr_Verify DEFAULT (1),
                    ExtractedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Ocr_ExtractedAt DEFAULT (SYSUTCDATETIME()),
                    VerifiedBy INT NULL,
                    VerifiedAt DATETIME2 NULL,
                    CONSTRAINT FK_Cargo_Ocr_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Ocr_Docs FOREIGN KEY (DocumentId) REFERENCES Cargo.ShipmentDocuments(Id)
                );
                CREATE INDEX IX_Cargo_Ocr_Tenant_Doc
                    ON Cargo.DocumentOcrResults (TenantId, DocumentId);
            END

            IF OBJECT_ID(N'Cargo.PswAuthorizations', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.PswAuthorizations (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_PswAuth PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ImporterId INT NOT NULL,
                    PswTraderId NVARCHAR(80) NOT NULL,
                    ClearingAgentNtn NVARCHAR(30) NULL,
                    AuthorizationRef NVARCHAR(100) NOT NULL,
                    ValidFrom DATE NOT NULL,
                    ValidTo DATE NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_PswAuth_Status DEFAULT (N'Active'),
                    Notes NVARCHAR(500) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_PswAuth_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_PswAuth_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_PswAuth_Importers FOREIGN KEY (ImporterId) REFERENCES Cargo.Importers(Id),
                    CONSTRAINT CK_Cargo_PswAuth_Status CHECK (Status IN (N'Pending', N'Active', N'Expired', N'Revoked'))
                );
                CREATE INDEX IX_Cargo_PswAuth_Tenant_Importer
                    ON Cargo.PswAuthorizations (TenantId, ImporterId, Status);
            END

            IF OBJECT_ID(N'Cargo.NotificationRules', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.NotificationRules (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_NotificationRules PRIMARY KEY,
                    TenantId INT NOT NULL,
                    EventCode NVARCHAR(50) NOT NULL,
                    Channel NVARCHAR(20) NOT NULL,
                    RecipientRole NVARCHAR(30) NOT NULL,
                    IsEnabled BIT NOT NULL CONSTRAINT DF_Cargo_NotifRules_Enabled DEFAULT (1),
                    TemplateText NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_NotifRules_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    UpdatedAt DATETIME2 NULL,
                    CONSTRAINT UQ_Cargo_NotifRules_Tenant_Event_Channel UNIQUE (TenantId, EventCode, Channel, RecipientRole),
                    CONSTRAINT FK_Cargo_NotifRules_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_Cargo_NotifRules_Channel CHECK (Channel IN (N'WhatsApp', N'SMS', N'Email', N'Push', N'InApp'))
                );
                CREATE INDEX IX_Cargo_NotifRules_Tenant_Event
                    ON Cargo.NotificationRules (TenantId, EventCode) WHERE IsEnabled = 1;
            END

            IF OBJECT_ID(N'Cargo.ExchangeRates', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ExchangeRates (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ExchangeRates PRIMARY KEY,
                    TenantId INT NOT NULL,
                    FromCurrency NVARCHAR(10) NOT NULL,
                    ToCurrency NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_ExRates_To DEFAULT (N'PKR'),
                    Rate DECIMAL(18,6) NOT NULL,
                    EffectiveDate DATE NOT NULL,
                    IsActive BIT NOT NULL CONSTRAINT DF_Cargo_ExRates_Active DEFAULT (1),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_ExRates_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_ExRates_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_Cargo_ExRates_Rate CHECK (Rate > 0)
                );
                CREATE INDEX IX_Cargo_ExRates_Tenant_Pair
                    ON Cargo.ExchangeRates (TenantId, FromCurrency, ToCurrency, EffectiveDate DESC);
            END

            IF OBJECT_ID(N'Cargo.ChargeCategories', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ChargeCategories (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ChargeCategories PRIMARY KEY,
                    TenantId INT NOT NULL,
                    CategoryCode NVARCHAR(40) NOT NULL,
                    CategoryName NVARCHAR(150) NOT NULL,
                    IsPassThrough BIT NOT NULL CONSTRAINT DF_Cargo_ChargeCat_PassThrough DEFAULT (0),
                    DefaultCurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_ChargeCat_Currency DEFAULT (N'PKR'),
                    IsActive BIT NOT NULL CONSTRAINT DF_Cargo_ChargeCat_Active DEFAULT (1),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_ChargeCat_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT UQ_Cargo_ChargeCat_Tenant_Code UNIQUE (TenantId, CategoryCode),
                    CONSTRAINT FK_Cargo_ChargeCat_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
            END
            """, cancellationToken: cancellationToken));

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformMenus'
            ) AND EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformModules'
            ) THEN 1 ELSE 0 END
            """, cancellationToken: cancellationToken)) == 1)
        {
            var menus = new (string Name, string Route, string Icon, string Perm, int Sort, bool Mobile)[]
            {
                ("Partners & Demurrage", "/cargo-clearance/partners", "handshake", CargoClearancePermissions.View, 45, true),
                ("Warehouse & Tracking", "/cargo-clearance/warehouse", "warehouse", CargoClearancePermissions.View, 48, true),
                ("Cargo Reports", "/cargo-clearance/reports", "bar_chart", CargoClearancePermissions.View, 50, true),
                ("Cargo Settings", "/cargo-clearance/settings", "tune", CargoClearancePermissions.View, 60, false),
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
                           @Name, NULL, N'Logistics', 1, N'cargo-clearance', N'CARGO_CLEARANCE', @Mobile, SYSUTCDATETIME()
                    FROM PlatformModules mod
                    WHERE mod.ModuleKey = N'cargo-clearance';
                    """,
                    new { m.Name, m.Route, m.Icon, m.Perm, m.Sort, Mobile = m.Mobile ? 1 : 0 },
                    cancellationToken: cancellationToken));
            }
        }

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'SchemaMigrationHistory'
            ) THEN 1 ELSE 0 END
            """, cancellationToken: cancellationToken)) == 1)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM SchemaMigrationHistory WHERE MigrationName LIKE N'CargoClearancePhase%Migration';",
                cancellationToken: cancellationToken));
        }

        logger.LogInformation("CargoClearanceOperationsMigration applied.");
    }
}
