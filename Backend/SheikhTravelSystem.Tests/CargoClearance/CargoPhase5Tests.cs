using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.Tests.CargoClearance;

public class CargoPhase5Tests
{
    [Fact]
    public void CreatePswAuthorizationValidator_RequiresTraderIdAndRef()
    {
        var validator = new CreateCargoPswAuthorizationCommandValidator();
        var cmd = new CreateCargoPswAuthorizationCommand(
            ImporterId: 1,
            PswTraderId: "",
            ClearingAgentNtn: "1234567-8",
            AuthorizationRef: "",
            ValidFrom: DateTime.UtcNow.Date,
            ValidTo: null,
            Notes: null);

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.PswTraderId));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.AuthorizationRef));
    }

    [Fact]
    public void SendNotificationValidator_RejectsUnsupportedChannel()
    {
        var validator = new SendCargoStatusNotificationCommandValidator();
        var cmd = new SendCargoStatusNotificationCommand(
            ShipmentId: 1,
            Title: "Cargo Arrived",
            Message: "Your cargo arrived at Karachi.",
            Channel: "CarrierPigeon");

        var result = validator.Validate(cmd);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(cmd.Channel));
    }

    [Fact]
    public async Task GetRevenueSummaryHandler_ScopesToTenantAndAppliesDates()
    {
        var repo = new Mock<ICargoOperationsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(15);

        var from = new DateTime(2026, 1, 1);
        var to = new DateTime(2026, 12, 31);
        repo.Setup(r => r.GetRevenueSummaryReportAsync(15, from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Application.Features.CargoClearance.DTOs.CargoRevenueSummaryDto
            {
                TotalShipments = 10,
                GrossProfit = 250000m
            });

        var handler = new GetCargoRevenueSummaryReportQueryHandler(repo.Object, tenantContext.Object);
        var res = await handler.Handle(new GetCargoRevenueSummaryReportQuery(from, to), CancellationToken.None);

        res.GrossProfit.Should().Be(250000m);
        repo.Verify(r => r.GetRevenueSummaryReportAsync(15, from, to, It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetRevenueSummaryReportAsync(It.Is<int>(t => t != 15), from, to, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetShipmentRegisterHandler_IncludesFinancialsOnlyWithFinancePermission(bool canViewFinance)
    {
        var repo = new Mock<ICargoOperationsRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(15);
        currentUser.Setup(x => x.HasPermission(CargoClearancePermissions.FinanceView)).Returns(canViewFinance);
        repo.Setup(r => r.GetShipmentRegisterReportAsync(
                15,
                It.IsAny<DateTime?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                canViewFinance,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Application.Features.CargoClearance.DTOs.CargoShipmentReportRowDto>());

        var handler = new GetCargoShipmentRegisterReportQueryHandler(repo.Object, tenantContext.Object, currentUser.Object);

        await handler.Handle(new GetCargoShipmentRegisterReportQuery(), CancellationToken.None);

        repo.Verify(r => r.GetShipmentRegisterReportAsync(
            15,
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(),
            It.IsAny<string?>(),
            It.IsAny<string?>(),
            canViewFinance,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendStatusNotificationHandler_DispatchesViaNotificationServiceAndAudits()
    {
        var notifications = new Mock<INotificationService>();
        var shipments = new Mock<ICargoShipmentRepository>();
        var tenantContext = new Mock<ITenantContext>();
        var currentUser = new Mock<ICurrentUserService>();
        var audit = new Mock<IAuditService>();

        tenantContext.Setup(x => x.GetRequiredTenantId()).Returns(15);
        currentUser.Setup(x => x.UserId).Returns(8);
        shipments.Setup(r => r.ShipmentExistsAsync(15, 22, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        notifications.Setup(n => n.CreateAndDispatchAsync(It.IsAny<NotificationCreateOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(501);

        var handler = new SendCargoStatusNotificationCommandHandler(
            shipments.Object, notifications.Object, tenantContext.Object, currentUser.Object, audit.Object);

        var id = await handler.Handle(
            new SendCargoStatusNotificationCommand(22, "Cargo Released", "Shipment SGC-2026-000022 released.", "WhatsApp", "+923001234567"),
            CancellationToken.None);

        id.Should().Be(501);
        notifications.Verify(n => n.CreateAndDispatchAsync(
            It.Is<NotificationCreateOptions>(o => o.TenantId == 15 && o.Channel == "WhatsApp" && o.Module == "CARGO_CLEARANCE"),
            It.IsAny<CancellationToken>()), Times.Once);
        audit.Verify(a => a.LogAsync("Notified:WhatsApp", "CargoShipment", 22, It.IsAny<CancellationToken>()), Times.Once);
    }
}
