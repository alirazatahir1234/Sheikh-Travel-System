using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Tenants;

/// <summary>
/// What the platform records about a company beyond its display name. Read and written only by
/// platform staff; <see cref="InternalNotes"/> is never returned by a company-facing endpoint.
/// </summary>
public sealed class TenantCompanyRecord
{
    public const int LegalNameMaxLength = 200;
    public const int TradeLicenseNumberMaxLength = 100;
    public const int InternalNotesMaxLength = 2000;

    /// <summary>
    /// The rule of the company's own Settings → General "Phone" field (digits only, 7 to 20).
    /// A number saved here in another shape would make that page refuse to save.
    /// </summary>
    public const string CompanyPhoneMessage = "Company phone must be 7 to 20 digits, without spaces or symbols.";

    public static bool IsValidCompanyPhone(string? phone) =>
        string.IsNullOrWhiteSpace(phone)
        || System.Text.RegularExpressions.Regex.IsMatch(phone.Trim(), @"^\d{7,20}$");

    /// <summary>Where the company phone lives: the company's own General settings.</summary>
    public const string PhoneSettingCategory = "General";
    public const string PhoneSettingKey = "Phone";

    public string? LegalName { get; set; }
    public string? TradeLicenseNumber { get; set; }
    /// <summary>The company's own "Phone" setting (Settings → General), which its administrators can also change.</summary>
    public string? CompanyPhone { get; set; }
    public string? InternalNotes { get; set; }

    /// <summary>Trimmed, with a blank field stored as nothing.</summary>
    public TenantCompanyRecord Normalized() => new()
    {
        LegalName = Clean(LegalName),
        TradeLicenseNumber = Clean(TradeLicenseNumber),
        CompanyPhone = Clean(CompanyPhone),
        InternalNotes = Clean(InternalNotes)
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public record UpdateTenantCompanyRecordCommand(
    int TenantId,
    string? LegalName,
    string? TradeLicenseNumber,
    string? CompanyPhone,
    string? InternalNotes) : IRequest<ApiResponse<bool>>, IAuditableCommand, IAuditTargetsTenant
{
    // The audit trail records who changed which company's record and when, never the values.
    public string AuditAction => "Update";
    public string AuditEntityName => "TenantCompanyRecord";
    public int? AuditEntityId => TenantId;
    public int AuditTargetTenantId => TenantId;
}

public class UpdateTenantCompanyRecordCommandValidator : AbstractValidator<UpdateTenantCompanyRecordCommand>
{
    public UpdateTenantCompanyRecordCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.LegalName).MaximumLength(TenantCompanyRecord.LegalNameMaxLength);
        RuleFor(x => x.TradeLicenseNumber).MaximumLength(TenantCompanyRecord.TradeLicenseNumberMaxLength);
        RuleFor(x => x.CompanyPhone)
            .Must(TenantCompanyRecord.IsValidCompanyPhone).WithMessage(TenantCompanyRecord.CompanyPhoneMessage);
        RuleFor(x => x.InternalNotes).MaximumLength(TenantCompanyRecord.InternalNotesMaxLength);
    }
}

public class UpdateTenantCompanyRecordCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope)
    : IRequestHandler<UpdateTenantCompanyRecordCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        UpdateTenantCompanyRecordCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            return ApiResponse<bool>.FailResponse("Only platform operators can change a company's record.");
        platformScope.EnsureTenantAccess(request.TenantId);

        var record = new TenantCompanyRecord
        {
            LegalName = request.LegalName,
            TradeLicenseNumber = request.TradeLicenseNumber,
            CompanyPhone = request.CompanyPhone,
            InternalNotes = request.InternalNotes
        }.Normalized();

        if (!await platformRepository.UpdateTenantCompanyRecordAsync(request.TenantId, record, cancellationToken))
            throw new NotFoundException("Tenant", request.TenantId);

        return ApiResponse<bool>.SuccessResponse(true, "Company record updated.");
    }
}

/// <summary>Whether a slug is still free, so Add Company can say so before the form is submitted.</summary>
public record GetTenantSlugAvailabilityQuery(string? Slug) : IRequest<ApiResponse<TenantSlugAvailabilityDto>>;

public sealed record TenantSlugAvailabilityDto(string Slug, bool Available);

public class GetTenantSlugAvailabilityQueryValidator : AbstractValidator<GetTenantSlugAvailabilityQuery>
{
    public GetTenantSlugAvailabilityQueryValidator()
    {
        // The same rule as ProvisionTenantCommandValidator, after the trim and lower-casing the handler applies.
        RuleFor(x => x.Slug)
            .NotEmpty().WithMessage("Slug is required.")
            .MaximumLength(100)
            .Must(slug => System.Text.RegularExpressions.Regex.IsMatch((slug ?? string.Empty).Trim().ToLowerInvariant(), "^[a-z0-9-]+$"))
            .WithMessage("Slug must contain only lowercase letters, numbers, and hyphens.");
    }
}

public class GetTenantSlugAvailabilityQueryHandler(
    ITenantRepository tenantRepository,
    IPlatformScope platformScope)
    : IRequestHandler<GetTenantSlugAvailabilityQuery, ApiResponse<TenantSlugAvailabilityDto>>
{
    public async Task<ApiResponse<TenantSlugAvailabilityDto>> Handle(
        GetTenantSlugAvailabilityQuery request, CancellationToken cancellationToken)
    {
        // Which slugs exist is a fact about every company, so only an operator who can create one may ask.
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            return ApiResponse<TenantSlugAvailabilityDto>.FailResponse("Only platform operators can check a slug.");

        var slug = (request.Slug ?? string.Empty).Trim().ToLowerInvariant();
        var taken = await tenantRepository.SlugExistsAsync(slug, cancellationToken);
        return ApiResponse<TenantSlugAvailabilityDto>.SuccessResponse(new TenantSlugAvailabilityDto(slug, !taken));
    }
}
