using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.CloseChangeRequest;

/// <summary>Platform staff close a company's change request as done or dismissed.</summary>
public sealed record CloseChangeRequestCommand(int RequestId, bool Done, string? Note) : IRequest<ApiResponse<bool>>;

public sealed class CloseChangeRequestCommandValidator : AbstractValidator<CloseChangeRequestCommand>
{
    public CloseChangeRequestCommandValidator()
    {
        RuleFor(x => x.RequestId).GreaterThan(0);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class CloseChangeRequestCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<CloseChangeRequestCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(CloseChangeRequestCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.ChangePlan);
        var status = request.Done ? "Done" : "Dismissed";
        var tenantId = await repository.CloseChangeRequestAsync(request.RequestId, status, request.Note?.Trim(), context.Actor, ct);
        await operations.AuditWriteAsync(tenantId, "CloseChangeRequest", request.Note?.Trim(), new { requestId = request.RequestId, status }, ct);
        return ApiResponse<bool>.SuccessResponse(true, request.Done ? "Request closed as done." : "Request dismissed.");
    }
}
