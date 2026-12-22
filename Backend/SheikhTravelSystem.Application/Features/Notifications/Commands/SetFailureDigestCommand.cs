using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Settings;

namespace SheikhTravelSystem.Application.Features.Notifications.Commands;

/// <summary>Switches the company's daily failure email on or off.</summary>
public record SetFailureDigestCommand(int TenantId, bool Enabled) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "NotificationFailureDigest";
    public int? AuditEntityId => null;
}

public class SetFailureDigestCommandValidator : AbstractValidator<SetFailureDigestCommand>
{
    public SetFailureDigestCommandValidator() => RuleFor(x => x.TenantId).GreaterThan(0);
}

public class SetFailureDigestCommandHandler(ISettingsRepository settings)
    : IRequestHandler<SetFailureDigestCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SetFailureDigestCommand request, CancellationToken cancellationToken)
    {
        await settings.SaveByCategoryAsync(
            request.TenantId, SettingsCategories.Notifications,
            new Dictionary<string, string?> { [NotificationFailureDigest.SettingKey] = request.Enabled ? "true" : "false" },
            cancellationToken);
        return ApiResponse<bool>.SuccessResponse(
            request.Enabled, request.Enabled ? "Daily failure email is on." : "Daily failure email is off.");
    }
}
