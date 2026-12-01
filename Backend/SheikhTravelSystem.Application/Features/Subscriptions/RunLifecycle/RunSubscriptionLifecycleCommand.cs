using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.RunLifecycle;

/// <summary>Runs the lifecycle engine now instead of waiting for the hourly pass.</summary>
public sealed record RunSubscriptionLifecycleCommand : IRequest<ApiResponse<LifecycleRunStats>>;

public sealed class RunSubscriptionLifecycleCommandHandler(ISubscriptionLifecycle lifecycle, SubscriptionOperations operations)
    : IRequestHandler<RunSubscriptionLifecycleCommand, ApiResponse<LifecycleRunStats>>
{
    public async Task<ApiResponse<LifecycleRunStats>> Handle(RunSubscriptionLifecycleCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.Suspend);

        var stats = await lifecycle.RunAsync(context.UtcNow, ct);
        return stats is null
            ? ApiResponse<LifecycleRunStats>.FailResponse("The lifecycle engine is already running on another server.")
            : ApiResponse<LifecycleRunStats>.SuccessResponse(stats,
                $"Checked {stats.Evaluated} subscriptions: {stats.Changed} changed status, {stats.InvoicesIssued} invoices issued, {stats.NoticesSent} notices sent.");
    }
}
