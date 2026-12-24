namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Switches of Subscription Management (configuration section <c>SubscriptionManagement</c>).
/// None of them is a secret.
/// </summary>
public sealed class SubscriptionManagementOptions
{
    public const string Section = "SubscriptionManagement";

    /// <summary>
    /// Off = statuses are still computed and shown, but no tenant is restricted by them: no 402,
    /// no login block, no read-only. The switch for a dry run before enforcement goes live.
    /// </summary>
    public bool EnforcementEnabled { get; set; } = true;

    /// <summary>
    /// On = a company with GPS is also blocked from the module APIs that used to be open to everybody
    /// (CRM, Finance, Bookings, Routes, Analytics) when it is not licensed for them. Off = such a call
    /// is only logged. Switch it on once the log is quiet. Companies without GPS are always blocked.
    /// </summary>
    public bool BlockUnlicensedModules { get; set; }

    /// <summary>
    /// On = a tenant whose GPS intake is off (expired, or suspended longer than the plan allows)
    /// has its incoming positions dropped and its devices disabled in Traccar, and a suspended
    /// device licence disables that device. Off by default: switched on, this acts on customers'
    /// real trackers.
    /// </summary>
    public bool GpsIntakeEnforcement { get; set; }

    /// <summary>The hourly engine: status changes, renewals, invoices, reminders.</summary>
    public bool LifecycleEngineEnabled { get; set; } = true;

    public int LifecycleIntervalMinutes { get; set; } = 60;

    /// <summary>Emails for invoices and dunning notices.</summary>
    public bool NotificationsEnabled { get; set; } = true;
}
