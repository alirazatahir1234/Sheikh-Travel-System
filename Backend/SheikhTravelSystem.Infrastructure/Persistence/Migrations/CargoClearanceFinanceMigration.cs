using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// CargoClear ERP finance &amp; partner settlements: InvoiceLines, CustomerPayments, Partners,
/// ShipmentCharges, VendorBills, and VendorPayments in isolated Cargo schema.
/// </summary>
public static class CargoClearanceFinanceMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'Cargo.InvoiceLines', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.InvoiceLines (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_InvoiceLines PRIMARY KEY,
                    TenantId INT NOT NULL,
                    InvoiceId INT NOT NULL,
                    LineType NVARCHAR(40) NOT NULL CONSTRAINT DF_Cargo_InvLines_Type DEFAULT (N'ServiceRevenue'),
                    Description NVARCHAR(500) NOT NULL,
                    Quantity DECIMAL(18,3) NOT NULL CONSTRAINT DF_Cargo_InvLines_Qty DEFAULT (1),
                    UnitPrice DECIMAL(18,2) NOT NULL,
                    Amount DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_InvLines_Currency DEFAULT (N'PKR'),
                    IsPassThrough BIT NOT NULL CONSTRAINT DF_Cargo_InvLines_PassThrough DEFAULT (0),
                    CONSTRAINT FK_Cargo_InvLines_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_InvLines_Invoices FOREIGN KEY (InvoiceId) REFERENCES Cargo.Invoices(Id)
                );
                CREATE INDEX IX_Cargo_InvLines_Tenant_Invoice
                    ON Cargo.InvoiceLines (TenantId, InvoiceId);
            END

            IF OBJECT_ID(N'Cargo.CustomerPayments', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.CustomerPayments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_CustomerPayments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    InvoiceId INT NOT NULL,
                    ImporterId INT NOT NULL,
                    Amount DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_CustPay_Currency DEFAULT (N'PKR'),
                    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Cargo_CustPay_ExRate DEFAULT (1),
                    PaymentDate DATETIME2 NOT NULL CONSTRAINT DF_Cargo_CustPay_Date DEFAULT (SYSUTCDATETIME()),
                    PaymentMethod NVARCHAR(50) NOT NULL,
                    ReferenceNo NVARCHAR(150) NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_CustPay_Status DEFAULT (N'Completed'),
                    Notes NVARCHAR(500) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_CustPay_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_CustPay_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_CustPay_Invoices FOREIGN KEY (InvoiceId) REFERENCES Cargo.Invoices(Id),
                    CONSTRAINT FK_Cargo_CustPay_Importers FOREIGN KEY (ImporterId) REFERENCES Cargo.Importers(Id),
                    CONSTRAINT CK_Cargo_CustPay_Status CHECK (Status IN (N'Pending', N'Completed', N'Failed', N'Refunded'))
                );
                CREATE INDEX IX_Cargo_CustPay_Tenant_Invoice
                    ON Cargo.CustomerPayments (TenantId, InvoiceId);
            END

            IF OBJECT_ID(N'Cargo.Partners', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.Partners (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_Partners PRIMARY KEY,
                    TenantId INT NOT NULL,
                    PartnerCode NVARCHAR(30) NOT NULL,
                    Name NVARCHAR(200) NOT NULL,
                    PartnerType NVARCHAR(50) NOT NULL,
                    ContactPerson NVARCHAR(150) NULL,
                    Phone NVARCHAR(30) NULL,
                    Email NVARCHAR(150) NULL,
                    City NVARCHAR(100) NULL,
                    Country NVARCHAR(100) NOT NULL CONSTRAINT DF_Cargo_Partners_Country DEFAULT (N'Pakistan'),
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Partners_Currency DEFAULT (N'PKR'),
                    IsActive BIT NOT NULL CONSTRAINT DF_Cargo_Partners_IsActive DEFAULT (1),
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_Partners_IsDeleted DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Partners_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT UQ_Cargo_Partners_Tenant_Code UNIQUE (TenantId, PartnerCode),
                    CONSTRAINT FK_Cargo_Partners_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
                CREATE INDEX IX_Cargo_Partners_Tenant_Active
                    ON Cargo.Partners (TenantId, IsActive) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Cargo.ShipmentCharges', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.ShipmentCharges (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_ShipmentCharges PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ShipmentId INT NOT NULL,
                    PartnerId INT NULL,
                    ChargeCategory NVARCHAR(50) NOT NULL,
                    Description NVARCHAR(400) NOT NULL,
                    CostAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Charges_Cost DEFAULT (0),
                    BillableAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_Charges_Billable DEFAULT (0),
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_Charges_Currency DEFAULT (N'PKR'),
                    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Cargo_Charges_ExRate DEFAULT (1),
                    IsPassThrough BIT NOT NULL CONSTRAINT DF_Cargo_Charges_PassThrough DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_Charges_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_Charges_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_Charges_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT FK_Cargo_Charges_Partners FOREIGN KEY (PartnerId) REFERENCES Cargo.Partners(Id)
                );
                CREATE INDEX IX_Cargo_Charges_Tenant_Shipment
                    ON Cargo.ShipmentCharges (TenantId, ShipmentId);
            END

            IF OBJECT_ID(N'Cargo.VendorBills', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.VendorBills (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_VendorBills PRIMARY KEY,
                    TenantId INT NOT NULL,
                    PartnerId INT NOT NULL,
                    ShipmentId INT NULL,
                    BillNumber NVARCHAR(60) NOT NULL,
                    BillDate DATE NOT NULL,
                    DueDate DATE NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_VBills_Currency DEFAULT (N'PKR'),
                    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Cargo_VBills_ExRate DEFAULT (1),
                    TotalAmount DECIMAL(18,2) NOT NULL,
                    PaidAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cargo_VBills_Paid DEFAULT (0),
                    BalanceAmount DECIMAL(18,2) NOT NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_VBills_Status DEFAULT (N'Unpaid'),
                    Notes NVARCHAR(1000) NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_Cargo_VBills_IsDeleted DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_VBills_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT UQ_Cargo_VBills_Tenant_No UNIQUE (TenantId, BillNumber),
                    CONSTRAINT FK_Cargo_VBills_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_VBills_Partners FOREIGN KEY (PartnerId) REFERENCES Cargo.Partners(Id),
                    CONSTRAINT FK_Cargo_VBills_Shipments FOREIGN KEY (ShipmentId) REFERENCES Cargo.Shipments(Id),
                    CONSTRAINT CK_Cargo_VBills_Status CHECK (Status IN (N'Unpaid', N'PartiallyPaid', N'Paid', N'Void'))
                );
                CREATE INDEX IX_Cargo_VBills_Tenant_Partner
                    ON Cargo.VendorBills (TenantId, PartnerId, Status) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'Cargo.VendorPayments', N'U') IS NULL
            BEGIN
                CREATE TABLE Cargo.VendorPayments (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Cargo_VendorPayments PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VendorBillId INT NOT NULL,
                    PartnerId INT NOT NULL,
                    Amount DECIMAL(18,2) NOT NULL,
                    CurrencyCode NVARCHAR(10) NOT NULL CONSTRAINT DF_Cargo_VPay_Currency DEFAULT (N'PKR'),
                    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Cargo_VPay_ExRate DEFAULT (1),
                    PaymentDate DATETIME2 NOT NULL CONSTRAINT DF_Cargo_VPay_Date DEFAULT (SYSUTCDATETIME()),
                    PaymentMethod NVARCHAR(50) NOT NULL,
                    ReferenceNo NVARCHAR(150) NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Cargo_VPay_Status DEFAULT (N'Completed'),
                    Notes NVARCHAR(500) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Cargo_VPay_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedBy INT NULL,
                    CONSTRAINT FK_Cargo_VPay_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT FK_Cargo_VPay_Bills FOREIGN KEY (VendorBillId) REFERENCES Cargo.VendorBills(Id),
                    CONSTRAINT FK_Cargo_VPay_Partners FOREIGN KEY (PartnerId) REFERENCES Cargo.Partners(Id),
                    CONSTRAINT CK_Cargo_VPay_Status CHECK (Status IN (N'Pending', N'Completed', N'Failed', N'Refunded'))
                );
                CREATE INDEX IX_Cargo_VPay_Tenant_Bill
                    ON Cargo.VendorPayments (TenantId, VendorBillId);
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("CargoClearanceFinanceMigration applied.");
    }
}
