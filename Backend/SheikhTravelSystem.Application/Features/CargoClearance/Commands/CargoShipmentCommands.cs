using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Commands;

public sealed record CreateCargoShipmentCommand(
    int ImporterId,
    int? BranchId,
    CargoTransportMode TransportMode,
    string? CargoDescription,
    string? OriginCountry,
    string? OriginCity,
    string DestinationCity,
    string? AwbNumber,
    string? BlNumber,
    string? RoadConsignmentNo,
    string? FreightPartnerName,
    decimal? GrossWeight,
    decimal? NetWeight,
    decimal? VolumeCbm,
    int PackageCount,
    DateTime BookingDate,
    DateTime? EstimatedArrival,
    string CurrencyCode = "PKR",
    string? Notes = null,
    IReadOnlyList<CreateCargoPackageItem>? Packages = null) : IRequest<int>;

public sealed class CreateCargoShipmentCommandValidator : AbstractValidator<CreateCargoShipmentCommand>
{
    public CreateCargoShipmentCommandValidator()
    {
        RuleFor(x => x.ImporterId).GreaterThan(0);
        RuleFor(x => x.DestinationCity).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PackageCount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.GrossWeight).GreaterThanOrEqualTo(0).When(x => x.GrossWeight.HasValue);
        RuleFor(x => x.NetWeight).GreaterThanOrEqualTo(0).When(x => x.NetWeight.HasValue);
        RuleFor(x => x.VolumeCbm).GreaterThanOrEqualTo(0).When(x => x.VolumeCbm.HasValue);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);

        When(x => x.TransportMode == CargoTransportMode.Air, () =>
            RuleFor(x => x.AwbNumber).NotEmpty().WithMessage("AWB Number is required for Air freight."));

        When(x => x.TransportMode == CargoTransportMode.Sea, () =>
            RuleFor(x => x.BlNumber).NotEmpty().WithMessage("BL Number is required for Sea freight."));

        When(x => x.TransportMode == CargoTransportMode.Road, () =>
            RuleFor(x => x.RoadConsignmentNo).NotEmpty().WithMessage("Road Consignment No is required for Road freight."));

        When(x => x.Packages is { Count: > 0 }, () =>
        {
            RuleForEach(x => x.Packages!).ChildRules(pkg =>
            {
                pkg.RuleFor(p => p.PackageType).NotEmpty().MaximumLength(50);
                pkg.RuleFor(p => p.Quantity).GreaterThan(0);
            });
        });
    }
}

public sealed class CreateCargoShipmentCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoShipmentCommand, int>
{
    public async Task<int> Handle(CreateCargoShipmentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateShipmentAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoShipmentRequest(
                request.ImporterId,
                request.BranchId,
                request.TransportMode,
                request.CargoDescription?.Trim(),
                request.OriginCountry?.Trim(),
                request.OriginCity?.Trim(),
                request.DestinationCity.Trim(),
                request.AwbNumber?.Trim(),
                request.BlNumber?.Trim(),
                request.RoadConsignmentNo?.Trim(),
                request.FreightPartnerName?.Trim(),
                request.GrossWeight,
                request.NetWeight,
                request.VolumeCbm,
                request.PackageCount,
                request.BookingDate.Date,
                request.EstimatedArrival,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.Notes?.Trim(),
                request.Packages ?? []),
            ct);

        await auditService.LogAsync("Created", "CargoShipment", id, ct);
        return id;
    }
}

public sealed record AddCargoTrackingEventCommand(
    int ShipmentId,
    CargoShipmentStatus NewStatus,
    string? Remarks,
    string? Location,
    string Source = "Web") : IRequest<bool>;

public sealed class AddCargoTrackingEventCommandValidator : AbstractValidator<AddCargoTrackingEventCommand>
{
    public AddCargoTrackingEventCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.NewStatus).IsInEnum();
        RuleFor(x => x.Source).Must(s => s is "Web" or "Mobile" or "System");
        RuleFor(x => x.Location).MaximumLength(200);
        RuleFor(x => x.Remarks).MaximumLength(1000);
    }
}

public sealed class AddCargoTrackingEventCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<AddCargoTrackingEventCommand, bool>
{
    public async Task<bool> Handle(AddCargoTrackingEventCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.AddTrackingEventAsync(
            tenantId,
            request.ShipmentId,
            currentUser.UserId,
            new AddCargoTrackingEventRequest(
                request.NewStatus,
                request.Remarks?.Trim(),
                request.Location?.Trim(),
                request.Source),
            ct);

        if (ok)
            await auditService.LogAsync($"StatusChanged:{request.NewStatus}", "CargoShipment", request.ShipmentId, ct);

        return ok;
    }
}

public sealed record CreateCargoFollowUpTaskCommand(
    int ShipmentId,
    string TaskTitle,
    string TargetParty = "Importer",
    int? AssignedToUserId = null,
    CargoTaskPriority Priority = CargoTaskPriority.Medium,
    DateTime? DueDate = null,
    string? Remarks = null) : IRequest<int>;

public sealed class CreateCargoFollowUpTaskCommandValidator : AbstractValidator<CreateCargoFollowUpTaskCommand>
{
    public CreateCargoFollowUpTaskCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.TaskTitle).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TargetParty).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Priority).IsInEnum();
    }
}

public sealed class CreateCargoFollowUpTaskCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoFollowUpTaskCommand, int>
{
    public async Task<int> Handle(CreateCargoFollowUpTaskCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateFollowUpTaskAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoFollowUpTaskRequest(
                request.ShipmentId,
                request.TaskTitle.Trim(),
                request.TargetParty.Trim(),
                request.AssignedToUserId,
                request.Priority,
                request.DueDate,
                request.Remarks?.Trim()),
            ct);

        await auditService.LogAsync("Created", "CargoFollowUpTask", id, ct);
        return id;
    }
}

public sealed record UpdateCargoFollowUpTaskStatusCommand(
    int TaskId,
    CargoTaskStatus Status,
    string? Remarks) : IRequest<bool>;

public sealed class UpdateCargoFollowUpTaskStatusCommandValidator : AbstractValidator<UpdateCargoFollowUpTaskStatusCommand>
{
    public UpdateCargoFollowUpTaskStatusCommandValidator()
    {
        RuleFor(x => x.TaskId).GreaterThan(0);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Remarks).MaximumLength(1000);
    }
}

public sealed class UpdateCargoFollowUpTaskStatusCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    IAuditService auditService) : IRequestHandler<UpdateCargoFollowUpTaskStatusCommand, bool>
{
    public async Task<bool> Handle(UpdateCargoFollowUpTaskStatusCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.UpdateFollowUpTaskStatusAsync(
            tenantId,
            request.TaskId,
            request.Status.ToString(),
            request.Remarks?.Trim(),
            ct);

        if (ok)
            await auditService.LogAsync($"TaskStatus:{request.Status}", "CargoFollowUpTask", request.TaskId, ct);

        return ok;
    }
}

public sealed record CreateCargoDemurrageCommand(
    int ShipmentId,
    string PortOrAirport,
    int FreeDays,
    DateTime ArrivedAt,
    decimal DailyRate,
    string CurrencyCode = "PKR",
    string? Remarks = null) : IRequest<int>;

public sealed class CreateCargoDemurrageCommandValidator : AbstractValidator<CreateCargoDemurrageCommand>
{
    public CreateCargoDemurrageCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.PortOrAirport).NotEmpty().MaximumLength(150);
        RuleFor(x => x.FreeDays).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DailyRate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
    }
}

public sealed class CreateCargoDemurrageCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoDemurrageCommand, int>
{
    public async Task<int> Handle(CreateCargoDemurrageCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateDemurrageRecordAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoDemurrageRequest(
                request.ShipmentId,
                request.PortOrAirport.Trim(),
                request.FreeDays,
                request.ArrivedAt,
                request.DailyRate,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.Remarks?.Trim()),
            ct);

        await auditService.LogAsync("Created", "CargoDemurrageRecord", id, ct);
        return id;
    }
}
