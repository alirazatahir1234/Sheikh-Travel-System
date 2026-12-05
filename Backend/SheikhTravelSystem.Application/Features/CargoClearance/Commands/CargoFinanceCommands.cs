using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Commands;

public sealed record CreateCargoInvoiceCommand(
    int ShipmentId,
    string InvoiceType,
    DateTime InvoiceDate,
    DateTime? DueDate,
    string CurrencyCode,
    decimal ExchangeRate,
    decimal TaxAmount,
    decimal DiscountAmount,
    string? Notes,
    IReadOnlyList<CreateCargoInvoiceLineInput> Lines) : IRequest<int>;

public sealed class CreateCargoInvoiceCommandValidator : AbstractValidator<CreateCargoInvoiceCommand>
{
    public CreateCargoInvoiceCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.InvoiceType).NotEmpty().MaximumLength(40);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.ExchangeRate).GreaterThan(0);
        RuleFor(x => x.TaxAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DiscountAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.Description).NotEmpty().MaximumLength(500);
            line.RuleFor(l => l.Quantity).GreaterThan(0);
            line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0);
        });
    }
}

public sealed class CreateCargoInvoiceCommandHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoInvoiceCommand, int>
{
    public async Task<int> Handle(CreateCargoInvoiceCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateInvoiceAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoInvoiceRequest(
                request.ShipmentId,
                request.InvoiceType.Trim(),
                request.InvoiceDate.Date,
                request.DueDate?.Date,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.ExchangeRate,
                request.TaxAmount,
                request.DiscountAmount,
                request.Notes?.Trim(),
                request.Lines),
            ct);

        await auditService.LogAsync("Created", "CargoInvoice", id, ct);
        return id;
    }
}

public sealed record RecordCargoCustomerPaymentCommand(
    int InvoiceId,
    decimal Amount,
    string CurrencyCode,
    decimal ExchangeRate,
    DateTime PaymentDate,
    string PaymentMethod,
    string? ReferenceNo,
    string? Notes) : IRequest<int>;

public sealed class RecordCargoCustomerPaymentCommandValidator : AbstractValidator<RecordCargoCustomerPaymentCommand>
{
    public RecordCargoCustomerPaymentCommandValidator()
    {
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.ExchangeRate).GreaterThan(0);
        RuleFor(x => x.PaymentMethod).NotEmpty().MaximumLength(50);
    }
}

public sealed class RecordCargoCustomerPaymentCommandHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<RecordCargoCustomerPaymentCommand, int>
{
    public async Task<int> Handle(RecordCargoCustomerPaymentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.RecordCustomerPaymentAsync(
            tenantId,
            currentUser.UserId,
            new RecordCargoCustomerPaymentRequest(
                request.InvoiceId,
                request.Amount,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.ExchangeRate,
                request.PaymentDate,
                request.PaymentMethod.Trim(),
                request.ReferenceNo?.Trim(),
                request.Notes?.Trim()),
            ct);

        await auditService.LogAsync("Recorded", "CargoCustomerPayment", id, ct);
        return id;
    }
}

public sealed record AddCargoShipmentChargeCommand(
    int ShipmentId,
    int? PartnerId,
    string ChargeCategory,
    string Description,
    decimal CostAmount,
    decimal BillableAmount,
    string CurrencyCode = "PKR",
    decimal ExchangeRate = 1m,
    bool IsPassThrough = false) : IRequest<int>;

public sealed class AddCargoShipmentChargeCommandValidator : AbstractValidator<AddCargoShipmentChargeCommand>
{
    public AddCargoShipmentChargeCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.PartnerId).GreaterThan(0).When(x => x.PartnerId.HasValue);
        RuleFor(x => x.ChargeCategory).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(400);
        RuleFor(x => x.CostAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BillableAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.ExchangeRate).GreaterThan(0);
    }
}

public sealed class AddCargoShipmentChargeCommandHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<AddCargoShipmentChargeCommand, int>
{
    public async Task<int> Handle(AddCargoShipmentChargeCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.AddShipmentChargeAsync(
            tenantId,
            currentUser.UserId,
            new AddCargoShipmentChargeRequest(
                request.ShipmentId,
                request.PartnerId,
                request.ChargeCategory.Trim(),
                request.Description.Trim(),
                request.CostAmount,
                request.BillableAmount,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.ExchangeRate,
                request.IsPassThrough),
            ct);

        await auditService.LogAsync("Added", "CargoShipmentCharge", id, ct);
        return id;
    }
}

public sealed record CreateCargoPartnerCommand(
    string PartnerCode,
    string Name,
    string PartnerType,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? City,
    string Country = "Pakistan",
    string CurrencyCode = "PKR") : IRequest<int>;

public sealed class CreateCargoPartnerCommandValidator : AbstractValidator<CreateCargoPartnerCommand>
{
    public CreateCargoPartnerCommandValidator()
    {
        RuleFor(x => x.PartnerCode).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PartnerType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

public sealed class CreateCargoPartnerCommandHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoPartnerCommand, int>
{
    public async Task<int> Handle(CreateCargoPartnerCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreatePartnerAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoPartnerRequest(
                request.PartnerCode.Trim().ToUpperInvariant(),
                request.Name.Trim(),
                request.PartnerType.Trim(),
                request.ContactPerson?.Trim(),
                request.Phone?.Trim(),
                request.Email?.Trim(),
                request.City?.Trim(),
                request.Country.Trim(),
                request.CurrencyCode.Trim().ToUpperInvariant()),
            ct);

        await auditService.LogAsync("Created", "CargoPartner", id, ct);
        return id;
    }
}

public sealed record CreateCargoVendorBillCommand(
    int PartnerId,
    int? ShipmentId,
    string BillNumber,
    DateTime BillDate,
    DateTime? DueDate,
    string CurrencyCode,
    decimal ExchangeRate,
    decimal TotalAmount,
    string? Notes) : IRequest<int>;

public sealed class CreateCargoVendorBillCommandValidator : AbstractValidator<CreateCargoVendorBillCommand>
{
    public CreateCargoVendorBillCommandValidator()
    {
        RuleFor(x => x.PartnerId).GreaterThan(0);
        RuleFor(x => x.ShipmentId).GreaterThan(0).When(x => x.ShipmentId.HasValue);
        RuleFor(x => x.BillNumber).NotEmpty().MaximumLength(60);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.ExchangeRate).GreaterThan(0);
        RuleFor(x => x.TotalAmount).GreaterThan(0);
    }
}

public sealed class CreateCargoVendorBillCommandHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoVendorBillCommand, int>
{
    public async Task<int> Handle(CreateCargoVendorBillCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateVendorBillAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoVendorBillRequest(
                request.PartnerId,
                request.ShipmentId,
                request.BillNumber.Trim(),
                request.BillDate.Date,
                request.DueDate?.Date,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.ExchangeRate,
                request.TotalAmount,
                request.Notes?.Trim()),
            ct);

        await auditService.LogAsync("Created", "CargoVendorBill", id, ct);
        return id;
    }
}

public sealed record RecordCargoVendorPaymentCommand(
    int VendorBillId,
    decimal Amount,
    string CurrencyCode,
    decimal ExchangeRate,
    DateTime PaymentDate,
    string PaymentMethod,
    string? ReferenceNo,
    string? Notes) : IRequest<int>;

public sealed class RecordCargoVendorPaymentCommandValidator : AbstractValidator<RecordCargoVendorPaymentCommand>
{
    public RecordCargoVendorPaymentCommandValidator()
    {
        RuleFor(x => x.VendorBillId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.ExchangeRate).GreaterThan(0);
        RuleFor(x => x.PaymentMethod).NotEmpty().MaximumLength(50);
    }
}

public sealed class RecordCargoVendorPaymentCommandHandler(
    ICargoFinanceRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<RecordCargoVendorPaymentCommand, int>
{
    public async Task<int> Handle(RecordCargoVendorPaymentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.RecordVendorPaymentAsync(
            tenantId,
            currentUser.UserId,
            new RecordCargoVendorPaymentRequest(
                request.VendorBillId,
                request.Amount,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.ExchangeRate,
                request.PaymentDate,
                request.PaymentMethod.Trim(),
                request.ReferenceNo?.Trim(),
                request.Notes?.Trim()),
            ct);

        await auditService.LogAsync("Recorded", "CargoVendorPayment", id, ct);
        return id;
    }
}
