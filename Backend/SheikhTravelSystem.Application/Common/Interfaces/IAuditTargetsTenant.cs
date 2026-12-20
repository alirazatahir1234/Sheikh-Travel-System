namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>
/// When a pipeline command (<see cref="IAuditableCommand"/>) targets a specific tenant,
/// implement this so <see cref="Behaviors.AuditLoggingBehavior{TRequest,TResponse}"/>
/// sets <c>TenantId = TargetTenantId = AuditTargetTenantId</c> on the audit row.
/// Without it, pipeline rows fall back to the header company, which may be wrong.
/// </summary>
public interface IAuditTargetsTenant
{
    int AuditTargetTenantId { get; }
}
