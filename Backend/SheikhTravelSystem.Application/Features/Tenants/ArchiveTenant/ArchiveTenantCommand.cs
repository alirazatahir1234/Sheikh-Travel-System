using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants.ArchiveTenant;

/// <summary>
/// Archives a company: hidden, its users blocked, its data kept.
/// GPS intake and Guardian stop. Restore puts it back (still switched off).
/// </summary>
public record ArchiveTenantCommand(int TenantId, string ConfirmName, string Reason)
    : IRequest<ApiResponse<bool>>;

public class ArchiveTenantCommandValidator : AbstractValidator<ArchiveTenantCommand>
{
    public ArchiveTenantCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.ConfirmName).NotEmpty().WithMessage("Type the company name to confirm.");
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length >= 3)
            .WithMessage("Give a reason (at least 3 characters).")
            .MaximumLength(480).WithMessage("Keep the reason under 480 characters.");
    }
}

public class ArchiveTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine)
    : IRequestHandler<ArchiveTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ArchiveTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            throw new ForbiddenException("Only platform staff can archive a company.");

        if (request.TenantId == PlatformTenant.Id)
            return ApiResponse<bool>.FailResponse("The platform company cannot be archived.");

        // "Own company" = the company selected in the header, not the target.
        if (request.TenantId == platformScope.TenantId)
            return ApiResponse<bool>.FailResponse("You cannot archive the company you are working in. Switch company first.");

        var tenant = await platformRepository.GetTenantDetailRowAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);

        if (!TenantDeletionRules.NameMatches(request.ConfirmName, tenant.Name))
            return ApiResponse<bool>.FailResponse("The company name does not match.");

        var facts = await platformRepository.GetTenantDeletionProtectionFactsAsync(request.TenantId, cancellationToken);
        var protectedReason = TenantDeletionRules.WhyProtected(request.TenantId, facts);
        if (protectedReason is not null)
            return ApiResponse<bool>.FailResponse(protectedReason);

        var reason = request.Reason.Trim();

        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            // UPDLOCK the row, set DeletedAt, IsActive=0
            var affected = await Dapper.SqlMapper.ExecuteAsync(connection, new Dapper.CommandDefinition("""
                UPDATE Tenants WITH (UPDLOCK, ROWLOCK)
                SET IsActive = 0,
                    Status = N'Suspended',
                    DeletedAt = SYSUTCDATETIME(),
                    DeletedByUserId = @UserId,
                    UpdatedAt = GETUTCDATE()
                WHERE Id = @TenantId AND Id <> 1 AND DeletedAt IS NULL
                """, new { TenantId = request.TenantId, UserId = currentUser.UserId },
                transaction: tx, cancellationToken: cancellationToken));

            if (affected == 0)
            {
                tx.Rollback();
                return ApiResponse<bool>.FailResponse("This company is already archived.");
            }

            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: AuditEventKeys.TenantArchive,
                EntityType: "Tenant",
                EntityId: request.TenantId,
                Action: "Archive",
                NewValues: JsonSerializer.Serialize(new { reason }),
                Success: true,
                Message: $"Company archived by SheikhGo staff: {reason}",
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

        return ApiResponse<bool>.SuccessResponse(true, "Company archived.");
    }
}
