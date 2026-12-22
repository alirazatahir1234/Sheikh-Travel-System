using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Geofences;

/// <summary>
/// What a template carries: type, colour, buffer, rules, schedule, channels and cooldown. Never a place, vehicles or
/// recipients. (TypeScript: GeofenceTemplateSettings.)
/// </summary>
public sealed record GeofenceTemplateSettingsDto
{
    public string? Type { get; init; }
    public string? Color { get; init; }
    public int BufferMeters { get; init; } = 25;
    public bool AlertOnEnter { get; init; }
    public bool AlertOnExit { get; init; }
    public int? DwellMinutes { get; init; }
    public decimal? SpeedLimitKmh { get; init; }
    public int? IdleMinutes { get; init; }
    public string? NotArrivedBy { get; init; }
    public bool EngineBlockOnExit { get; init; }
    public int? ScheduleDays { get; init; }
    public string? ScheduleStart { get; init; }
    public string? ScheduleEnd { get; init; }
    public bool AfterHoursExitCritical { get; init; }
    public string[] NotifyChannels { get; init; } = [];
    public int CooldownMinutes { get; init; } = 15;

    /// <summary>As a geofence with a stand-in name and place, so a template obeys exactly the rules a geofence does.</summary>
    internal SaveGeofenceDto AsGeofence() => new()
    {
        Name = "Template", AreaType = "circle", CenterLat = 1, CenterLng = 1, RadiusMeters = 250,
        AppliesTo = GeofenceAppliesTo.All,
        Type = Type, Color = Color, BufferMeters = BufferMeters, AlertOnEnter = AlertOnEnter, AlertOnExit = AlertOnExit,
        DwellMinutes = DwellMinutes, SpeedLimitKmh = SpeedLimitKmh, IdleMinutes = IdleMinutes, NotArrivedBy = NotArrivedBy,
        EngineBlockOnExit = EngineBlockOnExit, ScheduleDays = ScheduleDays, ScheduleStart = ScheduleStart,
        ScheduleEnd = ScheduleEnd, AfterHoursExitCritical = AfterHoursExitCritical, NotifyChannels = NotifyChannels,
        CooldownMinutes = CooldownMinutes
    };
}

public sealed record GeofenceTemplateDto(int Id, string Name, GeofenceTemplateSettingsDto Settings);

public sealed record SaveGeofenceTemplateDto(string Name, GeofenceTemplateSettingsDto Settings);

/// <summary>The company's own templates (the ready-made ones live in the ERP).</summary>
public record GetGeofenceTemplatesQuery : IRequest<ApiResponse<IReadOnlyList<GeofenceTemplateDto>>>;

public class GetGeofenceTemplatesQueryHandler(IGeofenceWorkspaceRepository repository)
    : IRequestHandler<GetGeofenceTemplatesQuery, ApiResponse<IReadOnlyList<GeofenceTemplateDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<GeofenceTemplateDto>>> Handle(
        GetGeofenceTemplatesQuery request, CancellationToken cancellationToken)
        => ApiResponse<IReadOnlyList<GeofenceTemplateDto>>.SuccessResponse(await repository.GetTemplatesAsync(cancellationToken));
}

public record CreateGeofenceTemplateCommand(SaveGeofenceTemplateDto Template) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "GeofenceTemplate";
    public int? AuditEntityId => null;
}

public class CreateGeofenceTemplateCommandValidator : AbstractValidator<CreateGeofenceTemplateCommand>
{
    public CreateGeofenceTemplateCommandValidator()
    {
        RuleFor(x => x.Template.Name).NotEmpty().MaximumLength(100)
            .WithMessage("Template name is required (max 100 characters).");
        RuleFor(x => x.Template.Settings).NotNull();
        RuleFor(x => x.Template.Settings.AsGeofence()).SetValidator(new SaveGeofenceDtoValidator())
            .When(x => x.Template.Settings is not null)
            .OverridePropertyName("Settings");
    }
}

public class CreateGeofenceTemplateCommandHandler(IGeofenceWorkspaceRepository repository)
    : IRequestHandler<CreateGeofenceTemplateCommand, ApiResponse<int>>
{
    public Task<ApiResponse<int>> Handle(CreateGeofenceTemplateCommand request, CancellationToken cancellationToken)
        => repository.CreateTemplateAsync(request.Template, cancellationToken);
}

public record DeleteGeofenceTemplateCommand(int Id) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Delete";
    public string AuditEntityName => "GeofenceTemplate";
    public int? AuditEntityId => Id;
}

public class DeleteGeofenceTemplateCommandValidator : AbstractValidator<DeleteGeofenceTemplateCommand>
{
    public DeleteGeofenceTemplateCommandValidator() => RuleFor(x => x.Id).GreaterThan(0);
}

public class DeleteGeofenceTemplateCommandHandler(IGeofenceWorkspaceRepository repository)
    : IRequestHandler<DeleteGeofenceTemplateCommand, ApiResponse<bool>>
{
    public Task<ApiResponse<bool>> Handle(DeleteGeofenceTemplateCommand request, CancellationToken cancellationToken)
        => repository.DeleteTemplateAsync(request.Id, cancellationToken);
}
