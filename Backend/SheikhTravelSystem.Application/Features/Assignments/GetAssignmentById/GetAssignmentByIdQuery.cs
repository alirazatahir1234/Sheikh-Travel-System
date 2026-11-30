using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Assignments.GetAssignmentById;

/// <summary>One assignment of the caller's tenant (the assignment drawer). Another tenant's id is "not found".</summary>
public record GetAssignmentByIdQuery(int AssignmentId) : IRequest<ApiResponse<AssignmentListItemDto>>;

public class GetAssignmentByIdQueryHandler(IAssignmentRepository assignmentRepository, ITenantContext tenantContext)
    : IRequestHandler<GetAssignmentByIdQuery, ApiResponse<AssignmentListItemDto>>
{
    public async Task<ApiResponse<AssignmentListItemDto>> Handle(GetAssignmentByIdQuery request, CancellationToken cancellationToken)
    {
        var row = await assignmentRepository.GetByIdAsync(tenantContext.GetRequiredTenantId(), request.AssignmentId, cancellationToken)
            ?? throw new NotFoundException("Assignment", request.AssignmentId);
        return ApiResponse<AssignmentListItemDto>.SuccessResponse(row);
    }
}
