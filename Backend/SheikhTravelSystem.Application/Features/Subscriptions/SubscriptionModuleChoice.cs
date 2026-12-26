using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// The older "set this company's modules" screens end up here. A company's modules are its plan
/// plus overrides, so a module list is turned into the overrides that produce it: a module
/// outside the plan becomes an "add" override (a reason is required), a plan module left out
/// becomes a "remove" override, and an override that is no longer needed is closed.
/// </summary>
public sealed class SubscriptionModuleChoice(ISubscriptionRepository repository, SubscriptionOperations operations)
{
    public const string SwitchedOffReason = "Switched off in Module Registry";
    public const string SwitchedOnReason = "Switched back on in Module Registry";

    /// <returns>Null when done; otherwise the message explaining why nothing was changed.</returns>
    public async Task<string?> ApplyAsync(int tenantId, IReadOnlyCollection<string> requestedCodes, string? reason,
        bool planModulesOnly, CancellationToken ct)
    {
        var context = operations.Context;
        var utcNow = context.UtcNow;
        await repository.EnsureAsync(tenantId, utcNow, ct);
        var data = await repository.GetEntitlementDataAsync(tenantId, utcNow, ct);
        if (data is null) return "Company not found.";

        var today = data.State.Today(utcNow);
        var assignable = SubscriptionLabels.AssignableModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var requested = requestedCodes.Where(assignable.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var licensed = EntitlementBuilder.LicensedModules(data, today);
        var plan = data.PlanModules.Where(m => !m.IsAddOn).Select(m => m.ModuleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var active = data.Overrides
            .Where(o => o.Status is OverrideRecord.StatusActive or OverrideRecord.StatusPending
                        && o.Kind is OverrideRecord.KindAddModule or OverrideRecord.KindRemoveModule)
            .ToList();

        // Modules that are on whatever is chosen are never counted as outside the plan: the foundation
        // (dashboard, access), and Fleet while the company keeps GPS or Rental, which bring it along.
        // Without this, a plan made in the plan editor that lacks FLEET or DASHBOARD would cause
        // every Edit save to fail.
        var alwaysOn = TenantModuleCatalog.WithProductRules(
            requested.Where(c => string.Equals(c, TenantModuleCatalog.GpsModuleCode, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(c, TenantModuleCatalog.RentalModuleCode, StringComparison.OrdinalIgnoreCase)));
        alwaysOn.Remove(TenantModuleCatalog.GpsModuleCode);
        alwaysOn.Remove(TenantModuleCatalog.RentalModuleCode);

        // A paid add-on has a price and an invoice behind it: it starts and ends on the subscription, not here.
        var paidAddOns = data.State.AddOns.Select(a => a.ModuleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toSwitchOn = requested.Where(c => !licensed.Contains(c)).OrderBy(c => c).ToList();
        var toSwitchOff = licensed.Where(c => assignable.Contains(c) && !requested.Contains(c) && !TenantModuleCatalog.IsCore(c))
            .OrderBy(c => c).ToList();

        var paidSwitchedOff = toSwitchOff.Where(paidAddOns.Contains).ToList();
        if (paidSwitchedOff.Count > 0)
        {
            var names = string.Join(", ", paidSwitchedOff.Select(SubscriptionLabels.Module));
            return $"{names} {(paidSwitchedOff.Count == 1 ? "is a paid add-on" : "are paid add-ons")}. End it on Subscriptions > Entitlements.";
        }

        if (toSwitchOff.Count > 0 && data.State.PlanVersionId is { } versionId
            && await repository.GetPlanVersionDetailAsync(versionId, ct) is { } version)
        {
            var required = PlanVerticalRules.RequiredFor(version.PlanGroup).Intersect(toSwitchOff, StringComparer.OrdinalIgnoreCase).ToList();
            if (required.Count > 0)
            {
                return $"{string.Join(", ", required.Select(SubscriptionLabels.Module))} is what the {data.State.PlanName} plan is for, " +
                       "so it cannot be switched off. Change the plan instead.";
            }
        }

        if (planModulesOnly)
        {
            // Strip always-on from both sides: they stay whatever happens.
            toSwitchOn = toSwitchOn.Where(c => !alwaysOn.Contains(c)).ToList();
            toSwitchOff = toSwitchOff.Where(c => !alwaysOn.Contains(c)).ToList();

            // Any switch-on that is outside the plan (an add-on or not in plan at all) is refused.
            var outsidePlan = toSwitchOn.Where(c => !plan.Contains(c)).ToList();
            if (outsidePlan.Count > 0)
            {
                var names = string.Join(", ", outsidePlan.Select(SubscriptionLabels.Module));
                return $"{names} {(outsidePlan.Count == 1 ? "is" : "are")} not part of the {data.State.PlanName} plan. " +
                       "Add it with an end date on Subscriptions > Entitlements.";
            }

            // Any switch-off of a licensed add-on (not a plan module) is refused.
            var addOns = toSwitchOff.Where(c => licensed.Contains(c) && !plan.Contains(c) && assignable.Contains(c)).ToList();
            if (addOns.Count > 0)
            {
                var names = string.Join(", ", addOns.Select(SubscriptionLabels.Module));
                return $"{names} {(addOns.Count == 1 ? "is" : "are")} an add-on. End it on Subscriptions > Entitlements.";
            }
        }
        else
        {
            var outsidePlan = toSwitchOn.Where(c => !plan.Contains(c)).ToList();
            if (outsidePlan.Count > 0)
            {
                context.Require(SubscriptionPermissions.Override);
                if (string.IsNullOrWhiteSpace(reason))
                {
                    var names = string.Join(", ", outsidePlan.Select(SubscriptionLabels.Module));
                    return $"{names} {(outsidePlan.Count == 1 ? "is" : "are")} outside the {data.State.PlanName} plan. " +
                           "Give a reason, or add it with an end date on Subscriptions → Entitlements.";
                }
            }
        }

        foreach (var code in toSwitchOn)
        {
            var removal = active.FirstOrDefault(o => o.Kind == OverrideRecord.KindRemoveModule
                                                     && string.Equals(o.Key, code, StringComparison.OrdinalIgnoreCase));
            if (removal is not null)
            {
                await repository.CloseOverrideAsync(tenantId, removal.Id, OverrideRecord.StatusRemoved,
                    reason ?? SwitchedOnReason, context.Actor, ct);
            }
            else if (!plan.Contains(code))
            {
                await repository.AddOverrideAsync(tenantId, OverrideRecord.KindAddModule, code.ToUpperInvariant(), null,
                    today, null, reason!.Trim(), needsSecondApprover: false, context.Actor, ct);
            }
        }

        foreach (var code in toSwitchOff)
        {
            var addition = active.FirstOrDefault(o => o.Kind == OverrideRecord.KindAddModule
                                                      && o.Status == OverrideRecord.StatusActive
                                                      && string.Equals(o.Key, code, StringComparison.OrdinalIgnoreCase));
            if (addition is not null)
            {
                await repository.CloseOverrideAsync(tenantId, addition.Id, OverrideRecord.StatusRemoved,
                    reason ?? SwitchedOffReason, context.Actor, ct);
            }
            else if (plan.Contains(code))
            {
                await repository.AddOverrideAsync(tenantId, OverrideRecord.KindRemoveModule, code.ToUpperInvariant(), null,
                    today, null, string.IsNullOrWhiteSpace(reason) ? SwitchedOffReason : reason.Trim(),
                    needsSecondApprover: false, context.Actor, ct);
            }
        }

        if (toSwitchOn.Count > 0 || toSwitchOff.Count > 0)
        {
            await operations.AuditWriteAsync(tenantId, "SetModules", reason, new { switchedOn = toSwitchOn, switchedOff = toSwitchOff }, ct);
        }

        await operations.AfterChangeAsync(tenantId, ct);
        return null;
    }
}
