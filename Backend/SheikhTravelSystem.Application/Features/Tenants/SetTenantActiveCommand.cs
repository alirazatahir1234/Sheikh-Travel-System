using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Tenants;

/// <summary>
/// Switches a company off (its users can't sign in and every request is refused) or back on.
/// Platform staff only, with a reason; the audit row is written in the same transaction, so the
/// change never happens without it. SheikhGo's own company can't be switched off.
/// </summary>
public record SetTenantActiveCommand(int TenantId, bool IsActive, string Reason)
    : IRequest<ApiResponse<bool>>;

public class SetTenantActiveCommandValidator : AbstractValidator<SetTenantActiveCommand>
{
    public const int ReasonMinLength = 3;
    public const int ReasonMaxLength = 480;

    public SetTenantActiveCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length >= ReasonMinLength)
            .WithMessage("Give a reason (at least 3 characters).")
            .MaximumLength(ReasonMaxLength).WithMessage($"Keep the reason under {ReasonMaxLength} characters.");
    }
}

public class SetTenantActiveCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine)
    : IRequestHandler<SetTenantActiveCommand, ApiResponse<bool>>
{
    public const string PlatformCompanyRefused = "SheikhGo's own company can't be switched off.";

    public async Task<ApiResponse<bool>> Handle(SetTenantActiveCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        if (request.TenantId == PlatformTenant.Id && !request.IsActive)
            return ApiResponse<bool>.FailResponse(PlatformCompanyRefused);

        // Guard: an archived company must be restored first (409, not 404).
        var archiveCheck = await platformRepository.GetTenantArchiveCheckAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);
        if (archiveCheck.DeletedAt is not null)
            throw new ConflictException("Restore the company first.", "company_archived");

        var reason = request.Reason.Trim();
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var before = await platformRepository.SetTenantActiveAsync(
                connection, tx, request.TenantId, request.IsActive, cancellationToken)
                ?? throw new NotFoundException("Tenant", request.TenantId);

            if (before == request.IsActive)
            {
                tx.Rollback();
                return ApiResponse<bool>.SuccessResponse(true,
                    request.IsActive ? "The company is already switched on." : "The company is already switched off.");
            }

            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: request.IsActive ? TenantAuditEventKeys.Activate : TenantAuditEventKeys.Deactivate,
                EntityType: "Tenant",
                EntityId: request.TenantId,
                Action: request.IsActive ? "Activate" : "Deactivate",
                OldValues: JsonSerializer.Serialize(new { isActive = before }),
                NewValues: JsonSerializer.Serialize(new { isActive = request.IsActive, reason }),
                Success: true,
                Message: request.IsActive ? "Company switched on by SheikhGo staff" : "Company switched off by SheikhGo staff",
                TenantId: request.TenantId,
                TargetTenantId: request.TenantId,
                FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<bool>.SuccessResponse(true,
            request.IsActive ? "Company switched on." : "Company switched off.");
    }
}
