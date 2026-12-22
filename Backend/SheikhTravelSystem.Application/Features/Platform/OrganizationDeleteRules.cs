using SheikhTravelSystem.Application.Common.Exceptions;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>What still points at a branch. None of these columns has a foreign key, so deleting the
/// branch would leave the rows filed under a branch that no longer exists.</summary>
public sealed class BranchUsage
{
    public int Users { get; init; }
    public int Vehicles { get; init; }
    public int Drivers { get; init; }
    public int ChildBranches { get; init; }
}

/// <summary>What still points at a department (see <see cref="BranchUsage"/>).</summary>
public sealed class DepartmentUsage
{
    public int Users { get; init; }
    public int Vehicles { get; init; }
    public int Drivers { get; init; }
}

/// <summary>
/// A branch or department that is still in use is not deleted: its users, vehicles and drivers would keep
/// an id that points nowhere. The caller is told what to move first.
/// </summary>
public static class OrganizationDeleteRules
{
    public const string BranchInUseCode = "branch_in_use";
    public const string DepartmentInUseCode = "department_in_use";

    public static void EnsureBranchCanBeDeleted(BranchUsage usage)
    {
        var parts = Parts(
            (usage.Users, "user", "users"),
            (usage.Vehicles, "vehicle", "vehicles"),
            (usage.Drivers, "driver", "drivers"),
            (usage.ChildBranches, "sub-branch", "sub-branches"));
        if (parts.Count == 0) return;

        throw new ConflictException(
            $"This branch still has {Join(parts)}. Move them to another branch before deleting it.",
            BranchInUseCode);
    }

    public static void EnsureDepartmentCanBeDeleted(DepartmentUsage usage)
    {
        var parts = Parts(
            (usage.Users, "user", "users"),
            (usage.Vehicles, "vehicle", "vehicles"),
            (usage.Drivers, "driver", "drivers"));
        if (parts.Count == 0) return;

        throw new ConflictException(
            $"This department still has {Join(parts)}. Move them to another department before deleting it.",
            DepartmentInUseCode);
    }

    private static List<string> Parts(params (int Count, string One, string Many)[] counts)
        => counts.Where(c => c.Count > 0).Select(c => $"{c.Count} {(c.Count == 1 ? c.One : c.Many)}").ToList();

    /// <summary>"3 users", "3 users and 1 driver", "3 users, 2 vehicles and 1 driver".</summary>
    private static string Join(IReadOnlyList<string> parts)
        => parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
}
