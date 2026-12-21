using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants.RestoreTenant;

/// <summary>
/// Brings an archived company back, still switched off.
/// Staff switch it on with a reason after restoring it.
/// </summary>
public record RestoreTenantCommand(int TenantId, string Reason)
    : IRequest<ApiResponse<bool>>;

public class RestoreTenantCommandValidator : AbstractValidator<RestoreTenantCommand>
{
    public RestoreTenantCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length >= 3)
            .WithMessage("Give a reason (at least 3 characters).")
            .MaximumLength(480).WithMessage("Keep the reason under 480 characters.");
    }
}

public class RestoreTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine)
    : IRequestHandler<RestoreTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(RestoreTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            throw new ForbiddenException("Only platform staff can restore a company.");

        var reason = request.Reason.Trim();

        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            // IsActive stays 0: staff switch it on with a reason after restoring.
            var affected = await Dapper.SqlMapper.ExecuteAsync(connection, new Dapper.CommandDefinition("""
                UPDATE Tenants WITH (UPDLOCK, ROWLOCK)
                SET DeletedAt = NULL,
                    DeletedByUserId = NULL,
                    PurgeError = NULL,
                    UpdatedAt = GETUTCDATE()
                WHERE Id = @TenantId AND DeletedAt IS NOT NULL AND PurgeRequestedAt IS NULL
                """, new { TenantId = request.TenantId },
                transaction: tx, cancellationToken: cancellationToken));

            if (affected == 0)
            {
                tx.Rollback();
                return ApiResponse<bool>.FailResponse("This company is not archived, or its permanent delete has already started.");
            }

            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: AuditEventKeys.TenantRestore,
                EntityType: "Tenant",
                EntityId: request.TenantId,
                Action: "Restore",
                NewValues: JsonSerializer.Serialize(new { reason }),
                Success: true,
                Message: $"Company restored by SheikhGo staff: {reason}",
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

        return ApiResponse<bool>.SuccessResponse(true, "Company restored. It stays switched off until you switch it on.");
    }
}
