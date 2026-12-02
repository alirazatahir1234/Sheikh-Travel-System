using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Triage;

/// <summary>
/// A driver reports a problem (design screen 7): the rules pick a safety instruction from the words and the live tracker
/// data, and a maintenance request is created for the manager (a breakdown when the vehicle is stopped or unsafe).
/// </summary>
public record ReportIssueCommand(ReportIssueDto Report) : IRequest<ApiResponse<ReportIssueResultDto>>, IAuditableCommand
{
    public string AuditAction => "ReportIssue";
    public string AuditEntityName => "MaintenanceRequest";
    public int? AuditEntityId => null;
}

public class ReportIssueCommandValidator : AbstractValidator<ReportIssueCommand>
{
    public ReportIssueCommandValidator()
    {
        RuleFor(x => x.Report.Text).Must(t => !string.IsNullOrWhiteSpace(t) && t.Trim().Length >= 3)
            .WithMessage("Say or type what is wrong.").MaximumLength(1500);
        RuleFor(x => x.Report.VehicleId).GreaterThan(0).When(x => x.Report.VehicleId is not null);
    }
}

public class ReportIssueCommandHandler(
    IDriverIssueRepository issues, IMaintenanceModuleRepository maintenance, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<ReportIssueCommand, ApiResponse<ReportIssueResultDto>>
{
    public async Task<ApiResponse<ReportIssueResultDto>> Handle(ReportIssueCommand request, CancellationToken ct)
    {
        var driverId = currentUser.DriverId ?? throw new ForbiddenException("Only a driver can report a problem from the driver app.");
        var tenantId = tenantContext.GetRequiredTenantId();
        var r = request.Report;
        var vehicle = await issues.FindDriverVehicleAsync(tenantId, driverId, r.VehicleId, DateTime.UtcNow, ct)
            ?? throw new NotFoundException("Vehicle", r.VehicleId ?? 0);

        var triage = IssueTriageRules.Triage(new IssueReport(r.Text.Trim(), r.VehicleStopped, r.PassengersOnBoard, r.RoadsideHelp), vehicle.Live);
        var flags = string.Join(", ", new[] { r.VehicleStopped ? "vehicle stopped" : null, r.PassengersOnBoard ? "passengers on board" : null,
            r.RoadsideHelp ? "roadside help requested" : null }.Where(x => x is not null));
        var description = r.Text.Trim().Length >= 10 ? r.Text.Trim() : $"Driver report: {r.Text.Trim()}";
        var remarks = $"Reported in the driver app{(flags.Length > 0 ? $" ({flags})" : "")}. Advice shown: {triage.AdviceTitle}."
            + (triage.Facts.Count > 0 ? $" Live: {string.Join("; ", triage.Facts)}." : "");

        var created = await maintenance.CreateMaintenanceRequestAsync(new CreateMaintenanceRequestCommand(new CreateMaintenanceRequestDto(
            vehicle.VehicleId, driverId, triage.Breakdown || r.RoadsideHelp ? "Breakdown" : "Corrective",
            IssueTriageRules.Priority(triage.Severity), triage.Category, description[..Math.Min(description.Length, 2000)],
            DriverRemarks: remarks[..Math.Min(remarks.Length, 1000)])), ct);

        return ApiResponse<ReportIssueResultDto>.SuccessResponse(new ReportIssueResultDto(
            created.Data, $"MR-{created.Data:D5}", vehicle.Plate, triage.Severity, triage.AdviceTitle, triage.AdviceEnglish, triage.AdviceUrdu,
            triage.Facts, true));
    }
}
