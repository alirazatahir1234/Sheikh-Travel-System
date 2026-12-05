using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoClearanceTests
{
    [Fact]
    public void CreateShipmentValidator_AirMode_RequiresAwbNumber()
    {
        var validator = new CreateCargoShipmentCommandValidator();
        var cmd = new CreateCargoShipmentCommand(
            ImporterId: 1,
            BranchId: null,
            TransportMode: CargoTransportMode.Air,
            CargoDescription: "Electronics",
            OriginCountry: "UAE",
            OriginCity: "Dubai",
            DestinationCity: "Karachi",
            AwbNumber: null,
            BlNumber: null,
            RoadConsignmentNo: null,
            FreightPartnerName: null,
            GrossWeight: 250m,
            NetWeight: 240m,
            VolumeCbm: 1.5m,
            PackageCount: 10,
            BookingDate: DateTime.UtcNow.Date,
            EstimatedArrival: DateTime.UtcNow.AddDays(2));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.AwbNumber));
    }

    [Fact]
    public void CreateShipmentValidator_SeaMode_RequiresBlNumber()
    {
        var validator = new CreateCargoShipmentCommandValidator();
        var cmd = new CreateCargoShipmentCommand(
            ImporterId: 1,
            BranchId: null,
            TransportMode: CargoTransportMode.Sea,
            CargoDescription: "Machinery",
            OriginCountry: "UAE",
            OriginCity: "Jebel Ali",
            DestinationCity: "Karachi",
            AwbNumber: null,
            BlNumber: "",
            RoadConsignmentNo: null,
            FreightPartnerName: null,
            GrossWeight: 1200m,
            NetWeight: 1150m,
            VolumeCbm: 12m,
            PackageCount: 4,
            BookingDate: DateTime.UtcNow.Date,
            EstimatedArrival: DateTime.UtcNow.AddDays(10));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.BlNumber));
    }

    [Fact]
    public void CreateShipmentValidator_RoadMode_RequiresRoadConsignmentNo()
    {
        var validator = new CreateCargoShipmentCommandValidator();
        var cmd = new CreateCargoShipmentCommand(
            ImporterId: 1,
            BranchId: null,
            TransportMode: CargoTransportMode.Road,
            CargoDescription: "Textiles",
            OriginCountry: "UAE",
            OriginCity: "Sharjah",
            DestinationCity: "Lahore",
            AwbNumber: null,
            BlNumber: null,
            RoadConsignmentNo: null,
            FreightPartnerName: null,
            GrossWeight: 500m,
            NetWeight: 480m,
            VolumeCbm: 5m,
            PackageCount: 20,
            BookingDate: DateTime.UtcNow.Date,
            EstimatedArrival: DateTime.UtcNow.AddDays(5));

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.RoadConsignmentNo));
    }

    [Fact]
    public async Task GetShipmentsHandler_UsesTenantFromContext_NeverOtherTenant()
    {
        var repo = new Mock<ICargoShipmentRepository>();
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(42);

        repo.Setup(r => r.GetShipmentsAsync(42, null, null, null, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CargoShipmentListDto { Id = 1, ShipmentNo = "SGC-2026-000001", DestinationCity = "Karachi" }]);

        var handler = new GetCargoShipmentsQueryHandler(repo.Object, tenantContext.Object);
        var result = await handler.Handle(new GetCargoShipmentsQuery(), CancellationToken.None);

        result.Should().HaveCount(1);
        repo.Verify(r => r.GetShipmentsAsync(42, null, null, null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetShipmentsAsync(It.Is<int>(t => t != 42), null, null, null, null, null, null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateImporterHandler_WritesAuditLogAndScopesToTenant()
    {
        var repo = new Mock<ICargoShipmentRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(7);
        currentUser.Setup(x => x.UserId).Returns(99);
        repo.Setup(r => r.CreateImporterAsync(7, 99, It.IsAny<CreateCargoImporterRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(123);

        var handler = new CreateCargoImporterCommandHandler(repo.Object, tenantContext.Object, currentUser.Object, audit.Object);
        var id = await handler.Handle(
            new CreateCargoImporterCommand(
                "IMP-001", "Al-Noor Imports", "Bilal", null, null, null, null, null, null,
                null, "Karachi", CreditLimit: 250000m),
            CancellationToken.None);

        id.Should().Be(123);
        audit.Verify(a => a.LogAsync("Created", "CargoImporter", 123, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.CreateImporterAsync(
            7,
            99,
            It.Is<CreateCargoImporterRequest>(request => request.CreditLimit == 0m),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetImporterByIdHandler_HidesPiiAndCreditLimitWithoutPermissions()
    {
        var repo = new Mock<ICargoShipmentRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(7);
        currentUser.Setup(x => x.HasPermission(CargoClearancePermissions.PiiView)).Returns(false);
        currentUser.Setup(x => x.HasPermission(CargoClearancePermissions.FinanceView)).Returns(false);
        repo.Setup(r => r.GetImporterByIdAsync(7, 5, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CargoImporterDto { Id = 5, CreditLimit = 50000m });

        var handler = new GetCargoImporterByIdQueryHandler(repo.Object, tenantContext.Object, currentUser.Object);
        var importer = await handler.Handle(new GetCargoImporterByIdQuery(5), CancellationToken.None);

        repo.Verify(r => r.GetImporterByIdAsync(7, 5, false, It.IsAny<CancellationToken>()), Times.Once);
        importer!.CreditLimit.Should().BeNull();
    }

    [Fact]
    public async Task GetImportersHandler_HidesCreditLimitWithoutFinanceView()
    {
        var repo = new Mock<ICargoShipmentRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(7);
        currentUser.Setup(x => x.HasPermission(CargoClearancePermissions.FinanceView)).Returns(false);
        repo.Setup(r => r.GetImportersAsync(7, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CargoImporterDto { Id = 5, CreditLimit = 50000m }]);

        var handler = new GetCargoImportersQueryHandler(repo.Object, tenantContext.Object, currentUser.Object);
        var importers = await handler.Handle(new GetCargoImportersQuery(), CancellationToken.None);

        importers.Should().ContainSingle();
        importers[0].CreditLimit.Should().BeNull();
    }
}
