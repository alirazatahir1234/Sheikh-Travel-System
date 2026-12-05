using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoPhase7Tests
{
    [Fact]
    public void CreateWarehouseReceiptValidator_RequiresWarehouseNameAndNonNegativeCounts()
    {
        var validator = new CreateCargoWarehouseReceiptCommandValidator();
        var cmd = new CreateCargoWarehouseReceiptCommand(
            ShipmentId: 10,
            WarehouseName: "",
            StorageLocation: "Bay A-1",
            ReceivedPackages: -1);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.WarehouseName));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.ReceivedPackages));
    }

    [Fact]
    public async Task TrackShipmentByNumberHandler_ScopesToTenantContext()
    {
        var repo = new Mock<ICargoShipmentRepository>();
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(18);
        repo.Setup(r => r.TrackShipmentByNumberAsync(18, "SGC-2026-000001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Application.Features.CargoClearance.DTOs.CargoPortalTrackingDto
            {
                ShipmentNo = "SGC-2026-000001",
                Status = "CargoReleased"
            });

        var handler = new TrackCargoShipmentByNumberQueryHandler(repo.Object, tenantContext.Object);
        var dto = await handler.Handle(new TrackCargoShipmentByNumberQuery(" SGC-2026-000001 "), CancellationToken.None);

        dto.Should().NotBeNull();
        dto!.Status.Should().Be("CargoReleased");
        repo.Verify(r => r.TrackShipmentByNumberAsync(18, "SGC-2026-000001", It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.TrackShipmentByNumberAsync(It.Is<int>(t => t != 18), "SGC-2026-000001", It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandoverWarehouseReceiptHandler_WritesAuditLog()
    {
        var repo = new Mock<ICargoOperationsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(18);
        repo.Setup(r => r.HandoverWarehouseReceiptAsync(18, 9, "Driver Usman", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = new HandoverCargoWarehouseReceiptCommandHandler(repo.Object, tenantContext.Object, audit.Object);
        var ok = await handler.Handle(new HandoverCargoWarehouseReceiptCommand(9, "Driver Usman"), CancellationToken.None);

        ok.Should().BeTrue();
        audit.Verify(a => a.LogAsync("HandedOver", "CargoWarehouseReceipt", 9, It.IsAny<CancellationToken>()), Times.Once);
    }
}
