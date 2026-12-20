using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.ArchivePlan;

/// <summary>
/// Archives a whole plan (it can no longer be assigned; companies on it keep it), or deletes a
/// draft version that was never published.
/// </summary>
public sealed record ArchivePlanCommand(string? PlanCode, int? DraftVersionId, string? Reason) : IRequest<ApiResponse<bool>>;

public sealed class ArchivePlanCommandValidator : AbstractValidator<ArchivePlanCommand>
{
    public ArchivePlanCommandValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.PlanCode) ^ x.DraftVersionId is not null)
            .WithMessage("Give either a plan code to archive or a draft version to delete.");

        // Reason is required for plan archive, not for draft delete.
        When(x => !string.IsNullOrWhiteSpace(x.PlanCode), () =>
        {
            RuleFor(x => x.Reason)
                .Must(r => !string.IsNullOrWhiteSpace(r))
                .WithMessage("A reason is required.")
                .MaximumLength(500).WithMessage("Keep the reason under 500 characters.");
        });
    }
}

/// <summary>Audit event keys for plan management.</summary>
public static class PlanAuditEventKeys
{
    public const string Archive = "billing.plan.archive";
    public const string Restore = "billing.plan.restore";
    public const string DraftDelete = "billing.plan.draft_delete";
}

public sealed class ArchivePlanCommandHandler(
    ISubscriptionRepository repository,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine,
    SubscriptionOperations operations)
    : IRequestHandler<ArchivePlanCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ArchivePlanCommand request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.PlansManage);

        // Draft delete: its own code path.
        if (request.DraftVersionId is { } draftId)
        {
            var deleted = await repository.DeleteDraftVersionAsync(draftId, ct);

            // FailLoud after the commit, no reason required.
            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: PlanAuditEventKeys.DraftDelete,
                EntityType: "SubscriptionPlan",
                EntityId: draftId,
                Action: "Delete",
                NewValues: JsonSerializer.Serialize(new { planCode = deleted.PlanCode, version = deleted.Version }),
                Success: true,
                Message: "Plan draft deleted",
                TenantId: PlatformTenant.Id,
                FailPolicy: AuditFailPolicy.FailLoud), ct);

            return ApiResponse<bool>.SuccessResponse(true, "Draft deleted.");
        }

        // Plan archive: in a transaction with the audit row.
        var planCode = request.PlanCode!.Trim().ToUpperInvariant();
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var change = await repository.SetPlanArchivedAsync(connection, tx, planCode, archived: true, ct);
            if (change is null)
                throw new NotFoundException("Plan", planCode);

            if (string.Equals(change.StatusBefore, change.StatusAfter, StringComparison.OrdinalIgnoreCase))
            {
                tx.Rollback();
                return ApiResponse<bool>.SuccessResponse(true, "The plan is already archived.");
            }

            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: PlanAuditEventKeys.Archive,
                EntityType: "SubscriptionPlan",
                EntityId: change.VersionIds.Count > 0 ? change.VersionIds[^1] : null,
                Action: "Archive",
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

        return ApiResponse<bool>.SuccessResponse(true, "Plan archived. Companies already on it keep it.");
    }
}
