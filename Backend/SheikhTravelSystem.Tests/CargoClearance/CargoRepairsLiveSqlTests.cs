using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.CargoClearance;

/// <summary>
/// The rules the cargo audit of 2026-12-24 found missing, on a real SQL Server: goods do not leave customs with duty
/// unpaid, a delivery is completed once, and nothing jumps past the release. Skipped without a throwaway server.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public sealed class CargoRepairsLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static int _serial;

    private CargoShipmentRepository Shipments => new(fixture.Factory);
    private CargoCustomsRepository Customs => new(fixture.Factory);
    private CargoOperationsRepository Operations => new(fixture.Factory);

    private async Task<int> ShipmentAsync(TenantSeed company)
    {
        var n = Interlocked.Increment(ref _serial);
        var importer = await Shipments.CreateImporterAsync(company.TenantId, null, new CreateCargoImporterRequest(
            $"IMP-{n}", $"Sample Importer {n}", null, null, null, null, null, null, null, null, "Karachi", "Pakistan", "Company", 0m, "PKR", 0));
        return await Shipments.CreateShipmentAsync(company.TenantId, null, new CreateCargoShipmentRequest(
            importer, null, CargoTransportMode.Road, "Sample goods", null, null, "Lahore", null, null, $"RC-{n}", null,
            100m, null, null, 4, DateTime.UtcNow.Date, null, "PKR", null, []));
    }

    private Task<int> DeclarationAsync(TenantSeed company, int shipmentId, CustomsChannel channel)
        => Customs.CreateDeclarationAsync(company.TenantId, null, new CreateCustomsDeclarationRequest(
            shipmentId, "GD", $"GD-{Interlocked.Increment(ref _serial)}", DateTime.UtcNow.Date, "Karachi", null, channel, null, null, null, []));

    private Task<int> AssessmentAsync(TenantSeed company, int declarationId, decimal amount, bool estimated = false)
        => Customs.AddAssessmentAsync(company.TenantId, null, new CreateCustomsAssessmentRequest(
            declarationId, null, DateTime.UtcNow.Date, "PKR", estimated, null, [new CreateAssessmentLineInput("CustomsDuty", 10m, amount * 10, amount, "PKR")]));

    private Task<int> PayAsync(TenantSeed company, int assessmentId, decimal amount)
        => Customs.RecordPaymentAsync(company.TenantId, null, new RecordCustomsPaymentRequest(
            assessmentId, amount, "PKR", 1m, DateTime.UtcNow, "BankTransfer", null, null, CustomsPaymentStatus.Completed));

    private Task<int> ReleaseAsync(TenantSeed company, int declarationId)
        => Customs.RecordReleaseAsync(company.TenantId, null, new RecordCustomsReleaseRequest(declarationId, "REL-1", null, DateTime.UtcNow, null));

    private Task<bool> MoveAsync(TenantSeed company, int shipmentId, CargoShipmentStatus to)
        => Shipments.AddTrackingEventAsync(company.TenantId, shipmentId, null, new AddCargoTrackingEventRequest(to, null, null, "Web"));

    private Task<int> ScheduleAsync(TenantSeed company, int shipmentId)
        => Operations.ScheduleDeliveryAsync(company.TenantId, null, new ScheduleCargoDeliveryRequest(shipmentId, "Sample address", "Lahore", null, null, null, null, null));

    private Task<bool> CompleteAsync(TenantSeed company, int deliveryId)
        => Operations.CompleteDeliveryAsync(company.TenantId, deliveryId, null, new CompleteCargoDeliveryRequest("Sample Receiver", null, null, null));

    private async Task<string> StatusAsync(int shipmentId)
    {
        await using var db = fixture.OpenDb();
        return (await db.ExecuteScalarAsync<string>("SELECT Status FROM Cargo.Shipments WHERE Id = @shipmentId", new { shipmentId }))!;
    }

    [TravelLiveSqlFact]
    public async Task Goods_are_not_released_until_the_duty_is_paid_in_full()
    {
        var shipment = await ShipmentAsync(fixture.A);
        var declaration = await DeclarationAsync(fixture.A, shipment, CustomsChannel.Green);
        await AssessmentAsync(fixture.A, declaration, 500m, estimated: true); // an estimate is not a bill
        var assessment = await AssessmentAsync(fixture.A, declaration, 1000m);

        await PayAsync(fixture.A, assessment, 400m);
        (await StatusAsync(shipment)).Should().Be("DutyPending");
        await FluentActions.Awaiting(() => ReleaseAsync(fixture.A, declaration)).Should().ThrowAsync<ConflictException>().WithMessage("*not fully paid*");
        await FluentActions.Awaiting(() => MoveAsync(fixture.A, shipment, CargoShipmentStatus.CargoReleased)).Should().ThrowAsync<ConflictException>();

        await PayAsync(fixture.A, assessment, 600m);
        (await StatusAsync(shipment)).Should().Be("CustomsApproved", "green channel goods need no examination");
        await ReleaseAsync(fixture.A, declaration);
        (await StatusAsync(shipment)).Should().Be("CargoReleased");
    }

    [TravelLiveSqlFact]
    public async Task Paid_goods_outside_the_green_channel_wait_for_their_examination()
    {
        var shipment = await ShipmentAsync(fixture.A);
        var declaration = await DeclarationAsync(fixture.A, shipment, CustomsChannel.Red);
        await PayAsync(fixture.A, await AssessmentAsync(fixture.A, declaration, 1000m), 1000m);

        (await StatusAsync(shipment)).Should().Be("Examination");
    }

    [TravelLiveSqlFact]
    public async Task A_second_unpaid_assessment_keeps_the_shipment_pending()
    {
        var shipment = await ShipmentAsync(fixture.A);
        var declaration = await DeclarationAsync(fixture.A, shipment, CustomsChannel.Green);
        var first = await AssessmentAsync(fixture.A, declaration, 1000m);
        await AssessmentAsync(fixture.A, declaration, 200m);

        await PayAsync(fixture.A, first, 1000m);

        (await StatusAsync(shipment)).Should().Be("DutyPending");
    }

    [TravelLiveSqlFact]
    public async Task A_truck_may_be_booked_early_but_delivers_only_released_goods_and_only_once()
    {
        var shipment = await ShipmentAsync(fixture.A);
        var declaration = await DeclarationAsync(fixture.A, shipment, CustomsChannel.Green);
        var delivery = await ScheduleAsync(fixture.A, shipment);
        (await StatusAsync(shipment)).Should().Be("UnderAssessment", "booking a truck does not release the goods");
        await FluentActions.Awaiting(() => CompleteAsync(fixture.A, delivery)).Should().ThrowAsync<ConflictException>().WithMessage("*not released*");

        await ReleaseAsync(fixture.A, declaration);
        (await CompleteAsync(fixture.A, delivery)).Should().BeTrue();
        (await StatusAsync(shipment)).Should().Be("Delivered");
        await FluentActions.Awaiting(() => CompleteAsync(fixture.A, delivery)).Should().ThrowAsync<ConflictException>().WithMessage("*already completed*");
        await FluentActions.Awaiting(() => MoveAsync(fixture.A, shipment, CargoShipmentStatus.InTransit)).Should().ThrowAsync<ConflictException>();
    }

    [TravelLiveSqlFact]
    public async Task A_hold_is_not_a_way_around_the_order()
    {
        var shipment = await ShipmentAsync(fixture.A);
        await MoveAsync(fixture.A, shipment, CargoShipmentStatus.InTransit);
        await MoveAsync(fixture.A, shipment, CargoShipmentStatus.OnHold);
        await MoveAsync(fixture.A, shipment, CargoShipmentStatus.OnHold); // a note while on hold keeps the earlier status

        await FluentActions.Awaiting(() => MoveAsync(fixture.A, shipment, CargoShipmentStatus.OutForDelivery)).Should().ThrowAsync<ConflictException>();
        (await MoveAsync(fixture.A, shipment, CargoShipmentStatus.Arrived)).Should().BeTrue();
    }

    [TravelLiveSqlFact]
    public async Task Another_company_can_neither_move_nor_deliver_the_goods()
    {
        var shipment = await ShipmentAsync(fixture.A);
        var delivery = await ScheduleAsync(fixture.A, shipment);

        (await MoveAsync(fixture.B, shipment, CargoShipmentStatus.InTransit)).Should().BeFalse();
        (await CompleteAsync(fixture.B, delivery)).Should().BeFalse();
        (await StatusAsync(shipment)).Should().Be("DeliveryPending");
    }

    [TravelLiveSqlFact]
    public async Task Form_defaults_come_from_the_company_and_only_from_that_company()
    {
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            DELETE FROM TenantBranding WHERE TenantId IN (@A, @B);
            INSERT INTO TenantBranding (TenantId, Country, CurrencyCode) VALUES (@A, N'Saudi Arabia', N'sar');
            """, new { A = fixture.A.TenantId, B = fixture.B.TenantId });

        var a = await Operations.GetCompanyDefaultsAsync(fixture.A.TenantId);
        var b = await Operations.GetCompanyDefaultsAsync(fixture.B.TenantId);

        a.Should().BeEquivalentTo(new CargoCompanyDefaultsDto { Country = "Saudi Arabia", CurrencyCode = "SAR" });
        b.Should().BeEquivalentTo(new CargoCompanyDefaultsDto(), "a company that has not set them is asked, not guessed");
    }
}
