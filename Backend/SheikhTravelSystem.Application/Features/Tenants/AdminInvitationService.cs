using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Auth.Commands;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Application.Features.Tenants;

public interface IAdminInvitationService
{
    /// <summary>
    /// Emails the first administrator of a new company a link to set their own password.
    /// Returns false when the email did not go out; the company is not affected either way.
    /// </summary>
    Task<bool> InviteAsync(int tenantId, string adminEmail, string companyName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Emails a company's administrator a link to set a new password, when SheikhGo staff reset it
    /// from the company page. Same link and page as the invitation; different wording.
    /// Returns false when the email did not go out.
    /// </summary>
    Task<bool> SendPasswordResetAsync(int tenantId, string adminEmail, string companyName, CancellationToken cancellationToken = default);
}

/// <summary>
/// The invitation is a password-reset link with a longer life: the same token columns and the same
/// "set a new password" page as "Forgot password", so there is one way to set a password by link.
/// </summary>
public class AdminInvitationService(
    IAuthRepository authRepository,
    IEnumerable<INotificationChannelSender> channelSenders,
    IConfiguration configuration,
    ILogger<AdminInvitationService> logger) : IAdminInvitationService
{
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(72);

    public Task<bool> InviteAsync(
        int tenantId, string adminEmail, string companyName, CancellationToken cancellationToken = default)
        => SendLinkAsync(
            tenantId, adminEmail, companyName,
            "You have been invited to SheikhGo",
            company => $"An account has been created for you as the administrator of {company} on SheikhGo. Set your password to sign in.",
            "Set your password",
            cancellationToken);

    public Task<bool> SendPasswordResetAsync(
        int tenantId, string adminEmail, string companyName, CancellationToken cancellationToken = default)
        => SendLinkAsync(
            tenantId, adminEmail, companyName,
            "Set a new SheikhGo password",
            company => $"SheikhGo support started a password reset for your administrator account at {company}. Your old password no longer works. Set a new one to sign in.",
            "Set a new password",
            cancellationToken);

    /// <param name="intro">Takes the HTML-encoded company name.</param>
    private async Task<bool> SendLinkAsync(
        int tenantId, string adminEmail, string companyName,
        string subject, Func<string, string> intro, string buttonText,
        CancellationToken cancellationToken)
    {
        var user = await authRepository.FindActiveUserByEmailAsync(adminEmail.Trim(), cancellationToken);
        // Emails are unique across companies; the check keeps a link from ever going to another company's user.
        if (user is null || user.TenantId != tenantId)
        {
            logger.LogWarning("No administrator was found for tenant {TenantId}; no password link sent", tenantId);
            return false;
        }

        var sender = channelSenders.FirstOrDefault(s =>
            string.Equals(s.Channel, NotificationChannels.Email, StringComparison.OrdinalIgnoreCase));
        if (sender is null)
        {
            logger.LogWarning("Password link for user {UserId} was not sent: the email channel is unavailable", user.Id);
            return false;
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await authRepository.SetPasswordResetTokenAsync(
            user.Id, ForgotPasswordCommandHandler.Sha256(token), DateTime.UtcNow.Add(LinkLifetime), cancellationToken);

        var portal = configuration["Notifications:Email:PortalUrl"]?.TrimEnd('/')
            ?? "https://app.sheikhgo.com";
        var setPasswordUrl = $"{portal}/auth/reset-password?token={Uri.EscapeDataString(token)}";

        var html = $"""
            <!DOCTYPE html><html><body style="font-family:Segoe UI,Arial,sans-serif;background:#f4f7fb;padding:24px;">
            <div style="max-width:640px;margin:0 auto;background:#fff;border-radius:10px;overflow:hidden;">
              <div style="background:#0F766E;color:#fff;padding:20px;font-weight:700;">{WebUtility.HtmlEncode(subject)}</div>
              <div style="padding:20px;color:#334155;">
                <p>Hi {WebUtility.HtmlEncode(user.FullName)},</p>
                <p>{intro(WebUtility.HtmlEncode(companyName))} This link expires in {(int)LinkLifetime.TotalHours} hours.</p>
                <p style="margin:24px 0;"><a href="{WebUtility.HtmlEncode(setPasswordUrl)}"
                   style="background:#0F766E;color:#fff;padding:12px 18px;border-radius:8px;text-decoration:none;font-weight:700;">{WebUtility.HtmlEncode(buttonText)}</a></p>
                <p style="font-size:13px;color:#64748b;">Your sign-in email is {WebUtility.HtmlEncode(user.Email)}.
                   If the link has expired, use "Forgot password" on the sign-in page.</p>
              </div>
            </div></body></html>
            """;

        var result = await sender.SendAsync(
            new ChannelSendRequest(0, user.Id, user.TenantId, subject, html, NotificationChannels.Email, Email: user.Email),
            cancellationToken);

        if (!result.Success)
            logger.LogWarning("Password link email failed for user {UserId}: {Detail}", user.Id, result.Response);

        return result.Success;
    }
}
