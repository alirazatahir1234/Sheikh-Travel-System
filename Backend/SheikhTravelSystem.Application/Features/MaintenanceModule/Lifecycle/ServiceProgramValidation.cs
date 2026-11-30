using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public static class ServiceProgramValidation
{
    public static void Apply<T>(AbstractValidator<T> v, Func<T, SaveServiceProgramDto> get)
    {
        v.RuleFor(x => get(x).Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Name the program.").MaximumLength(150);
        v.RuleFor(x => get(x).Description).MaximumLength(500);
        v.RuleFor(x => get(x).Tasks).NotNull().Must(t => t.Count <= 50).WithMessage("A program has at most 50 tasks.");
        v.RuleForEach(x => get(x).Tasks).ChildRules(t =>
        {
            t.RuleFor(x => x.Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Name every task.").MaximumLength(150);
            t.RuleFor(x => x).Must(x => x.EveryKm is > 0 || x.EveryMonths is > 0 || x.EveryEngineHours is > 0)
                .WithMessage("Give every task an interval: km, months or engine hours.");
            t.RuleFor(x => x.EveryKm).InclusiveBetween(1, 1_000_000).When(x => x.EveryKm is not null);
            t.RuleFor(x => x.EveryMonths).InclusiveBetween(1, 120).When(x => x.EveryMonths is not null);
            t.RuleFor(x => x.EveryEngineHours).InclusiveBetween(1, 100_000).When(x => x.EveryEngineHours is not null);
            t.RuleFor(x => x.DueSoonKm).InclusiveBetween(0, 100_000).When(x => x.DueSoonKm is not null);
            t.RuleFor(x => x.DueSoonDays).InclusiveBetween(0, 365).When(x => x.DueSoonDays is not null);
            t.RuleFor(x => x.PartsKit).MaximumLength(300);
            t.RuleFor(x => x.Note).MaximumLength(300);
        });
    }
}
