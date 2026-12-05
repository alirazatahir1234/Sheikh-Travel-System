using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoFinanceDeliveryTests
{
    [Fact]
    public void CreateInvoiceValidator_RequiresAtLeastOneLine()
    {
        var validator = new CreateCargoInvoiceCommandValidator();
        var cmd = new CreateCargoInvoiceCommand(
            ShipmentId: 1,
            InvoiceType: "ServiceInvoice",
            InvoiceDate: DateTime.UtcNow.Date,
            DueDate: DateTime.UtcNow.AddDays(15),
            CurrencyCode: "PKR",
            ExchangeRate: 1m,
            TaxAmount: 0m,
            DiscountAmount: 0m,
            Notes: null,
            Lines: []);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.Lines));
    }

    [Fact]
    public void RecordCustomerPaymentValidator_RejectsNonPositiveAmount()
    {
        var validator = new RecordCargoCustomerPaymentCommandValidator();
        var cmd = new RecordCargoCustomerPaymentCommand(
            InvoiceId: 1,
            Amount: -50m,
            CurrencyCode: "PKR",
            ExchangeRate: 1m,
            PaymentDate: DateTime.UtcNow,
            PaymentMethod: "BankTransfer",
            ReferenceNo: "TXN-001",
            Notes: null);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.Amount));
    }

    [Fact]
    public async Task GetProfitabilityHandler_ScopesToTenantContext()
    {
        var repo = new Mock<ICargoFinanceRepository>();
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(33);
        repo.Setup(r => r.GetShipmentProfitabilityAsync(33, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Application.Features.CargoClearance.DTOs.CargoShipmentProfitabilityDto
            {
                ShipmentId = 10,
                CurrencyCode = "PKR",
                TotalPassThroughCost = 115000m,
                TotalOperatingCost = 58000m,
                TotalServiceRevenue = 83000m,
                GrossProfit = 25000m
            });

        var handler = new GetCargoShipmentProfitabilityQueryHandler(repo.Object, tenantContext.Object);
        var dto = await handler.Handle(new GetCargoShipmentProfitabilityQuery(10), CancellationToken.None);

        dto.GrossProfit.Should().Be(25000m);
        repo.Verify(r => r.GetShipmentProfitabilityAsync(33, 10, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetShipmentProfitabilityAsync(It.Is<int>(t => t != 33), 10, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteDeliveryHandler_WritesAuditLog()
    {
        var repo = new Mock<ICargoOperationsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(33);
        currentUser.Setup(x => x.UserId).Returns(5);
        repo.Setup(r => r.CompleteDeliveryAsync(33, 14, 5, It.IsAny<CompleteCargoDeliveryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = new CompleteCargoDeliveryCommandHandler(repo.Object, tenantContext.Object, currentUser.Object, audit.Object);
        var ok = await handler.Handle(new CompleteCargoDeliveryCommand(14, "Tariq Mahmood", null, null, "Received in good condition"), CancellationToken.None);

        ok.Should().BeTrue();
        audit.Verify(a => a.LogAsync("Delivered", "CargoDelivery", 14, It.IsAny<CancellationToken>()), Times.Once);
    }
}
