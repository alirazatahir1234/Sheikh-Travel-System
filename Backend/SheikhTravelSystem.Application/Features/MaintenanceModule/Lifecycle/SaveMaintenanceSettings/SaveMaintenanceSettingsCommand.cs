using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record SaveMaintenanceSettingsCommand(SaveMaintenanceSettingsDto Settings) : IRequest<ApiResponse<MaintenanceSettingsDto>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "MaintenanceSettings";
    public int? AuditEntityId => null;
}
public class SaveMaintenanceSettingsCommandValidator : AbstractValidator<SaveMaintenanceSettingsCommand>
{
    public SaveMaintenanceSettingsCommandValidator()
    {
        RuleFor(x => x.Settings.ApprovalLimit).InclusiveBetween(0, WorkOrderValidation.MaxCost).When(x => x.Settings.ApprovalLimit is not null);
        RuleFor(x => x.Settings.MonthlyBudget).InclusiveBetween(0, 999_999_999).When(x => x.Settings.MonthlyBudget is not null);
    }
}
public class SaveMaintenanceSettingsCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<SaveMaintenanceSettingsCommand, ApiResponse<MaintenanceSettingsDto>>
{
    public async Task<ApiResponse<MaintenanceSettingsDto>> Handle(SaveMaintenanceSettingsCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        await repo.SaveSettingsAsync(tenantId, request.Settings, currentUser.UserId, ct);
        return ApiResponse<MaintenanceSettingsDto>.SuccessResponse(await repo.GetSettingsAsync(tenantId, ct), "Settings saved");
    }
}
