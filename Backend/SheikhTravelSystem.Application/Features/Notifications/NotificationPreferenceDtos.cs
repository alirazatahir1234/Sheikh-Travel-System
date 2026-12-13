namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Tenant-wide notification preference for a single event code. Rows missing from the table
/// mean "use the system default" (everything on, no quiet hours), so a tenant that never
/// opens the settings page behaves exactly as before Branch 3.
/// </summary>
public sealed record NotificationPreferenceDto(
    int TenantId,
    string EventCode,
    bool SmsEnabled,
    bool PushEnabled,
    bool WebEnabled,
    int? QuietHoursStartHour,
    int? QuietHoursEndHour,
    bool CriticalOverride,
    DateTime UpdatedAt,
    string? UpdatedBy);

public sealed record UpsertNotificationPreferenceRequest(
    bool SmsEnabled,
    bool PushEnabled,
    bool WebEnabled,
    int? QuietHoursStartHour,
    int? QuietHoursEndHour,
    bool CriticalOverride);

/// <summary>
/// Fully-resolved view after applying defaults — what the dispatch engine actually consults.
/// Never null (callers get the system default when the DB has nothing).
/// </summary>
public sealed record ResolvedNotificationPreference(
    bool SmsEnabled,
    bool PushEnabled,
    bool WebEnabled,
    int? QuietHoursStartHour,
    int? QuietHoursEndHour,
    bool CriticalOverride)
{
    /// <summary>The "everything on, no quiet hours" fallback. Keeps behaviour unchanged for untouched tenants.</summary>
    public static readonly ResolvedNotificationPreference SystemDefault = new(
        SmsEnabled: true,
        PushEnabled: true,
        WebEnabled: true,
        QuietHoursStartHour: null,
        QuietHoursEndHour: null,
        CriticalOverride: true);

    /// <summary>
    /// True when <paramref name="localHour"/> (0-23) falls inside this preference's quiet-hours window.
    /// Supports both same-day windows (start=9, end=17 = 09:00–17:00) and wraparound
    /// (start=22, end=6 = 22:00–06:00). Returns false when quiet hours are not configured.
    /// </summary>
    public bool IsInQuietHours(int localHour)
    {
        if (QuietHoursStartHour is not int s || QuietHoursEndHour is not int e) return false;
        if (s == e) return false; // degenerate — ignore rather than silence 24h
        return s < e
            ? (localHour >= s && localHour < e)
            : (localHour >= s || localHour < e);
    }
}
