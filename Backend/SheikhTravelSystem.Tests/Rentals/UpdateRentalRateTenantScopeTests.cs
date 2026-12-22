using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals.Commands;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;

namespace SheikhTravelSystem.Tests.Rentals;

/// <summary>
/// QA H-X7 (tenant isolation): creating a rate checked that its vehicle belongs to the company, updating one
/// did not, so an update could point a rate at another company's vehicle id.
/// </summary>
public class UpdateRentalRateTenantScopeTests
{
    private const int Tenant = 7;
    private const int RateId = 11;
    private const int OwnVehicle = 42;
    private const int ForeignVehicle = 9001;

    private readonly Mock<IRentalRepository> _repository = new();
    private readonly UpdateRentalRateCommandHandler _handler;

    public UpdateRentalRateTenantScopeTests()
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(Tenant);
        _repository.Setup(r => r.VehicleExistsAsync(OwnVehicle, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.UpdateRateAsync(RateId, Tenant, It.IsAny<UpdateRentalRateDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _handler = new UpdateRentalRateCommandHandler(_repository.Object, tenant.Object);
    }

    private void StoredRate(int? vehicleId)
        => _repository.Setup(r => r.GetRateByIdAsync(RateId, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RentalRateDto(RateId, vehicleId, null, null, RentalRateTypes.Daily, 5000m, 0m, "PKR", true, null));

    private static UpdateRentalRateCommand Update(int? vehicleId, bool isActive = true)
        => new(RateId, new UpdateRentalRateDto(vehicleId, RentalRateTypes.Daily, 5000m, 0m, "PKR", isActive, null));

    [Fact]
    public async Task Pointing_a_rate_at_a_vehicle_outside_the_company_is_refused_and_nothing_is_written()
    {
        StoredRate(vehicleId: null);

        var act = () => _handler.Handle(Update(ForeignVehicle), CancellationToken.None);

        (await act.Should().ThrowAsync<NotFoundException>()).WithMessage("*Vehicle*9001*");
        _repository.Verify(r => r.VehicleExistsAsync(ForeignVehicle, Tenant, It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(
            r => r.UpdateRateAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<UpdateRentalRateDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Moving_a_rate_to_one_of_the_companys_own_vehicles_is_saved()
    {
        StoredRate(vehicleId: null);

        var result = await _handler.Handle(Update(OwnVehicle), CancellationToken.None);

        result.Success.Should().BeTrue();
        _repository.Verify(
            r => r.UpdateRateAsync(RateId, Tenant, It.Is<UpdateRentalRateDto>(d => d.VehicleId == OwnVehicle), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task A_fleet_default_rate_needs_no_vehicle_check()
    {
        StoredRate(vehicleId: OwnVehicle);

        var result = await _handler.Handle(Update(vehicleId: null), CancellationToken.None);

        result.Success.Should().BeTrue();
        _repository.Verify(r => r.VehicleExistsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_rate_whose_vehicle_was_deleted_since_can_still_be_deactivated()
    {
        const int deletedVehicle = 55;
        StoredRate(vehicleId: deletedVehicle);
        _repository.Setup(r => r.VehicleExistsAsync(deletedVehicle, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _handler.Handle(Update(deletedVehicle, isActive: false), CancellationToken.None);

        result.Success.Should().BeTrue();
        _repository.Verify(
            r => r.UpdateRateAsync(RateId, Tenant, It.Is<UpdateRentalRateDto>(d => !d.IsActive), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task A_rate_of_another_company_is_not_found()
    {
        _repository.Setup(r => r.GetRateByIdAsync(RateId, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync((RentalRateDto?)null);

        var act = () => _handler.Handle(Update(OwnVehicle), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        _repository.Verify(
            r => r.UpdateRateAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<UpdateRentalRateDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
