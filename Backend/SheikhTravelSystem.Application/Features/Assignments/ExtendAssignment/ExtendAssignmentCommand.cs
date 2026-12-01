using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Assignments.ExtendAssignment;

/// <summary>New expected return (UTC) for an open assignment.</summary>
public record ExtendAssignmentRequest(DateTime NewEndAt, string? Reason = null);

public record ExtendAssignmentCommand(int AssignmentId, ExtendAssignmentRequest Body)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Extend";
    public string AuditEntityName => "Assignment";
    public int? AuditEntityId => AssignmentId;
}

public class ExtendAssignmentCommandValidator : AbstractValidator<ExtendAssignmentCommand>
{
    public ExtendAssignmentCommandValidator()
    {
        RuleFor(x => x.AssignmentId).GreaterThan(0);
        RuleFor(x => x.Body.NewEndAt).NotEmpty();
        RuleFor(x => x.Body.Reason).MaximumLength(300).When(x => x.Body.Reason != null);
    }
}

public class ExtendAssignmentCommandHandler(
    IAssignmentRepository assignmentRepository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser)
    : IRequestHandler<ExtendAssignmentCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ExtendAssignmentCommand request, CancellationToken cancellationToken)
    {
        var newEndAt = request.Body.NewEndAt.Kind == DateTimeKind.Local
            ? request.Body.NewEndAt.ToUniversalTime()
            : DateTime.SpecifyKind(request.Body.NewEndAt, DateTimeKind.Utc);
        await assignmentRepository.ExtendAsync(
            tenantContext.GetRequiredTenantId(), request.AssignmentId, newEndAt, request.Body.Reason,
            currentUser.UserId?.ToString() ?? "system", cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Assignment extended.");
    }
}
