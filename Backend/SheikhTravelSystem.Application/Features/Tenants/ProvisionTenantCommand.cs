using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Domain.Constants;

namespace SheikhTravelSystem.Application.Features.Tenants;

/// <summary>What creating a company returns: its id and what happened to the administrator's invitation.</summary>
public sealed record ProvisionTenantResult(int TenantId, string AdminInvitation)
{
    public const string InvitationSent = "Sent";
    /// <summary>The company exists, but the email did not go out: the administrator has no way in yet.</summary>
    public const string InvitationFailed = "Failed";
    public const string InvitationNotRequested = "NotRequested";
}

public record ProvisionTenantCommand : IRequest<ApiResponse<ProvisionTenantResult>>
{
    // 1. Tenant profile
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string? Code { get; init; }
    public string TenantType { get; init; } = "Travel Agency";
    public string IndustryType { get; init; } = "Logistics & Transport";
    public string StorageModel { get; init; } = "SharedDatabase";
    public string Status { get; init; } = "Active";
    public string? DataRegion { get; init; } = "UAE";
    /// <summary>The registered name of the company, when it differs from the display name.</summary>
    public string? LegalName { get; init; }
    public string? TradeLicenseNumber { get; init; }
    /// <summary>Seeds the company's own "Phone" setting (Settings → General).</summary>
    public string? CompanyPhone { get; init; }
    /// <summary>Notes of platform staff. Never shown to the company.</summary>
    public string? InternalNotes { get; init; }

    // 2. Subscription & modules
    public string? PlanName { get; init; } = "Enterprise";
    /// <summary>
    /// Plan code from the published plans list. When sent, takes precedence over PlanName.
    /// Old ERP builds send only PlanName; a name that matches no known plan is refused instead
    /// of falling back to Enterprise.
    /// </summary>
    public string? PlanCode { get; init; }
    public int? MaxUsers { get; init; } = 100;
    public int? MaxVehicles { get; init; } = 500;
    public int? MaxDrivers { get; init; } = 500;
    public int? MaxBranches { get; init; } = 50;
    /// <summary>Licensed GPS devices: each is a billed vehicle, at the plan's unit price (the plan's minimum applies).</summary>
    public int? MaxGpsDevices { get; init; } = 1;
    public IReadOnlyList<string>? ModuleCodes { get; init; }

    /// <summary>Monthly or Yearly. Defaults to <see cref="SubscriptionBillingCycle.Default"/>.</summary>
    public string? BillingCycle { get; init; } = SubscriptionBillingCycle.Default;
    /// <summary>First day of the subscription (UTC date). Defaults to today.</summary>
    public DateTime? SubscriptionStartDate { get; init; }
    /// <summary>Optional override; defaults to start date + one billing cycle.</summary>
    public DateTime? SubscriptionEndDate { get; init; }

    // 3. Initial admin
    public string AdminFullName { get; init; } = string.Empty;
    public string AdminEmail { get; init; } = string.Empty;
    /// <summary>A password typed by the operator. Left empty when <see cref="SendAdminInvitation"/> is set.</summary>
    public string AdminPassword { get; init; } = string.Empty;
    /// <summary>
    /// Email the administrator a link to set their own password instead of taking one here.
    /// The account is created with a random password nobody is told.
    /// </summary>
    public bool SendAdminInvitation { get; init; }
    public string? AdminMobile { get; init; }

    // 4. Contact & localization
    public string? Country { get; init; } = "United Arab Emirates";
    public string? CurrencyCode { get; init; } = AppConstants.DefaultCurrency;
    /// <summary>IANA timezone; null/blank → platform default (Localization:DefaultTimeZone).</summary>
    public string? TimeZone { get; init; }
    public string? Website { get; init; }
    public string? SupportEmail { get; init; }

    // 5. Security
    public bool IsMfaRequired { get; init; }
    public int PasswordExpiryDays { get; init; } = 90;
    public int SessionTimeoutMinutes { get; init; } = 30;
    public bool IsGdprEnabled { get; init; } = true;
    public bool IsAuditLoggingEnabled { get; init; } = true;
    public bool IsVatEnabled { get; init; }

    // 6. Organization bootstrap
    public bool GenerateOrganizationStructure { get; init; } = true;
    public string? HeadOfficeName { get; init; } = "Head Office";
    public string? DefaultBranchName { get; init; } = "Main Operations Center";
    public string? DefaultDepartments { get; init; } = "Operations,Finance,Fleet,HR";

    // 7. Billing
    public string? BillingContactName { get; init; }
    public string? BillingEmail { get; init; }
    public string? BillingAddress { get; init; }
    public string? CompanyTRN { get; init; }

    // 8. GPS provisioning
    public string? GpsProviderName { get; init; }
}
