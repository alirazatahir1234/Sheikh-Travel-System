namespace SheikhTravelSystem.Application.Common;

public static class GuardianPermissions
{
    public const string View = "Guardian.View";
    public const string Manage = "Guardian.Manage";
    public const string Acknowledge = "Guardian.Acknowledge";
    public const string IncidentManage = "Guardian.IncidentManage";
    public const string Immobilize = "Guardian.Immobilize";

    public static readonly string[] All =
    [
        View,
        Manage,
        Acknowledge,
        IncidentManage
    ];

    /// <summary>
    /// Every Guardian permission code, including safety-critical <see cref="Immobilize"/>,
    /// used for ASP.NET Core authorization policy registration and registry metadata.
    /// </summary>
    public static readonly string[] AllPolicies =
    [
        View,
        Manage,
        Acknowledge,
        IncidentManage,
        Immobilize
    ];
}
