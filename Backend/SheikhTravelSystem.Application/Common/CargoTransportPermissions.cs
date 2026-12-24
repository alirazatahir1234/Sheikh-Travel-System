namespace SheikhTravelSystem.Application.Common;

/// <summary>Bilties, loading and live cargo. Separate from <see cref="CargoClearancePermissions"/> so a dispatcher gets no customs or finance.</summary>
public static class CargoTransportPermissions
{
    public const string View = "Cargo.Consignments.View";
    public const string Manage = "Cargo.Consignments.Manage";
    public const string LoadsManage = "Cargo.Loads.Manage";

    public static readonly string[] All = [View, Manage, LoadsManage];
}
