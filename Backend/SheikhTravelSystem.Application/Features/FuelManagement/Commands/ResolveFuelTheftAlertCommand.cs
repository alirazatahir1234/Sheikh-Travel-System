using Dapper;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

namespace SheikhTravelSystem.Application.Features.FuelManagement.Commands;

public record ResolveFuelTheftAlertCommand(int Id, ResolveFuelTheftAlertRequest Request)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Resolve";
    public string AuditEntityName => "FuelTheftAlert";
    public int? AuditEntityId => Id;
}

public class ResolveFuelTheftAlertCommandValidator : AbstractValidator<ResolveFuelTheftAlertCommand>
{
    private static readonly string[] ValidStatuses = ["Resolved", "FalsePositive"];

    public ResolveFuelTheftAlertCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Request.AlertStatus)
            .Must(s => ValidStatuses.Contains(s))
            .WithMessage("AlertStatus must be 'Resolved' or 'FalsePositive'.");
    }
}

public class ResolveFuelTheftAlertCommandHandler(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : IRequestHandler<ResolveFuelTheftAlertCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ResolveFuelTheftAlertCommand command, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var req = command.Request;

        using var connection = dbFactory.CreateConnection();

        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE FuelTheftAlerts SET
                AlertStatus = @AlertStatus,
                Notes = @Notes,
                ResolvedAt = GETUTCDATE(),
                ResolvedBy = @ResolvedBy
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
              AND AlertStatus IN (N'Open', N'Investigating')
            """,
            new
            {
                command.Id,
                TenantId = tenantId,
                req.AlertStatus,
                req.Notes,
                ResolvedBy = currentUser.UserId?.ToString() ?? "System"
            },
            cancellationToken: ct));

        if (updated == 0)
            return ApiResponse<bool>.FailResponse("Alert not found or already resolved.");

        return ApiResponse<bool>.SuccessResponse(true, $"Alert marked as {req.AlertStatus}.");
    }
}
