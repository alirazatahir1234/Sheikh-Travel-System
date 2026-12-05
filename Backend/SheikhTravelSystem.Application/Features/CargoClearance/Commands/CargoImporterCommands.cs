using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Commands;

public sealed record CreateCargoImporterCommand(
    string ImporterCode,
    string CompanyName,
    string? ContactPerson,
    string? Ntn,
    string? Strn,
    string? Cnic,
    string? Email,
    string? Mobile,
    string? WhatsApp,
    string? Address,
    string? City,
    string Country = "Pakistan",
    string CustomerType = "Company",
    decimal CreditLimit = 0m,
    string CurrencyCode = "PKR",
    int PaymentTermsDays = 0) : IRequest<int>;

public sealed class CreateCargoImporterCommandValidator : AbstractValidator<CreateCargoImporterCommand>
{
    public CreateCargoImporterCommandValidator()
    {
        RuleFor(x => x.ImporterCode).NotEmpty().MaximumLength(30);
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.CustomerType).Must(t => t is "Individual" or "Company")
            .WithMessage("CustomerType must be Individual or Company.");
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PaymentTermsDays).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

public sealed class CreateCargoImporterCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoImporterCommand, int>
{
    public async Task<int> Handle(CreateCargoImporterCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateImporterAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoImporterRequest(
                request.ImporterCode.Trim().ToUpperInvariant(),
                request.CompanyName.Trim(),
                request.ContactPerson?.Trim(),
                request.Ntn?.Trim(),
                request.Strn?.Trim(),
                request.Cnic?.Trim(),
                request.Email?.Trim(),
                request.Mobile?.Trim(),
                request.WhatsApp?.Trim(),
                request.Address?.Trim(),
                request.City?.Trim(),
                request.Country.Trim(),
                request.CustomerType,
                currentUser.HasPermission(CargoClearancePermissions.FinanceManage)
                    ? request.CreditLimit
                    : 0m,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.PaymentTermsDays),
            ct);

        await auditService.LogAsync("Created", "CargoImporter", id, ct);
        return id;
    }
}

public sealed record UpdateCargoImporterCommand(
    int Id,
    string CompanyName,
    string? ContactPerson,
    string? Ntn,
    string? Strn,
    string? Cnic,
    string? Email,
    string? Mobile,
    string? WhatsApp,
    string? Address,
    string? City,
    string Country,
    string CustomerType,
    decimal CreditLimit,
    string CurrencyCode,
    int PaymentTermsDays,
    bool IsActive) : IRequest<bool>;

public sealed class UpdateCargoImporterCommandValidator : AbstractValidator<UpdateCargoImporterCommand>
{
    public UpdateCargoImporterCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.CustomerType).Must(t => t is "Individual" or "Company");
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PaymentTermsDays).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

public sealed class UpdateCargoImporterCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<UpdateCargoImporterCommand, bool>
{
    public async Task<bool> Handle(UpdateCargoImporterCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var updated = await repository.UpdateImporterAsync(
            tenantId,
            request.Id,
            currentUser.UserId,
            currentUser.HasPermission(CargoClearancePermissions.FinanceManage),
            new UpdateCargoImporterRequest(
                request.CompanyName.Trim(),
                request.ContactPerson?.Trim(),
                request.Ntn?.Trim(),
                request.Strn?.Trim(),
                request.Cnic?.Trim(),
                request.Email?.Trim(),
                request.Mobile?.Trim(),
                request.WhatsApp?.Trim(),
                request.Address?.Trim(),
                request.City?.Trim(),
                request.Country.Trim(),
                request.CustomerType,
                request.CreditLimit,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.PaymentTermsDays,
                request.IsActive),
            ct);

        if (updated)
            await auditService.LogAsync("Updated", "CargoImporter", request.Id, ct);

        return updated;
    }
}

public sealed record DeleteCargoImporterCommand(int Id) : IRequest<bool>;

public sealed class DeleteCargoImporterCommandValidator : AbstractValidator<DeleteCargoImporterCommand>
{
    public DeleteCargoImporterCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}

public sealed class DeleteCargoImporterCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<DeleteCargoImporterCommand, bool>
{
    public async Task<bool> Handle(DeleteCargoImporterCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var deleted = await repository.SoftDeleteImporterAsync(tenantId, request.Id, currentUser.UserId, ct);
        if (deleted)
            await auditService.LogAsync("Deleted", "CargoImporter", request.Id, ct);
        return deleted;
    }
}

public sealed record CreateCargoPswAuthorizationCommand(
    int ImporterId,
    string PswTraderId,
    string? ClearingAgentNtn,
    string AuthorizationRef,
    DateTime ValidFrom,
    DateTime? ValidTo,
    string? Notes) : IRequest<int>;

public sealed class CreateCargoPswAuthorizationCommandValidator : AbstractValidator<CreateCargoPswAuthorizationCommand>
{
    public CreateCargoPswAuthorizationCommandValidator()
    {
        RuleFor(x => x.ImporterId).GreaterThan(0);
        RuleFor(x => x.PswTraderId).NotEmpty().MaximumLength(80);
        RuleFor(x => x.AuthorizationRef).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ValidTo)
            .GreaterThanOrEqualTo(x => x.ValidFrom)
            .When(x => x.ValidTo.HasValue)
            .WithMessage("ValidTo cannot be earlier than ValidFrom.");
    }
}

public sealed class CreateCargoPswAuthorizationCommandHandler(
    ICargoShipmentRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCargoPswAuthorizationCommand, int>
{
    public async Task<int> Handle(CreateCargoPswAuthorizationCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreatePswAuthorizationAsync(
            tenantId,
            currentUser.UserId,
            new CreateCargoPswAuthRequest(
                request.ImporterId,
                request.PswTraderId.Trim(),
                request.ClearingAgentNtn?.Trim(),
                request.AuthorizationRef.Trim(),
                request.ValidFrom.Date,
                request.ValidTo?.Date,
                request.Notes?.Trim()),
            ct);

        await auditService.LogAsync("Created", "CargoPswAuthorization", id, ct);
        return id;
    }
}
