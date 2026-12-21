using FluentValidation;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>
/// Checks the name before any write (M3: check first, then write).
/// Module rules stay in the handler because EnabledModules is a legacy alias
/// that the handler maps before the check.
/// </summary>
public class UpdateTenantCommandValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Company name is required.")
            .MaximumLength(200).WithMessage("Company name must be at most 200 characters.");
    }
}
