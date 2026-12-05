using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CustomsClearanceTests
{
    [Fact]
    public void AddAssessmentValidator_RequiresAtLeastOneLine()
    {
        var validator = new AddCustomsAssessmentCommandValidator();
        var cmd = new AddCustomsAssessmentCommand(
            DeclarationId: 1,
            AssessmentReference: "ASM-001",
            AssessmentDate: DateTime.UtcNow.Date,
            CurrencyCode: "PKR",
            IsEstimated: false,
            Notes: null,
            Lines: []);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.Lines));
    }

    [Fact]
    public void RecordPaymentValidator_RejectsZeroOrNegativeAmount()
    {
        var validator = new RecordCustomsPaymentCommandValidator();
        var cmd = new RecordCustomsPaymentCommand(
            AssessmentId: 10,
            Amount: 0m,
            CurrencyCode: "PKR",
            ExchangeRate: 1m,
            PaymentDate: DateTime.UtcNow,
            PaymentMethod: "BankTransfer",
            PaymentReference: "PSID-12345",
            ReceiptStorageKey: null);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.Amount));
    }

    [Fact]
    public async Task GetDeclarationsByShipmentHandler_ScopesToTenantContext()
    {
        var repo = new Mock<ICargoCustomsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(19);
        currentUser.Setup(x => x.HasPermission(SheikhTravelSystem.Application.Common.CargoClearancePermissions.FinanceView))
            .Returns(true);
        repo.Setup(r => r.GetDeclarationsByShipmentAsync(19, 88, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var handler = new GetCustomsDeclarationsByShipmentQueryHandler(
            repo.Object, tenantContext.Object, currentUser.Object);
        await handler.Handle(new GetCustomsDeclarationsByShipmentQuery(88), CancellationToken.None);

        repo.Verify(r => r.GetDeclarationsByShipmentAsync(19, 88, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetDeclarationsByShipmentAsync(It.Is<int>(t => t != 19), 88, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetDeclarationsByShipmentHandler_HidesAssessmentsWithoutFinanceView()
    {
        var repo = new Mock<ICargoCustomsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(19);
        currentUser.Setup(x => x.HasPermission(SheikhTravelSystem.Application.Common.CargoClearancePermissions.FinanceView))
            .Returns(false);
        repo.Setup(r => r.GetDeclarationsByShipmentAsync(19, 88, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new CustomsDeclarationDetailDto
                {
                    Id = 1,
                    Assessments = [new CustomsAssessmentDto { Id = 3, TotalAssessedAmount = 100000m }]
                }
            ]);

        var handler = new GetCustomsDeclarationsByShipmentQueryHandler(
            repo.Object, tenantContext.Object, currentUser.Object);
        var declarations = await handler.Handle(
            new GetCustomsDeclarationsByShipmentQuery(88), CancellationToken.None);

        declarations.Single().Assessments.Should().BeEmpty();
    }

    [Fact]
    public async Task RecordReleaseHandler_WritesAuditLog()
    {
        var repo = new Mock<ICargoCustomsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(5);
        currentUser.Setup(x => x.UserId).Returns(12);
        repo.Setup(r => r.RecordReleaseAsync(5, 12, It.IsAny<RecordCustomsReleaseRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(77);

        var handler = new RecordCustomsReleaseCommandHandler(repo.Object, tenantContext.Object, currentUser.Object, audit.Object);
        var id = await handler.Handle(new RecordCustomsReleaseCommand(3, "REL-2026-001", "GP-99", DateTime.UtcNow, "Cleared"), CancellationToken.None);

        id.Should().Be(77);
        audit.Verify(a => a.LogAsync("Released", "CustomsRelease", 77, It.IsAny<CancellationToken>()), Times.Once);
    }
}
