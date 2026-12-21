using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants.PurgeTenant;

/// <summary>Starts the permanent delete of an archived company. The work runs in the background.</summary>
public record PurgeTenantCommand(int TenantId, string ConfirmName, string Reason)
    : IRequest<ApiResponse<bool>>;

public class PurgeTenantCommandValidator : AbstractValidator<PurgeTenantCommand>
{
    public PurgeTenantCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.ConfirmName).NotEmpty().WithMessage("Type the company name to confirm.");
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length >= 3)
            .WithMessage("Give a reason (at least 3 characters).")
            .MaximumLength(480).WithMessage("Keep the reason under 480 characters.");
    }
}

public class PurgeTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine,
    ITenantPurgeService purgeService)
    : IRequestHandler<PurgeTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(PurgeTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsDelete))
            throw new ForbiddenException("Only a Super Admin can permanently delete a company.");

        if (request.TenantId == PlatformTenant.Id)
            return ApiResponse<bool>.FailResponse("The platform company cannot be deleted.");

        if (request.TenantId == platformScope.TenantId)
            return ApiResponse<bool>.FailResponse("You cannot delete the company you are working in. Switch company first.");

        var status = await platformRepository.GetTenantDeletionStatusAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);

        switch (status.State)
        {
            case null:
                return ApiResponse<bool>.FailResponse("Archive the company first.");
            case TenantDeletionState.Deleting:
                return ApiResponse<bool>.FailResponse("This company is already being deleted.");
            case TenantDeletionState.Deleted:
                return ApiResponse<bool>.FailResponse("This company is already deleted.");
        }

        if (!TenantDeletionRules.NameMatches(request.ConfirmName, status.Name))
            return ApiResponse<bool>.FailResponse("The company name does not match.");

        // Re-check: an invoice or a paid plan may have appeared after the company was archived.
        var facts = await platformRepository.GetTenantDeletionProtectionFactsAsync(request.TenantId, cancellationToken);
        var protectedReason = TenantDeletionRules.WhyProtected(request.TenantId, facts);
        if (protectedReason is not null)
            return ApiResponse<bool>.FailResponse(protectedReason);

        var preview = await purgeService.PreviewAsync(request.TenantId, cancellationToken);
        if (preview.Blockers.Count > 0)
            return ApiResponse<bool>.FailResponse("The delete cannot run: " + string.Join(" ", preview.Blockers));

        var reason = request.Reason.Trim();

        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var affected = await Dapper.SqlMapper.ExecuteAsync(connection, new Dapper.CommandDefinition("""
                UPDATE Tenants WITH (UPDLOCK, ROWLOCK)
                SET PurgeRequestedAt = SYSUTCDATETIME(),
                    PurgeRequestedByUserId = @UserId,
                    PurgeError = NULL,
                    UpdatedAt = GETUTCDATE()
                WHERE Id = @TenantId AND Id <> 1 AND DeletedAt IS NOT NULL AND PurgedAt IS NULL
                  AND (PurgeRequestedAt IS NULL OR PurgeError IS NOT NULL)
                """, new { TenantId = request.TenantId, UserId = currentUser.UserId },
                transaction: tx, cancellationToken: cancellationToken));

            if (affected == 0)
            {
                tx.Rollback();
                return ApiResponse<bool>.FailResponse("This company is no longer archived, or its delete has already started.");
            }

            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: AuditEventKeys.TenantPurgeRequested,
                EntityType: "Tenant",
                EntityId: request.TenantId,
                Action: "PurgeRequest",
                NewValues: JsonSerializer.Serialize(new { reason, rowsToDelete = preview.RowsToDelete }),
                Success: true,
                Message: $"Permanent delete requested by SheikhGo staff: {reason}",
                TenantId: PlatformTenant.Id,
                TargetTenantId: request.TenantId,
                FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        purgeService.Wake();
        return ApiResponse<bool>.SuccessResponse(true, "Permanent delete started. It runs in the background.");
    }
}
