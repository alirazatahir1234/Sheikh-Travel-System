using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record AddTenantDomainCommand(int TenantId, string Hostname) : IRequest<ApiResponse<TenantDomainDto>>;

public class AddTenantDomainCommandValidator : AbstractValidator<AddTenantDomainCommand>
{
    public AddTenantDomainCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Hostname)
            .Must(h => TenantDomainRules.Normalize(h) is not null)
            .WithMessage("Enter a domain like fleet.yourcompany.com (no http://, no path).")
            .Must(h => TenantDomainRules.Normalize(h) is not { } n || !TenantDomainRules.IsReserved(n))
            .WithMessage("This domain belongs to SheikhGo and cannot be added.");
    }
}

public class AddTenantDomainCommandHandler(
    ITenantDomainRepository domains,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IAuditEngine auditEngine)
    : IRequestHandler<AddTenantDomainCommand, ApiResponse<TenantDomainDto>>
{
    public async Task<ApiResponse<TenantDomainDto>> Handle(AddTenantDomainCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var hostname = TenantDomainRules.Normalize(request.Hostname)!;

        if (await domains.CountAsync(request.TenantId, cancellationToken) >= TenantDomainRules.MaxDomainsPerCompany)
            return ApiResponse<TenantDomainDto>.FailResponse($"A company can have at most {TenantDomainRules.MaxDomainsPerCompany} domains.");

        // Do not say which company owns it.
        if (await domains.HostnameExistsAsync(hostname, cancellationToken))
            return ApiResponse<TenantDomainDto>.FailResponse("This domain is already registered on SheikhGo.");

        var id = await domains.AddAsync(request.TenantId, hostname, TenantDomainRules.NewToken(), currentUser.UserId, cancellationToken);
        var row = await domains.GetAsync(request.TenantId, id, cancellationToken);

        await auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: AuditEventKeys.DomainAdd,
            EntityType: "TenantDomain",
            EntityId: id,
            Action: "Add",
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { hostname }),
            Success: true,
            Message: $"Custom domain {hostname} added (pending verification)",
            TenantId: request.TenantId,
            TargetTenantId: request.TenantId,
            UserId: currentUser.UserId), cancellationToken);

        return ApiResponse<TenantDomainDto>.SuccessResponse(TenantDomainRules.ToDto(row!), "Domain added. Publish the TXT record, then verify.");
    }
}
