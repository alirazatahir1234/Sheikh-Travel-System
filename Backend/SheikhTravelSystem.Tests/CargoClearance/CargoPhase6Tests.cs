using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoPhase6Tests
{
    [Fact]
    public void CreateVendorBillValidator_RejectsNonPositiveAmount()
    {
        var validator = new CreateCargoVendorBillCommandValidator();
        var cmd = new CreateCargoVendorBillCommand(
            PartnerId: 1,
            ShipmentId: 10,
            BillNumber: "VB-001",
            BillDate: DateTime.UtcNow.Date,
            DueDate: null,
            CurrencyCode: "AED",
            ExchangeRate: 75.5m,
            TotalAmount: 0m,
            Notes: null);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.TotalAmount));
    }

    [Fact]
    public void CreateDemurrageValidator_RequiresPortAndNonNegativeDays()
    {
        var validator = new CreateCargoDemurrageCommandValidator();
        var cmd = new CreateCargoDemurrageCommand(
            ShipmentId: 10,
            PortOrAirport: "",
            FreeDays: -1,
            ArrivedAt: DateTime.UtcNow,
            DailyRate: 5000m);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.PortOrAirport));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.FreeDays));
    }

    [Fact]
    public async Task GetVendorBillsHandler_ScopesToTenantContext()
    {
        var repo = new Mock<ICargoFinanceRepository>();
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(21);
        repo.Setup(r => r.GetVendorBillsAsync(21, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var handler = new GetCargoVendorBillsQueryHandler(repo.Object, tenantContext.Object);
        await handler.Handle(new GetCargoVendorBillsQuery(), CancellationToken.None);

        repo.Verify(r => r.GetVendorBillsAsync(21, null, null, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetVendorBillsAsync(It.Is<int>(t => t != 21), null, null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task VerifyDocumentOcrHandler_WritesAuditLog()
    {
        var repo = new Mock<ICargoCustomsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(21);
        currentUser.Setup(x => x.UserId).Returns(9);
        repo.Setup(r => r.VerifyDocumentOcrAsync(21, 55, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = new VerifyCargoDocumentOcrCommandHandler(repo.Object, tenantContext.Object, currentUser.Object, audit.Object);
        var ok = await handler.Handle(new VerifyCargoDocumentOcrCommand(55), CancellationToken.None);

        ok.Should().BeTrue();
        audit.Verify(a => a.LogAsync("VerifiedOcr", "CargoDocumentOcrResult", 55, It.IsAny<CancellationToken>()), Times.Once);
    }
}
