namespace SheikhTravelSystem.Application.Common;

public static class GuardianPermissions
{
    public const string View = "Guardian.View";
    public const string Manage = "Guardian.Manage";
    public const string Acknowledge = "Guardian.Acknowledge";

    public static readonly string[] All =
    [
        View,
        Manage,
        Acknowledge
    ];
}
