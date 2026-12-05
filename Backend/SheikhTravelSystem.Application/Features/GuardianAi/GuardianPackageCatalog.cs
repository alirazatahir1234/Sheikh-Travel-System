namespace SheikhTravelSystem.Application.Features.GuardianAi;

public sealed record GuardianPackageTier(
    string Key,
    string Name,
    string Tagline,
    bool IncludesLiveTracking,
    bool IncludesGeofenceAndIgnitionAlerts,
    bool IncludesOfflineAlerts,
    bool IncludesAiRiskScoring,
    bool IncludesPowerCutAlerts,
    bool IncludesWhatsAppAndVoiceEscalation,
    bool IncludesEmergencyContacts,
    bool IncludesTheftIncidentManagement,
    bool IncludesSecurityOperationsCenter,
    bool IncludesBackupTrackerSupport,
    bool IncludesCustomSecurityRules,
    bool IncludesSafeRemoteImmobilization);

public static class GuardianPackageCatalog
{
    public const string Basic = "guardian_basic";
    public const string Advanced = "guardian_advanced";
    public const string Enterprise = "guardian_enterprise";

    public static IReadOnlyList<GuardianPackageTier> All { get; } =
    [
        new GuardianPackageTier(
            Key: Basic,
            Name: "Guardian Basic",
            Tagline: "Essential tracking and proactive movement/ignition alerts",
            IncludesLiveTracking: true,
            IncludesGeofenceAndIgnitionAlerts: true,
            IncludesOfflineAlerts: true,
            IncludesAiRiskScoring: false,
            IncludesPowerCutAlerts: false,
            IncludesWhatsAppAndVoiceEscalation: false,
            IncludesEmergencyContacts: false,
            IncludesTheftIncidentManagement: false,
            IncludesSecurityOperationsCenter: false,
            IncludesBackupTrackerSupport: false,
            IncludesCustomSecurityRules: false,
            IncludesSafeRemoteImmobilization: false),
        new GuardianPackageTier(
            Key: Advanced,
            Name: "Guardian Advanced",
            Tagline: "AI risk scoring, power-cut protection, multi-channel escalation, and theft incident recovery",
            IncludesLiveTracking: true,
            IncludesGeofenceAndIgnitionAlerts: true,
            IncludesOfflineAlerts: true,
            IncludesAiRiskScoring: true,
            IncludesPowerCutAlerts: true,
            IncludesWhatsAppAndVoiceEscalation: true,
            IncludesEmergencyContacts: true,
            IncludesTheftIncidentManagement: true,
            IncludesSecurityOperationsCenter: false,
            IncludesBackupTrackerSupport: false,
            IncludesCustomSecurityRules: false,
            IncludesSafeRemoteImmobilization: false),
        new GuardianPackageTier(
            Key: Enterprise,
            Name: "Guardian Enterprise",
            Tagline: "Full fleet SOC management, custom security rules, backup trackers, and safe immobilization",
            IncludesLiveTracking: true,
            IncludesGeofenceAndIgnitionAlerts: true,
            IncludesOfflineAlerts: true,
            IncludesAiRiskScoring: true,
            IncludesPowerCutAlerts: true,
            IncludesWhatsAppAndVoiceEscalation: true,
            IncludesEmergencyContacts: true,
            IncludesTheftIncidentManagement: true,
            IncludesSecurityOperationsCenter: true,
            IncludesBackupTrackerSupport: true,
            IncludesCustomSecurityRules: true,
            IncludesSafeRemoteImmobilization: true)
    ];

    public static GuardianPackageTier? Find(string? key) =>
        string.IsNullOrWhiteSpace(key)
            ? null
            : All.FirstOrDefault(p => string.Equals(p.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
}
