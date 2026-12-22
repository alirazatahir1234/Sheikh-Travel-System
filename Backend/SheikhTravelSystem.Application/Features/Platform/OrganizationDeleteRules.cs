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

    /// <summary>Role assignments scoped to the branch (UserRoles.BranchId). Not cleared on delete: the data
    /// scope would silently fall back to the user's home branch, so an admin changes them first.</summary>
    public int RoleAssignments { get; init; }

    /// <summary>Live geofence assignments to the branch. Not cleared on delete: an assignment has exactly one
    /// scope, and a geofence left with no assignment applies to every vehicle.</summary>
    public int GeofenceAssignments { get; init; }

    /// <summary>Maintenance requests filed under the branch (copied from the vehicle when raised).</summary>
    public int MaintenanceRequests { get; init; }

    /// <summary>Cargo shipments filed under the branch.</summary>
    public int CargoShipments { get; init; }
}

/// <summary>What still points at a department (see <see cref="BranchUsage"/>).</summary>
public sealed class DepartmentUsage
{
    public int Users { get; init; }
    public int Vehicles { get; init; }
    public int Drivers { get; init; }

    /// <summary>Role assignments scoped to the department (UserRoles.DepartmentId).</summary>
    public int RoleAssignments { get; init; }

    /// <summary>Live geofence assignments to the department.</summary>
    public int GeofenceAssignments { get; init; }

    /// <summary>Maintenance requests filed under the department.</summary>
    public int MaintenanceRequests { get; init; }
}

/// <summary>
/// A branch or department that is still in use is not deleted: its users, vehicles, drivers, role and geofence
/// assignments and the records filed under it would keep an id that points nowhere. The caller is told what to
/// move first, or, when records are on file, to keep it.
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
            (usage.ChildBranches, "sub-branch", "sub-branches"),
            (usage.RoleAssignments, "role assignment", "role assignments"),
            (usage.GeofenceAssignments, "geofence assignment", "geofence assignments"),
            (usage.MaintenanceRequests, "maintenance request", "maintenance requests"),
            (usage.CargoShipments, "cargo shipment", "cargo shipments"));
        if (parts.Count == 0) return;

        // Records cannot be moved to another branch; the branch is kept (Inactive) instead.
        var next = usage.MaintenanceRequests > 0 || usage.CargoShipments > 0
            ? "Records on file keep it in use: set the branch to Inactive instead of deleting it."
            : "Move them to another branch before deleting it.";
        throw new ConflictException($"This branch still has {Join(parts)}. {next}", BranchInUseCode);
    }

    public static void EnsureDepartmentCanBeDeleted(DepartmentUsage usage)
    {
        var parts = Parts(
            (usage.Users, "user", "users"),
            (usage.Vehicles, "vehicle", "vehicles"),
            (usage.Drivers, "driver", "drivers"),
            (usage.RoleAssignments, "role assignment", "role assignments"),
            (usage.GeofenceAssignments, "geofence assignment", "geofence assignments"),
            (usage.MaintenanceRequests, "maintenance request", "maintenance requests"));
        if (parts.Count == 0) return;

        var next = usage.MaintenanceRequests > 0
            ? "Records on file keep it in use, so it cannot be deleted."
            : "Move them to another department before deleting it.";
        throw new ConflictException($"This department still has {Join(parts)}. {next}", DepartmentInUseCode);
    }

    private static List<string> Parts(params (int Count, string One, string Many)[] counts)
        => counts.Where(c => c.Count > 0).Select(c => $"{c.Count} {(c.Count == 1 ? c.One : c.Many)}").ToList();

    /// <summary>"3 users", "3 users and 1 driver", "3 users, 2 vehicles and 1 driver".</summary>
    private static string Join(IReadOnlyList<string> parts)
        => parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
}
