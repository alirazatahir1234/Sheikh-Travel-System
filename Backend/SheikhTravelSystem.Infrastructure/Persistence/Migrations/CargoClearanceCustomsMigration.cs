using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Isolated Customs schema tables for Declarations, Items, Assessments, AssessmentLines,
/// Duty Payments, Examinations, Queries, and Release Orders, plus Cargo.NumberSequences ensure.
/// </summary>
public static class CargoClearanceCustomsMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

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

            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'Customs')
                EXEC(N'CREATE SCHEMA [Customs]');
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'Customs.Declarations', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.Declarations (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_Declarations PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    DeclarationType NVARCHAR(10) NOT NULL CONSTRAINT DF_Customs_Decl_Type DEFAULT (N'GD'),
                    GdNumber NVARCHAR(60) NOT NULL,
                    GdDate DATE NOT NULL,
                    CustomsStation NVARCHAR(150) NOT NULL,
                    Collectorate NVARCHAR(150) NULL,
                    CustomsChannel NVARCHAR(20) NOT NULL CONSTRAINT DF_Customs_Decl_Channel DEFAULT (N'Yellow'),
                    PswReference NVARCHAR(80) NULL,
                    ClearingAgentUserId INT NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Customs_Decl_Status DEFAULT (N'Filed'),
                    Remarks NVARCHAR(1000) NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Customs_Decl_IsDeleted DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Decl_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy INT NULL,
                    CONSTRAINT UQ_Customs_Declarations_Tenant_Gd UNIQUE (TenantId, GdNumber),
                    CONSTRAINT FK_Customs_Declarations_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Declarations_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Customs_Decl_Channel CHECK (CustomsChannel IN (N'Green', N'Yellow', N'Red')),
                    CONSTRAINT CK_Customs_Decl_Status CHECK (Status IN (N'Draft', N'Filed', N'Assessed', N'Examination', N'Approved', N'Released', N'Cancelled'))
                );
                CREATE INDEX IX_Customs_Declarations_Tenant_Shipment
                    ON Customs.Declarations (TenantId, ShipmentId) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Customs.DeclarationItems', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.DeclarationItems (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_DeclarationItems PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DeclarationId INT NOT NULL,
                    HsCode NVARCHAR(30) NOT NULL,
                    Description NVARCHAR(500) NOT NULL,
                    Quantity DECIMAL(18,3) NOT NULL,
                    UnitOfMeasure NVARCHAR(30) NOT NULL CONSTRAINT DF_Customs_Items_Uom DEFAULT (N'PCS'),
                    CustomsValue DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Customs_Items_Currency DEFAULT (N'USD'),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Items_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT FK_Customs_Items_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Items_Decl FOREIGN KEY (DeclarationId) REFERENCES Customs.Declarations(Id)
                );
                CREATE INDEX IX_Customs_Items_Tenant_Decl
                    ON Customs.DeclarationItems (TenantId, DeclarationId);
            END

            IF OBJECT_ID(N'Customs.Assessments', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.Assessments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_Assessments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DeclarationId INT NOT NULL,
                    AssessmentReference NVARCHAR(80) NULL,
                    AssessmentDate DATE NOT NULL,
                    TotalAssessedAmount DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Customs_Assess_Currency DEFAULT (N'PKR'),
                    IsEstimated BIT NOT NULL CONSTRAINT DF_Customs_Assess_IsEstimated DEFAULT (0),
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Customs_Assess_Status DEFAULT (N'Assessed'),
                    Notes NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Assess_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Customs_Assess_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Assess_Decl FOREIGN KEY (DeclarationId) REFERENCES Customs.Declarations(Id),
                    CONSTRAINT CK_Customs_Assess_Status CHECK (Status IN (N'Estimated', N'Assessed', N'PartiallyPaid', N'Paid', N'Adjusted'))
                );
                CREATE INDEX IX_Customs_Assess_Tenant_Decl
                    ON Customs.Assessments (TenantId, DeclarationId);
            END

            IF OBJECT_ID(N'Customs.AssessmentLines', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.AssessmentLines (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_AssessmentLines PRIMARY KEY,
                    TenantId INT NOT NULL,
                    AssessmentId INT NOT NULL,
                    TaxType NVARCHAR(50) NOT NULL,
                    RatePercent DECIMAL(9,4) NOT NULL CONSTRAINT DF_Customs_Lines_Rate DEFAULT (0),
                    TaxableBase DECIMAL(18,2) NOT NULL CONSTRAINT DF_Customs_Lines_Base DEFAULT (0),
                    Amount DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Customs_Lines_Currency DEFAULT (N'PKR'),
                    CONSTRAINT FK_Customs_Lines_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Lines_Assess FOREIGN KEY (AssessmentId) REFERENCES Customs.Assessments(Id)
                );
                CREATE INDEX IX_Customs_Lines_Tenant_Assess
                    ON Customs.AssessmentLines (TenantId, AssessmentId);
            END

            IF OBJECT_ID(N'Customs.Payments', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.Payments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_Payments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    AssessmentId INT NOT NULL,
                    Amount DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Customs_Pay_Currency DEFAULT (N'PKR'),
                    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Customs_Pay_ExRate DEFAULT (1),
                    PaymentDate DATETIME2 NOT NULL CONSTRAINT DF_Customs_Pay_Date DEFAULT (SYSUTCDATETIME()),
                    PaymentMethod NVARCHAR(50) NOT NULL,
                    PaymentReference NVARCHAR(150) NULL,
                    ReceiptStorageKey NVARCHAR(500) NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Customs_Pay_Status DEFAULT (N'Completed'),
                    VerifiedBy INT NULL,
                    VerifiedAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Pay_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Customs_Pay_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Pay_Assess FOREIGN KEY (AssessmentId) REFERENCES Customs.Assessments(Id),
                    CONSTRAINT CK_Customs_Pay_Status CHECK (Status IN (N'Pending', N'Completed', N'Failed', N'Refunded'))
                );
                CREATE INDEX IX_Customs_Pay_Tenant_Assess
                    ON Customs.Payments (TenantId, AssessmentId);
            END

            IF OBJECT_ID(N'Customs.Examinations', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.Examinations (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_Examinations PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DeclarationId INT NOT NULL,
                    ExaminationDate DATETIME2 NOT NULL CONSTRAINT DF_Customs_Exam_Date DEFAULT (SYSUTCDATETIME()),
                    OfficerName NVARCHAR(150) NULL,
                    Findings NVARCHAR(1500) NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Customs_Exam_Status DEFAULT (N'Pending'),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Exam_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Customs_Exam_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Exam_Decl FOREIGN KEY (DeclarationId) REFERENCES Customs.Declarations(Id),
                    CONSTRAINT CK_Customs_Exam_Status CHECK (Status IN (N'Pending', N'InProgress', N'Completed', N'Objection'))
                );
                CREATE INDEX IX_Customs_Exam_Tenant_Decl
                    ON Customs.Examinations (TenantId, DeclarationId);
            END

            IF OBJECT_ID(N'Customs.Queries', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.Queries (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_Queries PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DeclarationId INT NOT NULL,
                    QueryText NVARCHAR(1500) NOT NULL,
                    ResponseText NVARCHAR(1500) NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_Customs_Queries_Status DEFAULT (N'Open'),
                    RaisedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Queries_RaisedAt DEFAULT (SYSUTCDATETIME()),
                    ResolvedAt DATETIME2 NULL,
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Customs_Queries_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Queries_Decl FOREIGN KEY (DeclarationId) REFERENCES Customs.Declarations(Id),
                    CONSTRAINT CK_Customs_Queries_Status CHECK (Status IN (N'Open', N'Responded', N'Resolved'))
                );
                CREATE INDEX IX_Customs_Queries_Tenant_Decl
                    ON Customs.Queries (TenantId, DeclarationId);
            END

            IF OBJECT_ID(N'Customs.Releases', N'U') IS NULL
            BEGIN
                CREATE TABLE Customs.Releases (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customs_Releases PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DeclarationId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    ReleaseReference NVARCHAR(100) NOT NULL,
                    GatePassNo NVARCHAR(100) NULL,
                    ReleaseDate DATETIME2 NOT NULL CONSTRAINT DF_Customs_Rel_Date DEFAULT (SYSUTCDATETIME()),
                    Remarks NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Customs_Rel_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT UQ_Customs_Releases_Tenant_Decl UNIQUE (TenantId, DeclarationId),
                    CONSTRAINT FK_Customs_Rel_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Customs_Rel_Decl FOREIGN KEY (DeclarationId) REFERENCES Customs.Declarations(Id),
                    CONSTRAINT FK_Customs_Rel_Shipment FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id)
                );
                CREATE INDEX IX_Customs_Releases_Tenant_Shipment
                    ON Customs.Releases (TenantId, ShipmentId);
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("CargoClearanceCustomsMigration applied.");
    }
}
