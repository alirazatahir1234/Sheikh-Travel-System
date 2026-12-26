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
    public async Task<string?> ApplyAsync(int tenantId, IReadOnlyCollection<string> requestedCodes, string? reason, CancellationToken ct)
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

        // Chunk B.4: modules required by the plan's vertical (e.g. GPS on Fleet Tracking) are
        // non-toggleable at this door, same way DASHBOARD/ACCESS already are. One extra read of
        // the plan version is cheap — module-change is a rare action.
        var verticalRequired = await LoadVerticalRequiredAsync(data.State.PlanVersionId, ct);

        var toSwitchOn = requested.Where(c => !licensed.Contains(c)).OrderBy(c => c).ToList();
        var toSwitchOff = licensed.Where(c => assignable.Contains(c) && !requested.Contains(c)
                                               && !TenantModuleCatalog.IsCore(c)
                                               && !verticalRequired.Contains(c))
            .OrderBy(c => c).ToList();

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

    /// <summary>
    /// Modules the tenant's plan vertical refuses to let be switched off (e.g. GPS on Fleet
    /// Tracking). Reads the plan's <c>PlanGroup</c> as the vertical hint until B.2's
    /// <c>VerticalCode</c> column is wired through — <see cref="PlanVerticalCatalog.ResolveByCodeOrLegacyGroup"/>
    /// handles both forms. Returns an empty set when the plan version is unknown or its PlanGroup
    /// does not map (pre-catalog plan — don't block).
    /// </summary>
    private async Task<HashSet<string>> LoadVerticalRequiredAsync(int? planVersionId, CancellationToken ct)
    {
        if (planVersionId is not { } id) return new(StringComparer.OrdinalIgnoreCase);
        var detail = await repository.GetPlanVersionDetailAsync(id, ct);
        if (detail is null) return new(StringComparer.OrdinalIgnoreCase);
        var required = PlanVerticalCatalog.RequiredModulesFor(detail.PlanGroup);
        return required.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
