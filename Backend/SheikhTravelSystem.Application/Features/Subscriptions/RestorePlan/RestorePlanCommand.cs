using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions.ArchivePlan;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.RestorePlan;

/// <summary>
/// Brings an archived plan back (SG-47: plans can be switched off and on). The version that was
/// published when it was archived is published again, so the plan can be assigned at once.
/// </summary>
public sealed record RestorePlanCommand(string PlanCode, string? Reason) : IRequest<ApiResponse<bool>>;

public sealed class RestorePlanCommandValidator : AbstractValidator<RestorePlanCommand>
{
    public RestorePlanCommandValidator()
    {
        RuleFor(x => x.PlanCode).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r))
            .WithMessage("A reason is required.")
            .MaximumLength(500).WithMessage("Keep the reason under 500 characters.");
    }
}

public sealed class RestorePlanCommandHandler(
    ISubscriptionRepository repository,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine,
    SubscriptionOperations operations)
    : IRequestHandler<RestorePlanCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(RestorePlanCommand request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.PlansManage);

        var planCode = request.PlanCode.Trim().ToUpperInvariant();
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var change = await repository.SetPlanArchivedAsync(connection, tx, planCode, archived: false, ct);
            if (change is null)
                throw new NotFoundException("Plan", planCode);

            if (string.Equals(change.StatusBefore, change.StatusAfter, StringComparison.OrdinalIgnoreCase))
            {
                tx.Rollback();
                return ApiResponse<bool>.SuccessResponse(true, "The plan is already active.");
            }

            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: PlanAuditEventKeys.Restore,
                EntityType: "SubscriptionPlan",
                EntityId: change.VersionIds.Count > 0 ? change.VersionIds[^1] : null,
                Action: "Restore",
                OldValues: JsonSerializer.Serialize(new { planCode = change.PlanCode, planName = change.PlanName, status = change.StatusBefore }),
                NewValues: JsonSerializer.Serialize(new { planCode = change.PlanCode, planName = change.PlanName, status = change.StatusAfter, versionIds = change.VersionIds }),
                Success: true,
                Message: request.Reason?.Trim(),
                TenantId: PlatformTenant.Id,
                FailPolicy: AuditFailPolicy.FailClosed), connection, tx, ct);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<bool>.SuccessResponse(true, "Plan restored. It can be assigned again.");
    }
}
