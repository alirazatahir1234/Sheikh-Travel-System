using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Application.Features.Vehicles.Commands;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.Vehicles;

public class UpdateVehicleCompanyChangeTests
{
    private static UpdateVehicleCommandHandler Build(
        Mock<IVehicleRepository> vehicles,
        Mock<IUserRepository> users,
        Mock<IPlatformScope> scope,
        Mock<IGpsSimAlertService>? simAlerts = null,
        Mock<ICurrentUserService>? currentUser = null,
        Mock<IAuditService>? audit = null)
    {
        simAlerts ??= new Mock<IGpsSimAlertService>();
        simAlerts.Setup(s => s.ClearDeviceAuthorizedNumbersAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int t, int v, int? _, CancellationToken __) =>
                new TrackerAuthorizedNumbersClearResultDto(v, 0, 0, 0, Array.Empty<TrackerAuthorizedNumbersClearOutcomeDto>()));
        currentUser ??= new Mock<ICurrentUserService>();
        audit ??= new Mock<IAuditService>();
        return new UpdateVehicleCommandHandler(
            vehicles.Object, users.Object, scope.Object,
            simAlerts.Object, currentUser.Object, audit.Object,
            NullLogger<UpdateVehicleCommandHandler>.Instance);
    }

    private static UpdateVehicleDto SampleDto(int? companyId = null) => new(
        Name: "Coach One",
        RegistrationNumber: "ABC-123",
        Model: "Hino",
        Year: 2024,
        SeatingCapacity: 40,
        FuelAverage: 10m,
        FuelType: FuelType.Diesel,
        CurrentMileage: 1000m,
        InsuranceExpiryDate: DateTime.UtcNow.AddYears(1),
        Status: VehicleStatus.Available,
        CompanyId: companyId);

    [Fact]
    public async Task PlatformDataRead_CanMoveVehicleToAnotherCompany()
    {
        var vehicles = new Mock<IVehicleRepository>();
        var users = new Mock<IUserRepository>();
        var scope = new Mock<IPlatformScope>();

        vehicles.Setup(v => v.GetTenantIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(1);
        scope.SetupGet(s => s.TenantId).Returns(1);

        var simAlerts = new Mock<IGpsSimAlertService>();
        var audit = new Mock<IAuditService>();
        var handler = Build(vehicles, users, scope, simAlerts: simAlerts, audit: audit);
        var result = await handler.Handle(new UpdateVehicleCommand(7, SampleDto(3)), CancellationToken.None);

        result.Success.Should().BeTrue();
        scope.Verify(s => s.EnsureTenantAccess(1), Times.Once);
        scope.Verify(s => s.EnsureTenantAccess(3), Times.AtLeastOnce);
        users.Verify(u => u.EnsureOrgBelongsToTenantAsync(3, null, null, It.IsAny<CancellationToken>()), Times.Once);
        vehicles.Verify(v => v.PersistVehicleAsync(7, 1, 3, It.IsAny<UpdateVehicleDto>(), It.IsAny<CancellationToken>()), Times.Once);
        // Tenant transfer must clear the old tenant's trackers before persisting the move.
        simAlerts.Verify(
            s => s.ClearDeviceAuthorizedNumbersAsync(1, 7, It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        audit.Verify(
            a => a.LogAsync(
                It.Is<string>(msg => msg.StartsWith("ClearedTrackerAuthorizedNumbers:")),
                "Vehicle", 7, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task WithoutDataRead_CannotMoveVehicleToAnotherCompany()
    {
        var vehicles = new Mock<IVehicleRepository>();
        var users = new Mock<IUserRepository>();
        var scope = new Mock<IPlatformScope>();

        vehicles.Setup(v => v.GetTenantIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(1);
        scope.SetupGet(s => s.TenantId).Returns(1);
        scope.Setup(s => s.EnsureTenantAccess(3))
            .Throws(new ForbiddenException("Cross-tenant access is not allowed."));

        var handler = Build(vehicles, users, scope);
        var act = () => handler.Handle(new UpdateVehicleCommand(7, SampleDto(3)), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("*Cross-tenant*");
        vehicles.Verify(
            v => v.PersistVehicleAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<UpdateVehicleDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task MissingVehicle_ThrowsNotFound()
    {
        var vehicles = new Mock<IVehicleRepository>();
        var users = new Mock<IUserRepository>();
        var scope = new Mock<IPlatformScope>();

        vehicles.Setup(v => v.GetTenantIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);

        var handler = Build(vehicles, users, scope);
        var act = () => handler.Handle(new UpdateVehicleCommand(99, SampleDto()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public void RepositorySource_PersistsTenantIdOnUpdateAndCascadesScopedRows()
    {
        var repoPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..",
            "SheikhTravelSystem.Infrastructure",
            "Persistence", "Repositories", "VehicleRepository.cs"));

        var source = File.ReadAllText(repoPath);
        source.Should().Contain("TenantId = @TargetTenantId");
        source.Should().Contain("UPDATE VehicleDocuments SET TenantId = @TargetTenantId");
        source.Should().Contain("UPDATE GpsDevices SET TenantId = @TargetTenantId");
        foreach (var table in new[] { "FuelSensors", "FuelReadings", "FuelRefillEvents", "FuelTheftAlerts", "FuelConsumptionRecords" })
            source.Should().Contain($"UPDATE {table} SET TenantId = @TargetTenantId");
        source.Should().Contain("Status = N'Completed'");
    }
}
