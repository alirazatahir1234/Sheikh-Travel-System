using System.Data;
using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Infrastructure.Services;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Maintenance notifications on a real SQL Server: the driver lookup must use columns that exist and stay in
/// one company, and a reminder must not repeat every scan. Uses its own throwaway database.
/// Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
public sealed class MaintenanceNotificationSqlTests : IAsyncLifetime
{
    private readonly string _database = $"SheikhGoMaintNotify_{Guid.NewGuid():N}";
    private readonly string? _server = Environment.GetEnvironmentVariable(TravelLiveSqlFactAttribute.ConnectionEnv);
    private readonly Mock<INotificationDecisionEngine> _engine = new();

    private sealed class Factory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => new SqlConnection(connectionString);
    }

    private string ConnectionString => new SqlConnectionStringBuilder(_server) { InitialCatalog = _database }.ConnectionString;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_server)) return;
        await using (var server = new SqlConnection(_server))
            await server.ExecuteAsync($"CREATE DATABASE [{_database}]");

        await using var db = new SqlConnection(ConnectionString);
        await db.ExecuteAsync("""
            CREATE TABLE Drivers (Id INT PRIMARY KEY, TenantId INT NOT NULL, UserId INT NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE Vehicles (Id INT PRIMARY KEY, TenantId INT NOT NULL, CurrentMileage DECIMAL(12,2) NOT NULL DEFAULT 0,
                CurrentEngineHours DECIMAL(12,2) NULL, Status INT NOT NULL DEFAULT 1, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE AssignmentHistory (Id INT IDENTITY PRIMARY KEY, TenantId INT NOT NULL, VehicleId INT NOT NULL,
                DriverId INT NOT NULL, Status NVARCHAR(30) NOT NULL, StartAt DATETIME2 NOT NULL, IsDeleted BIT NOT NULL DEFAULT 0);
            CREATE TABLE VehicleMaintenanceSchedules (Id INT IDENTITY PRIMARY KEY, TenantId INT, VehicleId INT, ServiceTypeId INT NULL,
                ServiceTypeName NVARCHAR(100), IntervalType NVARCHAR(20), IntervalValue INT, LastServiceDate DATETIME2 NULL,
                LastServiceMileage DECIMAL(12,2) NULL, LastServiceEngineHours DECIMAL(12,2) NULL, NextDueDate DATETIME2 NULL,
                NextDueMileage DECIMAL(12,2) NULL, NextDueEngineHours DECIMAL(12,2) NULL, Priority NVARCHAR(20) NULL);
            CREATE TABLE Notifications (Id INT IDENTITY PRIMARY KEY, TenantId INT, UserId INT, Type INT, ReferenceId INT,
                Title NVARCHAR(200), IsDeleted BIT NOT NULL DEFAULT 0, CreatedAt DATETIME2 NOT NULL);
            INSERT Drivers (Id, TenantId, UserId) VALUES (1, 1, 11), (2, 2, 22);
            INSERT Vehicles (Id, TenantId) VALUES (5, 1), (6, 1);
            INSERT AssignmentHistory (TenantId, VehicleId, DriverId, Status, StartAt) VALUES
                (1, 5, 1, N'Active', '2026-12-01'),
                (1, 6, 2, N'Active', '2026-12-02');
            """);
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_server)) return;
        SqlConnection.ClearAllPools();
        await using var server = new SqlConnection(_server);
        await server.ExecuteAsync($"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]");
    }

    private async Task<bool> ScheduleAsync(int vehicleId)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(1);
        var repository = new MaintenanceModuleRepository(new Factory(ConnectionString), tenant.Object,
            Mock.Of<ICurrentUserService>(), Mock.Of<IFileStorageService>(), _engine.Object,
            NullLogger<MaintenanceModuleRepository>.Instance);
        return (await repository.CreateMaintenanceScheduleAsync(new CreateMaintenanceScheduleCommand(
            new CreateMaintenanceScheduleDto(vehicleId, null, "Oil change", "Days", 90, null, null, null, "Medium")))).Success;
    }

    [TravelLiveSqlFact]
    public async Task New_schedule_tells_the_assigned_driver()
    {
        (await ScheduleAsync(5)).Should().BeTrue();
        _engine.Verify(e => e.DispatchIfAllowedAsync(It.Is<NotificationDecisionRequest>(r =>
            r.TargetUserId == 11 && r.TenantId == 1 && r.Type == NotificationType.MaintenanceScheduled),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [TravelLiveSqlFact]
    public async Task Driver_of_another_company_is_never_told()
    {
        (await ScheduleAsync(6)).Should().BeTrue();
        _engine.VerifyNoOtherCalls();
    }

    [TravelLiveSqlFact]
    public async Task Schedule_is_saved_even_when_the_notification_fails()
    {
        _engine.Setup(e => e.DispatchIfAllowedAsync(It.IsAny<NotificationDecisionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("push is down"));
        (await ScheduleAsync(5)).Should().BeTrue();
    }

    [TravelLiveSqlFact]
    public async Task Reminder_repeats_only_after_three_days_or_when_the_title_changes()
    {
        await using var db = new SqlConnection(ConnectionString);
        await db.ExecuteAsync(
            "INSERT Notifications (TenantId, UserId, Type, ReferenceId, Title, CreatedAt) VALUES (1, 11, @Type, 5, N'Oil due soon', DATEADD(DAY, -1, SYSUTCDATETIME())), (1, 11, @Type, 5, N'Tires overdue', DATEADD(DAY, -4, SYSUTCDATETIME()))",
            new { Type = (int)NotificationType.MaintenanceDue });

        Task<int> Count(string title, int tenantId = 1) => db.ExecuteScalarAsync<int>(
            PredictiveMaintenanceDriverNotifyHostedService.AlreadyNotifiedSql,
            new { TenantId = tenantId, UserId = 11, Type = (int)NotificationType.MaintenanceDue, VehicleId = 5, Title = title });

        (await Count("Oil due soon")).Should().Be(1);
        (await Count("Oil overdue")).Should().Be(0);
        (await Count("Tires overdue")).Should().Be(0);
        (await Count("Oil due soon", tenantId: 2)).Should().Be(0);
    }
}
