namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Permission codes of Subscription Management. The <c>Platform.*</c> codes only work on a
/// platform-tenant token (<see cref="Common.PlatformPermissions.IsPlatformScopePermission"/>);
/// the <c>Tenant.*</c> codes belong to a company's own owner and billing roles.
/// </summary>
public static class SubscriptionPermissions
{
    /// <summary>List and view every company's subscription.</summary>
    public const string View = "Platform.Subscriptions.View";
    /// <summary>Create, edit, publish and archive plans.</summary>
    public const string PlansManage = "Platform.Plans.Manage";
    /// <summary>Record a payment, void an invoice, issue a credit note.</summary>
    public const string RecordPayment = "Platform.Billing.RecordPayment";
    /// <summary>Extend access or grant grace, up to <see cref="ShortExtensionDays"/> days.</summary>
    public const string Extend = "Platform.Subscriptions.Extend";
    /// <summary>Extend access for longer than <see cref="ShortExtensionDays"/> days.</summary>
    public const string ExtendLong = "Platform.Subscriptions.ExtendLong";
    /// <summary>Assign or change plan, units and billing cycle; cancel at period end.</summary>
    public const string ChangePlan = "Platform.Subscriptions.ChangePlan";
    /// <summary>Add, approve and remove module or limit overrides.</summary>
    public const string Override = "Platform.Subscriptions.Override";
    /// <summary>Activate, suspend and reactivate.</summary>
    public const string Suspend = "Platform.Subscriptions.Suspend";
    /// <summary>Terminate (typed code and a second approver).</summary>
    public const string Terminate = "Platform.Subscriptions.Terminate";
    /// <summary>Activate, suspend and deactivate device licences.</summary>
    public const string DeviceLicence = "Platform.Devices.Licence";

    /// <summary>A company's own plan, usage and invoices. Also what makes a user a "billing user".</summary>
    public const string TenantBillingView = "Tenant.Billing.View";
    /// <summary>Cancel at period end, ask for a plan change.</summary>
    public const string TenantBillingManage = "Tenant.Billing.Manage";

    /// <summary>Platform finance may extend this many days; longer needs <see cref="ExtendLong"/>.</summary>
    public const int ShortExtensionDays = 7;

    public const string RolePlatformFinance = "PLATFORM_FINANCE";
    public const string RolePlatformSupport = "PLATFORM_SUPPORT";

    public static readonly (string Code, string Description)[] Catalog =
    [
        (View, "List and view subscriptions of all companies"),
        (PlansManage, "Create, edit, publish and archive subscription plans"),
        (RecordPayment, "Record subscription payments, void invoices, issue credit notes"),
        (Extend, "Extend subscription access or grant grace (up to 7 days)"),
        (ExtendLong, "Extend subscription access for longer than 7 days"),
        (ChangePlan, "Assign or change a company's plan, units and billing cycle"),
        (Override, "Add, approve or remove module and limit overrides"),
        (Suspend, "Activate, suspend and reactivate subscriptions"),
        (Terminate, "Terminate a subscription (second approver required)"),
        (DeviceLicence, "Activate, suspend and deactivate GPS device licences"),
        (TenantBillingView, "View own company plan, usage and invoices"),
        (TenantBillingManage, "Cancel at period end and request plan changes"),
    ];

    public static readonly string[] PlatformCodes =
        [View, PlansManage, RecordPayment, Extend, ExtendLong, ChangePlan, Override, Suspend, Terminate, DeviceLicence];

    /// <summary>Platform finance: money and dates, not plans, overrides or suspension.</summary>
    public static readonly string[] PlatformFinance = [View, RecordPayment, Extend, ChangePlan, TenantBillingView];

    /// <summary>Platform support: read, and device licences.</summary>
    public static readonly string[] PlatformSupport = [View, DeviceLicence, TenantBillingView];

    public static readonly string[] TenantOwner = [TenantBillingView, TenantBillingManage];
}
