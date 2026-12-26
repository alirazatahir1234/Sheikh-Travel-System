namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Chunk D guardrail: stops a plan from publishing modules that belong to another vertical.
/// Pure, read-only — the only input is the draft itself; it never touches the DB.
/// </summary>
/// <remarks>
/// Resolution order of the plan's vertical:
/// <list type="number">
///   <item><description><c>VerticalCode</c> on the draft, once B.4 wires the column through.</description></item>
///   <item><description>Otherwise, the legacy <c>PlanGroup</c> free-text label, mapped via
///     <see cref="PlanVerticalCatalog.ResolveByCodeOrLegacyGroup"/>.</description></item>
/// </list>
/// When neither resolves to a known vertical, the check is skipped (legacy / unknown — do not block
/// publish of plans that pre-date the catalog).
/// </remarks>
public static class PlanVerticalEnforcement
{
    public sealed record Result(bool IsValid, string? ErrorMessage, IReadOnlyList<string> OffendingModules)
    {
        public static Result Ok() => new(true, null, []);
        public static Result Reject(string message, IReadOnlyList<string> offending) => new(false, message, offending);
    }

    /// <summary>
    /// Validates the modules on a plan draft against its resolved vertical. For a single-vertical
    /// plan every <c>VerticalOwned</c> module must belong to that vertical. For Enterprise every
    /// <c>VerticalOwned</c> module must belong to one of <paramref name="includedVerticals"/> —
    /// when that list is empty, the Enterprise catalog entry's default <c>IncludedVerticals</c>
    /// (all four sub-verticals) is used, so unmigrated drafts stay permissive.
    /// </summary>
    public static Result Validate(
        string? verticalCodeOrLegacyGroup,
        IReadOnlyCollection<string>? modules,
        IReadOnlyCollection<string>? addOnModules,
        IReadOnlyCollection<string>? includedVerticals)
    {
        var vertical = PlanVerticalCatalog.ResolveByCodeOrLegacyGroup(verticalCodeOrLegacyGroup);
        if (vertical is null) return Result.Ok(); // unknown PlanGroup — pre-catalog draft, don't block.

        var allowedVerticals = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        if (string.Equals(vertical.Code, PlanVerticalCatalog.EnterpriseCode, System.StringComparison.OrdinalIgnoreCase))
        {
            var pickedSubs = (includedVerticals is { Count: > 0 } picked ? picked : (IEnumerable<string>)vertical.IncludedVerticals);
            foreach (var sub in pickedSubs)
            {
                var resolved = PlanVerticalCatalog.TryResolve(sub);
                if (resolved is not null) allowedVerticals.Add(resolved.Code);
            }
        }
        else
        {
            allowedVerticals.Add(vertical.Code);
        }

        var offenders = new List<string>();
        foreach (var code in Combine(modules, addOnModules))
        {
            var (band, owner) = PlanVerticalCatalog.ClassifyModule(code);
            if (band != PlanVerticalCatalog.ModuleBand.VerticalOwned || owner is null) continue;
            if (!allowedVerticals.Contains(owner)) offenders.Add(code);
        }

        if (offenders.Count == 0) return Result.Ok();

        var distinctOffenders = offenders
            .Distinct(System.StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, System.StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var verticalName = vertical.DisplayName;
        var msg = $"This {verticalName} plan has modules from other verticals: " +
                  $"{string.Join(", ", distinctOffenders)}. Switch the plan's vertical, or remove them.";
        return Result.Reject(msg, distinctOffenders);
    }

    private static IEnumerable<string> Combine(IReadOnlyCollection<string>? a, IReadOnlyCollection<string>? b)
    {
        if (a is not null) foreach (var x in a) yield return x;
        if (b is not null) foreach (var x in b) yield return x;
    }
}
