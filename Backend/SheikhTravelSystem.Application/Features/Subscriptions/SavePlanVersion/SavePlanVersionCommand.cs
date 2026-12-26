using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.SavePlanVersion;

/// <summary>
/// Creates a plan with its first draft (<see cref="PlanVersionId"/> and <see cref="PlanCode"/>
/// both empty), starts a new draft of an existing plan (<see cref="Draft"/> empty), or saves a
/// draft. A published version is never edited: editing it means a new draft.
/// </summary>
public sealed record SavePlanVersionCommand(
    int? PlanVersionId,
    string? PlanCode,
    string? PlanName,
    string? PlanDescription,
    PlanVersionDraft? Draft) : IRequest<ApiResponse<int>>;

public sealed class SavePlanVersionCommandValidator : AbstractValidator<SavePlanVersionCommand>
{
    private static readonly string[] PricingModels =
        [SubscriptionPlanVersionSeed.PricingPerUnit, SubscriptionPlanVersionSeed.PricingFlat];

    public SavePlanVersionCommandValidator()
    {
        RuleFor(x => x.PlanCode)
            .Matches("^[A-Za-z][A-Za-z0-9_]{1,39}$")
            .WithMessage("The plan code is 2 to 40 letters, digits or underscores, starting with a letter.")
            .When(x => !string.IsNullOrEmpty(x.PlanCode));
        RuleFor(x => x.PlanName)
            .NotEmpty().WithMessage("A plan name is required.")
            .MaximumLength(100)
            .When(x => x.PlanVersionId is null && x.Draft is not null);
        RuleFor(x => x.PlanDescription)
            .NotEmpty().WithMessage("A plan description is required.")
            .MaximumLength(500)
            .When(x => x.PlanVersionId is null && x.Draft is not null);
        RuleFor(x => x.PlanCode)
            .NotEmpty().WithMessage("A plan code is required.")
            .When(x => x.PlanVersionId is null);
        RuleFor(x => x.Draft).NotNull().When(x => x.PlanVersionId is not null);

        When(x => x.Draft is not null, () =>
        {
            RuleFor(x => x.Draft!.PricingModel).Must(m => PricingModels.Contains(m)).WithMessage("Pricing is per vehicle or a flat fee.");
            RuleFor(x => x.Draft!.CurrencyCode).NotEmpty().Length(3);
            RuleFor(x => x.Draft!.UnitPriceMonthly).GreaterThanOrEqualTo(0);
            RuleFor(x => x.Draft!.PriceYearly).GreaterThanOrEqualTo(0).LessThan(1_000_000_000m)
                .When(x => x.Draft!.PriceYearly is not null);
            RuleFor(x => x.Draft!.QuarterlyDiscountPct).InclusiveBetween(0, 90);
            RuleFor(x => x.Draft!.YearlyDiscountPct).InclusiveBetween(0, 90);
            RuleFor(x => x.Draft!.MinUnits).InclusiveBetween(1, 100_000);
            RuleFor(x => x.Draft!.SetupFee).GreaterThanOrEqualTo(0);
            RuleFor(x => x.Draft!.TrialDays).InclusiveBetween(0, 365);
            RuleFor(x => x.Draft!.InvoiceLeadDays).InclusiveBetween(0, 60);
            RuleFor(x => x.Draft!.PaymentTermsDays).InclusiveBetween(0, 120);
            RuleFor(x => x.Draft!.GraceDays).InclusiveBetween(0, 120);
            RuleFor(x => x.Draft!.RestrictDays).InclusiveBetween(0, 120);
            RuleFor(x => x.Draft!.SuspendedIngestDays).InclusiveBetween(0, 365);
            RuleFor(x => x.Draft!.RetentionDays).InclusiveBetween(0, 3650);
            RuleFor(x => x.Draft!).Must(d => d.OfferMonthly || d.OfferQuarterly || d.OfferYearly)
                .WithMessage("Offer at least one billing cycle.");
            RuleFor(x => x.Draft!.ReminderDays).Must(days => (days ?? []).All(d => d is >= -60 and <= 0))
                .WithMessage("Reminders are sent on or before the due date: 0 to -60 days.");
            RuleFor(x => x.Draft!.Modules).NotEmpty().WithMessage("A plan includes at least one module.");
            RuleForEach(x => x.Draft!.Modules)
                .Must(code => SubscriptionLabels.AssignableModules.Contains(code, StringComparer.OrdinalIgnoreCase))
                .WithMessage("'{PropertyValue}' is not a module a company can have.")
                .When(x => x.Draft!.Modules is not null);
            RuleForEach(x => x.Draft!.AddOnModules)
                .Must(code => SubscriptionLabels.AssignableModules.Contains(code, StringComparer.OrdinalIgnoreCase))
                .WithMessage("'{PropertyValue}' is not a module a company can have.")
                .When(x => x.Draft!.AddOnModules is not null);
            RuleForEach(x => x.Draft!.AddOnPrices)
                .Must((command, price) => command.Draft!.AddOnModules.Contains(price.ModuleCode, StringComparer.OrdinalIgnoreCase))
                .WithMessage("A price can only be set for an add-on module of this plan.")
                .Must((_, price) => price.PriceMonthly is >= 0 and < 1_000_000_000m && price.PriceYearly is null or >= 0 and < 1_000_000_000m)
                .WithMessage("An add-on price is zero or more.")
                .When(x => x.Draft!.AddOnPrices is not null);
            RuleForEach(x => x.Draft!.Limits)
                .Must(l => l.Value is null or >= 0).WithMessage("A limit is zero or more, or empty for unlimited.")
                .When(x => x.Draft!.Limits is not null);
        });
    }
}

public sealed class SavePlanVersionCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<SavePlanVersionCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(SavePlanVersionCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.PlansManage);

        // The foundation is part of every plan, and GPS and Rental bring Fleet: the editor cannot leave those out.
        var draft = request.Draft is null
            ? null
            : request.Draft with
            {
                Modules = TenantModuleCatalog.WithProductRules(request.Draft.Modules.Select(m => m.Trim().ToUpperInvariant()))
                    .ToList()
            };

        // Chunk D guardrail: reject a draft that mixes modules from another vertical. The vertical
        // is read from `PlanGroup` until B.4 wires a dedicated `VerticalCode` column; unknown
        // plan groups skip the check (legacy drafts stay editable).
        if (draft is not null)
        {
            var enforcement = PlanVerticalEnforcement.Validate(
                verticalCodeOrLegacyGroup: draft.PlanGroup,
                modules: draft.Modules,
                addOnModules: draft.AddOnModules,
                includedVerticals: null); // MULTI_VERTICAL_BACKEND_PENDING(B.4): wire draft.IncludedVerticals here.
            if (!enforcement.IsValid)
                throw new SubscriptionRuleException(enforcement.ErrorMessage!);
        }

        if (request.PlanVersionId is { } versionId)
        {
            await repository.SaveDraftVersionAsync(versionId, draft!, context.Actor, ct);
            return ApiResponse<int>.SuccessResponse(versionId, "Draft saved.");
        }

        var planCode = request.PlanCode!.Trim().ToUpperInvariant();
        if (draft is null)
        {
            var draftId = await repository.CreateDraftVersionAsync(planCode, context.Actor, ct);
            return ApiResponse<int>.SuccessResponse(draftId, "Draft created from the published version.");
        }

        var id = await repository.CreatePlanAsync(planCode, request.PlanName!.Trim(), request.PlanDescription?.Trim(), draft, context.Actor, ct);
        return ApiResponse<int>.SuccessResponse(id, "Plan created as a draft. Publish it to make it assignable.");
    }
}
