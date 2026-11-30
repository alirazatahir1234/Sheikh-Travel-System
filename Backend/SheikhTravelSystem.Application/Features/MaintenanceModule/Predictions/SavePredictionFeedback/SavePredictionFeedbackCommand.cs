using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>A mechanic's verdict on a prediction. "Inaccurate" lowers that rule's confidence for the vehicle.</summary>
public record SavePredictionFeedbackCommand(PredictionFeedbackDto Feedback) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Feedback";
    public string AuditEntityName => "MaintenancePrediction";
    public int? AuditEntityId => Feedback.VehicleId;
}

public class SavePredictionFeedbackCommandValidator : AbstractValidator<SavePredictionFeedbackCommand>
{
    public SavePredictionFeedbackCommandValidator()
    {
        RuleFor(x => x.Feedback.VehicleId).GreaterThan(0);
        RuleFor(x => x.Feedback.Component).Must(c => Components.HeatmapOrder.Contains(c)).WithMessage("Unknown component.");
        RuleFor(x => x.Feedback.Verdict).Must(v => v is "Inaccurate" or "Confirmed").WithMessage("Verdict is Inaccurate or Confirmed.");
        RuleFor(x => x.Feedback.Note).MaximumLength(500);
    }
}

public class SavePredictionFeedbackCommandHandler(IMaintenancePredictionRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<SavePredictionFeedbackCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SavePredictionFeedbackCommand request, CancellationToken ct)
        => await repo.SaveFeedbackAsync(tenantContext.GetRequiredTenantId(), request.Feedback, currentUser.UserId, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Thanks, the prediction rules will take this into account.")
            : throw new NotFoundException("Vehicle", request.Feedback.VehicleId);
}
