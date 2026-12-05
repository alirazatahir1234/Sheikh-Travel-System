using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoPhase8Tests
{
    [Fact]
    public void CreateExchangeRateValidator_RejectsNonPositiveRate()
    {
        var validator = new CreateCargoExchangeRateCommandValidator();
        var cmd = new CreateCargoExchangeRateCommand("AED", "PKR", 0m, DateTime.UtcNow.Date);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.Rate));
    }

    [Fact]
    public async Task GetBranchPerformanceHandler_ScopesToTenantContext()
    {
        var repo = new Mock<ICargoOperationsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(12);
        repo.Setup(r => r.GetBranchPerformanceAsync(12, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var handler = new GetCargoBranchPerformanceQueryHandler(repo.Object, tenantContext.Object);
        await handler.Handle(new GetCargoBranchPerformanceQuery(), CancellationToken.None);

        repo.Verify(r => r.GetBranchPerformanceAsync(12, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetBranchPerformanceAsync(It.Is<int>(t => t != 12), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateChargeCategoryHandler_WritesAuditLog()
    {
        var repo = new Mock<ICargoOperationsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(12);
        repo.Setup(r => r.CreateChargeCategoryAsync(12, It.IsAny<CreateCargoChargeCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(31);

        var handler = new CreateCargoChargeCategoryCommandHandler(repo.Object, tenantContext.Object, audit.Object);
        var id = await handler.Handle(new CreateCargoChargeCategoryCommand("CUSTOMS_DUTY", "Customs Duty", true, "PKR"), CancellationToken.None);

        id.Should().Be(31);
        audit.Verify(a => a.LogAsync("Created", "CargoChargeCategory", 31, It.IsAny<CancellationToken>()), Times.Once);
    }
}
