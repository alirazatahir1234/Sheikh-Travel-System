using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Commands;

public sealed record CreateCargoWarehouseReceiptCommand(
    int ShipmentId,
    string WarehouseName,
    string? StorageLocation,
    int ReceivedPackages,
    int DamagedPackages = 0,
    int ShortPackages = 0,
    string? ConditionNotes = null) : IRequest<int>;

public sealed class CreateCargoWarehouseReceiptCommandValidator : AbstractValidator<CreateCargoWarehouseReceiptCommand>
{
    public CreateCargoWarehouseReceiptCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.WarehouseName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.StorageLocation).MaximumLength(100);
        RuleFor(x => x.ReceivedPackages).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DamagedPackages).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ShortPackages).GreaterThanOrEqualTo(0);
    }
}

public sealed class CreateCargoWarehouseReceiptCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoWarehouseReceiptCommand, int>
{
    public async Task<int> Handle(CreateCargoWarehouseReceiptCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateWarehouseReceiptAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoWarehouseReceiptRequest(
                request.ShipmentId,
                request.WarehouseName.Trim(),
                request.StorageLocation?.Trim(),
                request.ReceivedPackages,
                request.DamagedPackages,
                request.ShortPackages,
                request.ConditionNotes?.Trim()),
            ct);

        await auditService.LogAsync("Received", "CargoWarehouseReceipt", id, ct);
        return id;
    }
}

public sealed record HandoverCargoWarehouseReceiptCommand(int ReceiptId, string HandedOverTo) : IRequest<bool>;

public sealed class HandoverCargoWarehouseReceiptCommandValidator : AbstractValidator<HandoverCargoWarehouseReceiptCommand>
{
    public HandoverCargoWarehouseReceiptCommandValidator()
    {
        RuleFor(x => x.ReceiptId).GreaterThan(0);
        RuleFor(x => x.HandedOverTo).NotEmpty().MaximumLength(150);
    }
}

public sealed class HandoverCargoWarehouseReceiptCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    IAuditService auditService) : IRequestHandler<HandoverCargoWarehouseReceiptCommand, bool>
{
    public async Task<bool> Handle(HandoverCargoWarehouseReceiptCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.HandoverWarehouseReceiptAsync(
            tenantId, request.ReceiptId, request.HandedOverTo.Trim(), ct);
        if (ok)
            await auditService.LogAsync("HandedOver", "CargoWarehouseReceipt", request.ReceiptId, ct);
        return ok;
    }
}

public sealed record ScheduleCargoDeliveryCommand(
    int ShipmentId,
    string DeliveryAddress,
    string? City,
    string? VehicleNo,
    string? DriverName,
    string? DriverPhone,
    DateTime? ScheduledDate,
    string? Remarks) : IRequest<int>;

public sealed class ScheduleCargoDeliveryCommandValidator : AbstractValidator<ScheduleCargoDeliveryCommand>
{
    public ScheduleCargoDeliveryCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.DeliveryAddress).NotEmpty().MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.VehicleNo).MaximumLength(50);
        RuleFor(x => x.DriverName).MaximumLength(150);
        RuleFor(x => x.DriverPhone).MaximumLength(30);
    }
}

public sealed class ScheduleCargoDeliveryCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<ScheduleCargoDeliveryCommand, int>
{
    public async Task<int> Handle(ScheduleCargoDeliveryCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.ScheduleDeliveryAsync(
            tenantId,
            currentUser.UserId,
            new ScheduleCargoDeliveryRequest(
                request.ShipmentId,
                request.DeliveryAddress.Trim(),
                request.City?.Trim(),
                request.VehicleNo?.Trim(),
                request.DriverName?.Trim(),
                request.DriverPhone?.Trim(),
                request.ScheduledDate,
                request.Remarks?.Trim()),
            ct);

        await auditService.LogAsync("Scheduled", "CargoDelivery", id, ct);
        return id;
    }
}

public sealed record CompleteCargoDeliveryCommand(
    int DeliveryId,
    string ReceivedBy,
    string? SignatureStorageKey,
    string? PhotoStorageKey,
    string? Remarks) : IRequest<bool>;

public sealed class CompleteCargoDeliveryCommandValidator : AbstractValidator<CompleteCargoDeliveryCommand>
{
    public CompleteCargoDeliveryCommandValidator()
    {
        RuleFor(x => x.DeliveryId).GreaterThan(0);
        RuleFor(x => x.ReceivedBy).NotEmpty().MaximumLength(150);
        RuleFor(x => x.SignatureStorageKey).MaximumLength(500);
        RuleFor(x => x.PhotoStorageKey).MaximumLength(500);
    }
}

public sealed class CompleteCargoDeliveryCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CompleteCargoDeliveryCommand, bool>
{
    public async Task<bool> Handle(CompleteCargoDeliveryCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.CompleteDeliveryAsync(
            tenantId,
            request.DeliveryId,
            currentUser.UserId,
            new CompleteCargoDeliveryRequest(
                request.ReceivedBy.Trim(),
                request.SignatureStorageKey?.Trim(),
                request.PhotoStorageKey?.Trim(),
                request.Remarks?.Trim()),
            ct);

        if (ok)
            await auditService.LogAsync("Delivered", "CargoDelivery", request.DeliveryId, ct);

        return ok;
    }
}

public sealed record UpsertCargoNotificationRuleCommand(
    string EventCode,
    string Channel,
    string RecipientRole,
    bool IsEnabled,
    string? TemplateText) : IRequest<int>;

public sealed class UpsertCargoNotificationRuleCommandValidator : AbstractValidator<UpsertCargoNotificationRuleCommand>
{
    public UpsertCargoNotificationRuleCommandValidator()
    {
        RuleFor(x => x.EventCode).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Channel).Must(c => c is "WhatsApp" or "SMS" or "Email" or "Push" or "InApp");
        RuleFor(x => x.RecipientRole).NotEmpty().MaximumLength(30);
        RuleFor(x => x.TemplateText).MaximumLength(1000);
    }
}

public sealed class UpsertCargoNotificationRuleCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    IAuditService auditService) : IRequestHandler<UpsertCargoNotificationRuleCommand, int>
{
    public async Task<int> Handle(UpsertCargoNotificationRuleCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.UpsertNotificationRuleAsync(
            tenantId,
            new UpsertCargoNotificationRuleRequest(
                request.EventCode.Trim(),
                request.Channel,
                request.RecipientRole.Trim(),
                request.IsEnabled,
                request.TemplateText?.Trim()),
            ct);

        await auditService.LogAsync("Upserted", "CargoNotificationRule", id, ct);
        return id;
    }
}

public sealed record SendCargoStatusNotificationCommand(
    int ShipmentId,
    string Title,
    string Message,
    string Channel = "WhatsApp",
    string? Phone = null,
    string? Email = null) : IRequest<int>;

public sealed class SendCargoStatusNotificationCommandValidator : AbstractValidator<SendCargoStatusNotificationCommand>
{
    public SendCargoStatusNotificationCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Message).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Channel).Must(c => c is "WhatsApp" or "SMS" or "Email" or "Push" or "InApp");
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

public sealed class SendCargoStatusNotificationCommandHandler(
    ICargoShipmentRepository shipmentRepository,
    INotificationService notificationService,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<SendCargoStatusNotificationCommand, int>
{
    public async Task<int> Handle(SendCargoStatusNotificationCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        if (!await shipmentRepository.ShipmentExistsAsync(tenantId, request.ShipmentId, ct))
            throw new NotFoundException("Shipment", request.ShipmentId);

        var notifId = await notificationService.CreateAndDispatchAsync(
            new NotificationCreateOptions(
                UserId: currentUser.UserId,
                TenantId: tenantId,
                Title: request.Title.Trim(),
                Message: request.Message.Trim(),
                Type: NotificationType.TripUpdated,
                ReferenceId: request.ShipmentId,
                Priority: 2,
                Channel: request.Channel,
                SendNow: true,
                Email: request.Email?.Trim(),
                Phone: request.Phone?.Trim(),
                Module: "CARGO_CLEARANCE"),
            ct);

        await auditService.LogAsync($"Notified:{request.Channel}", "CargoShipment", request.ShipmentId, ct);
        return notifId;
    }
}

public sealed record CreateCargoExchangeRateCommand(
    string FromCurrency,
    string ToCurrency,
    decimal Rate,
    DateTime EffectiveDate) : IRequest<int>;

public sealed class CreateCargoExchangeRateCommandValidator : AbstractValidator<CreateCargoExchangeRateCommand>
{
    public CreateCargoExchangeRateCommandValidator()
    {
        RuleFor(x => x.FromCurrency).NotEmpty().Length(3, 10);
        RuleFor(x => x.ToCurrency).NotEmpty().Length(3, 10);
        RuleFor(x => x.Rate).GreaterThan(0);
    }
}

public sealed class CreateCargoExchangeRateCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoExchangeRateCommand, int>
{
    public async Task<int> Handle(CreateCargoExchangeRateCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateExchangeRateAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoExchangeRateRequest(
                request.FromCurrency.Trim().ToUpperInvariant(),
                request.ToCurrency.Trim().ToUpperInvariant(),
                request.Rate,
                request.EffectiveDate.Date),
            ct);

        await auditService.LogAsync("Created", "CargoExchangeRate", id, ct);
        return id;
    }
}

public sealed record CreateCargoChargeCategoryCommand(
    string CategoryCode,
    string CategoryName,
    bool IsPassThrough = false,
    string DefaultCurrencyCode = "PKR") : IRequest<int>;

public sealed class CreateCargoChargeCategoryCommandValidator : AbstractValidator<CreateCargoChargeCategoryCommand>
{
    public CreateCargoChargeCategoryCommandValidator()
    {
        RuleFor(x => x.CategoryCode).NotEmpty().MaximumLength(40);
        RuleFor(x => x.CategoryName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.DefaultCurrencyCode).NotEmpty().Length(3, 10);
    }
}

public sealed class CreateCargoChargeCategoryCommandHandler(
    ICargoOperationsRepository repository,
    ITenantContext tenantContext,
    IAuditService auditService) : IRequestHandler<CreateCargoChargeCategoryCommand, int>
{
    public async Task<int> Handle(CreateCargoChargeCategoryCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateChargeCategoryAsync(
            tenantId,
            new CreateCargoChargeCategoryRequest(
                request.CategoryCode.Trim().ToUpperInvariant(),
                request.CategoryName.Trim(),
                request.IsPassThrough,
                request.DefaultCurrencyCode.Trim().ToUpperInvariant()),
            ct);

        await auditService.LogAsync("Created", "CargoChargeCategory", id, ct);
        return id;
    }
}
