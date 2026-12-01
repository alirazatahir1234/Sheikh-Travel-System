using System.Data;
using Dapper;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

public static partial class SubscriptionManagementMigration
{
    private static async Task CreateSchemaAsync(IDbConnection connection, CancellationToken ct)
    {
        // ── Plan versions: a plan is a template, a published version never changes ──────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.SubscriptionPlanVersions', N'U') IS NULL
            CREATE TABLE dbo.SubscriptionPlanVersions (
                Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubscriptionPlanVersions PRIMARY KEY,
                PlanCode NVARCHAR(50) NOT NULL,
                Version INT NOT NULL,
                Status NVARCHAR(20) NOT NULL,
                PricingModel NVARCHAR(20) NOT NULL CONSTRAINT DF_SubPlanVer_PricingModel DEFAULT N'PerUnit',
                CurrencyCode NVARCHAR(10) NOT NULL,
                UnitPriceMonthly DECIMAL(18,2) NOT NULL,
                QuarterlyDiscountPct DECIMAL(5,2) NOT NULL CONSTRAINT DF_SubPlanVer_QDisc DEFAULT (0),
                YearlyDiscountPct DECIMAL(5,2) NOT NULL CONSTRAINT DF_SubPlanVer_YDisc DEFAULT (0),
                OfferMonthly BIT NOT NULL CONSTRAINT DF_SubPlanVer_OfferM DEFAULT (1),
                OfferQuarterly BIT NOT NULL CONSTRAINT DF_SubPlanVer_OfferQ DEFAULT (0),
                OfferYearly BIT NOT NULL CONSTRAINT DF_SubPlanVer_OfferY DEFAULT (1),
                MinUnits INT NOT NULL CONSTRAINT DF_SubPlanVer_MinUnits DEFAULT (1),
                SetupFee DECIMAL(18,2) NOT NULL CONSTRAINT DF_SubPlanVer_SetupFee DEFAULT (0),
                TrialDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Trial DEFAULT (14),
                InvoiceLeadDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Lead DEFAULT (7),
                PaymentTermsDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Terms DEFAULT (14),
                GraceDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Grace DEFAULT (7),
                RestrictDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Restrict DEFAULT (7),
                SuspendedIngestDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Ingest DEFAULT (30),
                RetentionDays INT NOT NULL CONSTRAINT DF_SubPlanVer_Retention DEFAULT (90),
                ReminderDays NVARCHAR(50) NOT NULL CONSTRAINT DF_SubPlanVer_Reminders DEFAULT N'-7,-3,0',
                PlanGroup NVARCHAR(50) NOT NULL CONSTRAINT DF_SubPlanVer_Group DEFAULT N'Standard',
                AllowSelfUpgrade BIT NOT NULL CONSTRAINT DF_SubPlanVer_SelfUp DEFAULT (1),
                AllowSelfDowngrade BIT NOT NULL CONSTRAINT DF_SubPlanVer_SelfDown DEFAULT (0),
                ChangeNotes NVARCHAR(1000) NULL,
                CreatedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_SubPlanVer_Created DEFAULT SYSUTCDATETIME(),
                CreatedByUserId INT NULL,
                UpdatedAtUtc DATETIME2(0) NULL,
                PublishedAtUtc DATETIME2(0) NULL,
                PublishedByUserId INT NULL,
                CONSTRAINT UQ_SubscriptionPlanVersions UNIQUE (PlanCode, Version)
            );

            IF OBJECT_ID(N'dbo.SubscriptionPlanVersionModules', N'U') IS NULL
            CREATE TABLE dbo.SubscriptionPlanVersionModules (
                PlanVersionId INT NOT NULL
                    CONSTRAINT FK_SubPlanVerModules_Version REFERENCES dbo.SubscriptionPlanVersions(Id),
                ModuleCode NVARCHAR(50) NOT NULL,
                IsAddOn BIT NOT NULL CONSTRAINT DF_SubPlanVerModules_AddOn DEFAULT (0),
                CONSTRAINT PK_SubscriptionPlanVersionModules PRIMARY KEY (PlanVersionId, ModuleCode)
            );

            IF OBJECT_ID(N'dbo.SubscriptionPlanVersionLimits', N'U') IS NULL
            CREATE TABLE dbo.SubscriptionPlanVersionLimits (
                PlanVersionId INT NOT NULL
                    CONSTRAINT FK_SubPlanVerLimits_Version REFERENCES dbo.SubscriptionPlanVersions(Id),
                LimitKey NVARCHAR(30) NOT NULL,
                LimitValue INT NULL,
                IsHard BIT NOT NULL CONSTRAINT DF_SubPlanVerLimits_Hard DEFAULT (1),
                Note NVARCHAR(200) NULL,
                CONSTRAINT PK_SubscriptionPlanVersionLimits PRIMARY KEY (PlanVersionId, LimitKey)
            );
            """, cancellationToken: ct));

        // ── Subscription: the single source of status ────────────────────────────────────────
        await AddColumnAsync(connection, "TenantSubscriptions", "PlanVersionId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "UnitPrice", "DECIMAL(18,2) NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "MinUnits", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "LicensedUnits", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "CurrentPeriodStart", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "CurrentPeriodEnd", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "PaidThrough", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "TrialEndsOn", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "GraceExtendedUntil", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "CancelAtPeriodEnd",
            "BIT NOT NULL CONSTRAINT DF_TenantSubscriptions_CancelAtPeriodEnd DEFAULT (0)", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "IsManualHold",
            "BIT NOT NULL CONSTRAINT DF_TenantSubscriptions_IsManualHold DEFAULT (0)", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "ManualHoldFrom", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "ManualHoldReason", "NVARCHAR(500) NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "IngestDaysOverride", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "TimeZoneId",
            "NVARCHAR(64) NOT NULL CONSTRAINT DF_TenantSubscriptions_TimeZoneId DEFAULT N'Asia/Karachi'", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "StatusChangedAtUtc", "DATETIME2(0) NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "PendingPlanVersionId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "PendingBillingCycle", "NVARCHAR(20) NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "PendingUnits", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "TerminationRequestedByUserId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "TerminationRequestedAtUtc", "DATETIME2(0) NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "TerminationReason", "NVARCHAR(500) NULL", ct);
        await AddColumnAsync(connection, "TenantSubscriptions", "RowVersion", "ROWVERSION", ct);

        // ── Invoices: one number scheme, a service period, a balance ─────────────────────────
        await AddColumnAsync(connection, "TenantInvoices", "LegacyNumber", "NVARCHAR(50) NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "Kind",
            "NVARCHAR(20) NOT NULL CONSTRAINT DF_TenantInvoices_Kind DEFAULT N'Invoice'", ct);
        await AddColumnAsync(connection, "TenantInvoices", "Source",
            "NVARCHAR(20) NOT NULL CONSTRAINT DF_TenantInvoices_Source DEFAULT N'Legacy'", ct);
        await AddColumnAsync(connection, "TenantInvoices", "AmountPaid",
            "DECIMAL(18,2) NOT NULL CONSTRAINT DF_TenantInvoices_AmountPaid DEFAULT (0)", ct);
        await AddColumnAsync(connection, "TenantInvoices", "TaxAmount",
            "DECIMAL(18,2) NOT NULL CONSTRAINT DF_TenantInvoices_TaxAmount DEFAULT (0)", ct);
        await AddColumnAsync(connection, "TenantInvoices", "PeriodStart", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "PeriodEnd", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "IssuedOn", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "DueOn", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "LinesJson", "NVARCHAR(MAX) NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "Notes", "NVARCHAR(500) NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "PlanVersionId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "Units", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "UnitPrice", "DECIMAL(18,2) NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "RelatedInvoiceId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "VoidedAtUtc", "DATETIME2(0) NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "VoidedByUserId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "VoidReason", "NVARCHAR(500) NULL", ct);
        await AddColumnAsync(connection, "TenantInvoices", "CreatedByUserId", "INT NULL", ct);

        // ── Payments: money only, with proof and an idempotency key ─────────────────────────
        await AddColumnAsync(connection, "TenantBillingHistory", "Kind",
            "NVARCHAR(20) NOT NULL CONSTRAINT DF_TenantBillingHistory_Kind DEFAULT N'Payment'", ct);
        await AddColumnAsync(connection, "TenantBillingHistory", "ReceivedOn", "DATE NULL", ct);
        await AddColumnAsync(connection, "TenantBillingHistory", "ProofFileName", "NVARCHAR(260) NULL", ct);
        await AddColumnAsync(connection, "TenantBillingHistory", "ProofPath", "NVARCHAR(500) NULL", ct);
        await AddColumnAsync(connection, "TenantBillingHistory", "RecordedByUserId", "INT NULL", ct);
        await AddColumnAsync(connection, "TenantBillingHistory", "RecordedByName", "NVARCHAR(200) NULL", ct);
        await AddColumnAsync(connection, "TenantBillingHistory", "IdempotencyKey", "UNIQUEIDENTIFIER NULL", ct);

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.sequences WHERE name = N'SubscriptionInvoiceNumberSeq')
                EXEC(N'CREATE SEQUENCE dbo.SubscriptionInvoiceNumberSeq AS INT START WITH 1 INCREMENT BY 1 NO CYCLE');

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_TenantInvoices_Renewal_Period')
                EXEC(N'CREATE UNIQUE NONCLUSTERED INDEX UX_TenantInvoices_Renewal_Period
                       ON dbo.TenantInvoices (TenantId, PeriodStart, PeriodEnd)
                       WHERE Source = N''Renewal'' AND Status <> N''Void'' AND PeriodStart IS NOT NULL');

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TenantInvoices_Open')
                EXEC(N'CREATE NONCLUSTERED INDEX IX_TenantInvoices_Open
                       ON dbo.TenantInvoices (TenantId, DueOn)
                       WHERE Status IN (N''Open'', N''PartiallyPaid'')');

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_TenantBillingHistory_IdempotencyKey')
                EXEC(N'CREATE UNIQUE NONCLUSTERED INDEX UX_TenantBillingHistory_IdempotencyKey
                       ON dbo.TenantBillingHistory (IdempotencyKey)
                       WHERE IdempotencyKey IS NOT NULL');
            """, cancellationToken: ct));

        // ── Overrides, events, device licences, change requests ──────────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.SubscriptionOverrides', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SubscriptionOverrides (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubscriptionOverrides PRIMARY KEY,
                    TenantId INT NOT NULL CONSTRAINT FK_SubscriptionOverrides_Tenants REFERENCES dbo.Tenants(Id),
                    Kind NVARCHAR(20) NOT NULL,
                    [Key] NVARCHAR(50) NOT NULL,
                    Value INT NULL,
                    StartsOn DATE NOT NULL,
                    ExpiresOn DATE NULL,
                    Status NVARCHAR(20) NOT NULL,
                    Reason NVARCHAR(500) NOT NULL,
                    RequestedByUserId INT NULL,
                    RequestedByName NVARCHAR(200) NULL,
                    RequestedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_SubscriptionOverrides_Requested DEFAULT SYSUTCDATETIME(),
                    ApprovedByUserId INT NULL,
                    ApprovedByName NVARCHAR(200) NULL,
                    ApprovedAtUtc DATETIME2(0) NULL,
                    ClosedByUserId INT NULL,
                    ClosedAtUtc DATETIME2(0) NULL,
                    ClosedReason NVARCHAR(500) NULL
                );
                CREATE INDEX IX_SubscriptionOverrides_Tenant ON dbo.SubscriptionOverrides (TenantId, Status);
            END;

            IF OBJECT_ID(N'dbo.SubscriptionEvents', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SubscriptionEvents (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubscriptionEvents PRIMARY KEY,
                    TenantId INT NOT NULL,
                    SubscriptionId INT NULL,
                    EventType NVARCHAR(50) NOT NULL,
                    Category NVARCHAR(20) NOT NULL,
                    FromStatus NVARCHAR(20) NULL,
                    ToStatus NVARCHAR(20) NULL,
                    ActorType NVARCHAR(20) NOT NULL,
                    ActorUserId INT NULL,
                    ActorName NVARCHAR(200) NULL,
                    Summary NVARCHAR(500) NOT NULL,
                    Reason NVARCHAR(500) NULL,
                    DataJson NVARCHAR(MAX) NULL,
                    IpAddress NVARCHAR(64) NULL,
                    DedupeKey NVARCHAR(100) NULL,
                    OccurredAtUtc DATETIME2(3) NOT NULL CONSTRAINT DF_SubscriptionEvents_Occurred DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX IX_SubscriptionEvents_Tenant ON dbo.SubscriptionEvents (TenantId, OccurredAtUtc DESC);
                CREATE UNIQUE INDEX UX_SubscriptionEvents_Dedupe ON dbo.SubscriptionEvents (TenantId, DedupeKey)
                    WHERE DedupeKey IS NOT NULL;
            END;

            IF OBJECT_ID(N'dbo.DeviceLicences', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.DeviceLicences (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DeviceLicences PRIMARY KEY,
                    TenantId INT NOT NULL CONSTRAINT FK_DeviceLicences_Tenants REFERENCES dbo.Tenants(Id),
                    GpsDeviceId INT NOT NULL CONSTRAINT UQ_DeviceLicences_GpsDeviceId UNIQUE,
                    Status NVARCHAR(20) NOT NULL,
                    ActivatedOn DATE NOT NULL,
                    ResumeOn DATE NULL,
                    StopBilling BIT NOT NULL CONSTRAINT DF_DeviceLicences_StopBilling DEFAULT (1),
                    Reason NVARCHAR(300) NULL,
                    Note NVARCHAR(500) NULL,
                    TraccarDisabled BIT NULL,
                    StatusChangedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_DeviceLicences_Changed DEFAULT SYSUTCDATETIME(),
                    UpdatedByUserId INT NULL
                );
                CREATE INDEX IX_DeviceLicences_Tenant ON dbo.DeviceLicences (TenantId, Status);
            END;

            IF OBJECT_ID(N'dbo.SubscriptionChangeRequests', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SubscriptionChangeRequests (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubscriptionChangeRequests PRIMARY KEY,
                    TenantId INT NOT NULL CONSTRAINT FK_SubscriptionChangeRequests_Tenants REFERENCES dbo.Tenants(Id),
                    Kind NVARCHAR(20) NOT NULL,
                    RequestedPlanCode NVARCHAR(50) NULL,
                    RequestedUnits INT NULL,
                    RequestedBillingCycle NVARCHAR(20) NULL,
                    Note NVARCHAR(500) NULL,
                    Status NVARCHAR(20) NOT NULL,
                    RequestedByUserId INT NULL,
                    RequestedByName NVARCHAR(200) NULL,
                    RequestedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_SubscriptionChangeRequests_Requested DEFAULT SYSUTCDATETIME(),
                    HandledByUserId INT NULL,
                    HandledAtUtc DATETIME2(0) NULL,
                    HandledNote NVARCHAR(500) NULL
                );
                CREATE INDEX IX_SubscriptionChangeRequests_Tenant ON dbo.SubscriptionChangeRequests (TenantId, Status);
            END;

            IF OBJECT_ID(N'dbo.SubscriptionOutbox', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SubscriptionOutbox (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubscriptionOutbox PRIMARY KEY,
                    Type NVARCHAR(100) NOT NULL,
                    TenantId INT NOT NULL,
                    Payload NVARCHAR(MAX) NOT NULL,
                    OccurredAtUtc DATETIME2(3) NOT NULL CONSTRAINT DF_SubscriptionOutbox_Occurred DEFAULT SYSUTCDATETIME(),
                    ProcessedAtUtc DATETIME2(3) NULL,
                    Attempts INT NOT NULL CONSTRAINT DF_SubscriptionOutbox_Attempts DEFAULT (0),
                    LastError NVARCHAR(1000) NULL
                );
                CREATE INDEX IX_SubscriptionOutbox_Pending ON dbo.SubscriptionOutbox (Id) WHERE ProcessedAtUtc IS NULL;
            END;

            IF OBJECT_ID(N'dbo.SubscriptionLifecycleRuns', N'U') IS NULL
            CREATE TABLE dbo.SubscriptionLifecycleRuns (
                Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubscriptionLifecycleRuns PRIMARY KEY,
                StartedAtUtc DATETIME2(0) NOT NULL,
                FinishedAtUtc DATETIME2(0) NULL,
                Evaluated INT NOT NULL CONSTRAINT DF_SubscriptionLifecycleRuns_Evaluated DEFAULT (0),
                Changed INT NOT NULL CONSTRAINT DF_SubscriptionLifecycleRuns_Changed DEFAULT (0),
                InvoicesIssued INT NOT NULL CONSTRAINT DF_SubscriptionLifecycleRuns_Invoices DEFAULT (0),
                NoticesSent INT NOT NULL CONSTRAINT DF_SubscriptionLifecycleRuns_Notices DEFAULT (0),
                Error NVARCHAR(1000) NULL
            );

            IF OBJECT_ID(N'dbo.SubscriptionMigrationReview', N'U') IS NULL
            CREATE TABLE dbo.SubscriptionMigrationReview (
                TenantId INT NOT NULL CONSTRAINT PK_SubscriptionMigrationReview PRIMARY KEY,
                TenantName NVARCHAR(200) NULL,
                OldStatus NVARCHAR(50) NULL,
                OldTenantIsActive BIT NULL,
                OldMonthlyAmount DECIMAL(18,2) NULL,
                OldCurrencyCode NVARCHAR(10) NULL,
                NewStatus NVARCHAR(20) NOT NULL,
                PlanCode NVARCHAR(50) NULL,
                PlanVersion INT NULL,
                BillingCycle NVARCHAR(20) NULL,
                UnitPrice DECIMAL(18,2) NULL,
                LicensedUnits INT NULL,
                RecurringAmount DECIMAL(18,2) NULL,
                CurrencyCode NVARCHAR(10) NULL,
                OldestUnpaidDueOn DATE NULL,
                SuspendsOn DATE NULL,
                Reason NVARCHAR(500) NULL,
                MigratedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_SubscriptionMigrationReview_At DEFAULT SYSUTCDATETIME()
            );
            """, cancellationToken: ct));

        // The event log is append-only: nobody, the application included, rewrites history.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.TR_SubscriptionEvents_NoUpdate', N'TR') IS NULL
            EXEC(N'
            CREATE TRIGGER dbo.TR_SubscriptionEvents_NoUpdate ON dbo.SubscriptionEvents
            AFTER UPDATE
            AS
            BEGIN
                SET NOCOUNT ON;
                THROW 50011, ''SubscriptionEvents is append-only: UPDATE is not allowed.'', 1;
            END');

            IF OBJECT_ID(N'dbo.TR_SubscriptionEvents_NoDelete', N'TR') IS NULL
            EXEC(N'
            CREATE TRIGGER dbo.TR_SubscriptionEvents_NoDelete ON dbo.SubscriptionEvents
            AFTER DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                THROW 50012, ''SubscriptionEvents is append-only: DELETE is not allowed.'', 1;
            END');
            """, cancellationToken: ct));
    }

    private static async Task AddColumnAsync(
        IDbConnection connection, string table, string column, string definition, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition($"""
            IF NOT EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_NAME = @Table AND COLUMN_NAME = @Column)
                ALTER TABLE [{table}] ADD [{column}] {definition};
            """,
            new { Table = table, Column = column },
            cancellationToken: ct));
    }
}
