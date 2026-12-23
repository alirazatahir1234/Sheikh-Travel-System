using System.Security.Cryptography;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants;

/// <summary>How SheikhGo staff reset a company administrator's password.</summary>
public static class TenantAdminPasswordResetMode
{
    /// <summary>Email the administrator a link to set a new password (the default).</summary>
    public const string Link = "Link";

    /// <summary>Generate a temporary password that staff see once and hand over.</summary>
    public const string TemporaryPassword = "TemporaryPassword";

    /// <summary>Set a caller-supplied custom password directly.</summary>
    public const string CustomPassword = "CustomPassword";

    public static bool IsKnown(string? mode) => mode is Link or TemporaryPassword or CustomPassword;
}

/// <summary>
/// Resets the password of the one administrator shown on the company page (the first active
/// administrator of the company), never of anyone else in it. Either way the administrator's
/// sessions end and the reset is written to the audit trail; no password is ever logged.
/// </summary>
public record ResetTenantAdminPasswordCommand(int TenantId, string Mode, string? NewPassword = null)
    : IRequest<ApiResponse<TenantAdminPasswordResetResult>>;

/// <param name="TemporaryPassword">Only for <see cref="TenantAdminPasswordResetMode.TemporaryPassword"/>; shown once.</param>
public record TenantAdminPasswordResetResult(
    string Mode,
    string AdminEmail,
    bool EmailSent,
    string? TemporaryPassword);

public class ResetTenantAdminPasswordCommandValidator : AbstractValidator<ResetTenantAdminPasswordCommand>
{
    public ResetTenantAdminPasswordCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Mode)
            .Must(TenantAdminPasswordResetMode.IsKnown)
            .WithMessage("Choose how to reset the password: Link, TemporaryPassword, or CustomPassword.");

        When(x => x.Mode == TenantAdminPasswordResetMode.CustomPassword, () =>
        {
            RuleFor(x => x.NewPassword)
                .NotEmpty().WithMessage("Custom password is required.")
                .Must(p => !string.IsNullOrWhiteSpace(p)).WithMessage("Password cannot be blank.")
                .MinimumLength(6).WithMessage("Password must be at least 6 characters.")
                .MaximumLength(128).WithMessage("Password must be at most 128 characters.");
        });

        When(x => x.Mode != TenantAdminPasswordResetMode.CustomPassword, () =>
        {
            RuleFor(x => x.NewPassword)
                .Empty().WithMessage("Leave custom password empty unless setting a custom password.");
        });
    }
}

public class ResetTenantAdminPasswordCommandHandler(
    IPlatformRepository platformRepository,
    IUserRepository userRepository,
    IPlatformScope platformScope,
    IPasswordHasher passwordHasher,
    IAuthSessionService authSessions,
    IAdminInvitationService passwordLinks,
    IAuditEngine auditEngine,
    ILogger<ResetTenantAdminPasswordCommandHandler> logger)
    : IRequestHandler<ResetTenantAdminPasswordCommand, ApiResponse<TenantAdminPasswordResetResult>>
{
    public async Task<ApiResponse<TenantAdminPasswordResetResult>> Handle(
        ResetTenantAdminPasswordCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        var company = await platformRepository.GetTenantDetailRowAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);
        var admin = await platformRepository.GetTenantAdminInfoAsync(request.TenantId, cancellationToken);
        if (admin is null)
            return ApiResponse<TenantAdminPasswordResetResult>.FailResponse("This company has no administrator account.");
        if (!admin.IsActive)
            return ApiResponse<TenantAdminPasswordResetResult>.FailResponse(
                "The administrator account is disabled. Enable it on Users before resetting its password.");

        string? temporaryPassword = null;
        var emailSent = false;

        if (request.Mode == TenantAdminPasswordResetMode.Link)
        {
            // The link goes out first. If the email fails nothing is changed, so the administrator
            // is never locked out by a reset they were not told about.
            emailSent = await SendLinkAsync(request.TenantId, admin.Email, company.Name, cancellationToken);
            if (!emailSent)
                return ApiResponse<TenantAdminPasswordResetResult>.FailResponse(
                    "The email could not be sent, so nothing was changed. Try again, or use a temporary password.");

            // The old password stops working: a random one nobody sees replaces it; the link sets the new one.
            await ReplacePasswordAsync(admin.Id, request.TenantId, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), cancellationToken);
        }
        else if (request.Mode == TenantAdminPasswordResetMode.CustomPassword)
        {
            await ReplacePasswordAsync(admin.Id, request.TenantId, request.NewPassword!, cancellationToken);
        }
        else
        {
            temporaryPassword = TemporaryPasswordGenerator.Generate();
            await ReplacePasswordAsync(admin.Id, request.TenantId, temporaryPassword, cancellationToken);
        }

        await auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: TenantAuditEventKeys.AdminPasswordReset,
            EntityType: "User",
            EntityId: admin.Id,
            Action: request.Mode,
            Success: true,
            Message: request.Mode switch
            {
                TenantAdminPasswordResetMode.Link => "Administrator password reset by SheikhGo staff: link emailed, sessions ended",
                TenantAdminPasswordResetMode.CustomPassword => "Administrator password reset by SheikhGo staff: custom password set, sessions ended",
                _ => "Administrator password reset by SheikhGo staff: temporary password issued, sessions ended"
            },
            TargetTenantId: request.TenantId,
            FailPolicy: AuditFailPolicy.FailLoud), cancellationToken);

        return ApiResponse<TenantAdminPasswordResetResult>.SuccessResponse(
            new TenantAdminPasswordResetResult(request.Mode, admin.Email, emailSent, temporaryPassword),
            request.Mode switch
            {
                TenantAdminPasswordResetMode.Link => "A link to set a new password was emailed to the administrator.",
                TenantAdminPasswordResetMode.CustomPassword => "Custom password set for the administrator.",
                _ => "Temporary password created. It is shown once."
            });
    }

    private async Task<bool> SendLinkAsync(int tenantId, string email, string companyName, CancellationToken cancellationToken)
    {
        try
        {
            return await passwordLinks.SendPasswordResetAsync(tenantId, email, companyName, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The password link for the administrator of tenant {TenantId} failed", tenantId);
            return false;
        }
    }

    /// <summary>One user only: new hash, lockout cleared, every session ended.</summary>
    private async Task ReplacePasswordAsync(int userId, int tenantId, string password, CancellationToken cancellationToken)
    {
        await userRepository.AdminResetPasswordAsync(userId, tenantId, passwordHasher.Hash(password), cancellationToken);
        await authSessions.RevokeAllForUserAsync(userId, AuthSessionLimits.RevokeReasonPasswordReset, cancellationToken);
    }
}

/// <summary>Audit event keys of company management by SheikhGo staff.</summary>
public static class TenantAuditEventKeys
{
    /// <summary>Not an <c>auth.*</c> key on purpose: a company's "audit login events" switch must not hide it.</summary>
    public const string AdminPasswordReset = "platform.tenant.admin_password_reset";
    public const string Activate = "platform.tenant.activate";
    public const string Deactivate = "platform.tenant.deactivate";
}
