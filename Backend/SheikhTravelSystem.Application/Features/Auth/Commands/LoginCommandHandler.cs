using System.Security.Cryptography;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.Auth.Commands;

/// <summary>
/// Authenticates users and issues access/refresh tokens.
/// Soft-enforces Stage 13 security policies (lockout, password age, IP allowlist).
/// </summary>
public class LoginCommandHandler(
    IAuthRepository authRepository,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IAuthSessionService authSessions,
    IUserAccessService userAccessService,
    IUserPresenceService presence,
    ISecurityEngine securityEngine,
    IAuditEngine auditEngine,
    IPlatformRepository platformRepository,
    SheikhTravelSystem.Application.Features.Subscriptions.IEntitlementService entitlements,
    IConfiguration configuration,
    ILogger<LoginCommandHandler> logger) : IRequestHandler<LoginCommand, ApiResponse<LoginResponse>>
{
    public async Task<ApiResponse<LoginResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var user = await authRepository.FindActiveUserByEmailOrPhoneAsync(request.Email, cancellationToken);

        if (user is null)
        {
            // Do the same work as a real password check, so the time the answer takes does not
            // reveal whether an account exists for this email or phone.
            VerifyAgainstNoAccount(request.Password);
            logger.LogWarning("Failed login attempt for email {Email}", request.Email);
            await TryAuditLoginAsync(
                new AuditEventWrite(
                    EventKey: AuditEventKeys.LoginFailed,
                    EntityType: "User",
                    Action: "LoginFailed",
                    Success: false,
                    Message: "Unknown user",
                    TenantId: PlatformTenant.Id,
                    TargetTenantId: null,
                    IpAddress: request.ClientIp,
                    FailPolicy: AuditFailPolicy.FailOpenLoud),
                cancellationToken);
            return ApiResponse<LoginResponse>.FailResponse("Invalid email or password.");
        }

        IReadOnlyDictionary<string, string> policies;
        try
        {
            policies = await securityEngine.GetEffectiveMapAsync(user.TenantId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Security engine unavailable during login for tenant {TenantId}", user.TenantId);
            policies = new Dictionary<string, string>();
        }

        if (user.LockoutEndUtc is DateTime lockoutEnd && lockoutEnd > DateTime.UtcNow)
        {
            await TryAuditLoginAsync(
                new AuditEventWrite(
                    EventKey: AuditEventKeys.Lockout,
                    EntityType: "User",
                    EntityId: user.Id,
                    Action: "Lockout",
                    Success: false,
                    Message: "Login attempted while locked",
                    TenantId: user.TenantId,
                    TargetTenantId: user.TenantId,
                    UserId: user.Id,
                    IpAddress: request.ClientIp,
                    FailPolicy: AuditFailPolicy.FailOpenLoud),
                cancellationToken);
            return ApiResponse<LoginResponse>.FailResponse(LockedOutMessage(lockoutEnd, DateTime.UtcNow));
        }

        var clientIp = request.ClientIp;
        var restrictIp = securityEngine.GetBool(policies, SecurityPolicyKeys.IpRestrictEnabled, false);
        var cidrs = securityEngine.GetString(policies, SecurityPolicyKeys.IpAllowedCidrs, "");
        if (!securityEngine.IsClientIpAllowed(clientIp, restrictIp, cidrs))
        {
            logger.LogWarning("Login blocked by IP policy for {Email} from {Ip}", request.Email, clientIp);
            return ApiResponse<LoginResponse>.FailResponse("Login not allowed from this network.");
        }

        if (!passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            logger.LogWarning("Failed login attempt for email {Email}", request.Email);
            await RecordFailedAttemptAsync(user, policies, securityEngine, cancellationToken);
            var maxAttempts = securityEngine.GetInt(policies, SecurityPolicyKeys.LockoutMaxAttempts, 0);
            var nextAttempts = user.FailedLoginAttempts + 1;
            var locked = maxAttempts > 0 && nextAttempts >= maxAttempts;
            await TryAuditLoginAsync(
                new AuditEventWrite(
                    EventKey: locked ? AuditEventKeys.Lockout : AuditEventKeys.LoginFailed,
                    EntityType: "User",
                    EntityId: user.Id,
                    Action: locked ? "Lockout" : "LoginFailed",
                    Success: false,
                    Message: locked ? "Account locked after failed attempts" : "Invalid password",
                    TenantId: user.TenantId,
                    TargetTenantId: user.TenantId,
                    UserId: user.Id,
                    IpAddress: request.ClientIp,
                    FailPolicy: AuditFailPolicy.FailOpenLoud),
                cancellationToken);
            return ApiResponse<LoginResponse>.FailResponse("Invalid email or password.");
        }

        var mustChangePassword = await authRepository.ReadMustChangePasswordAsync(user.Id, user.TenantId, cancellationToken);

        if (!mustChangePassword)
        {
            var maxAge = securityEngine.GetInt(policies, SecurityPolicyKeys.PasswordMaxAgeDays, 0);
            var passwordChangedAt = user.PasswordChangedAt ?? user.CreatedAt;
            if (securityEngine.IsPasswordExpired(passwordChangedAt, maxAge))
            {
                return ApiResponse<LoginResponse>.FailResponse(
                    "Password expired. Please reset your password or contact an administrator.");
            }
        }

        await authRepository.ClearFailedLoginAttemptsAsync(user.Id, cancellationToken);

        int? driverId = null;
        if (user.Role == UserRole.Driver)
        {
            driverId = await authRepository.GetDriverIdByUserIdAsync(user.Id, cancellationToken);
        }

        var access = await userAccessService.ResolveAsync(user.Id, user.TenantId, cancellationToken);
        var blocked = await SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionLoginGate.CheckAsync(
            platformRepository, entitlements, user.TenantId, access.Permissions, cancellationToken);
        if (blocked is { } gate)
            return ApiResponse<LoginResponse>.FailResponse(gate.Message, code: gate.Code);

        if (mustChangePassword)
        {
            var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var ticketHash = ForgotPasswordCommandHandler.Sha256(ticket);
            await authRepository.SetPasswordResetTokenAsync(user.Id, ticketHash, DateTime.UtcNow.AddMinutes(15), cancellationToken);
            var fail = ApiResponse<LoginResponse>.FailResponse(
                "Set a new password first: update the app, or sign in once at www.sheikhgo.com.",
                code: "password_change_required");
            fail.Data = new LoginResponse("", "", user.FullName, "", PasswordChangeTicket: ticket);
            return fail;
        }

        var domainUser = new Domain.Entities.User
        {
            Id = user.Id,
            TenantId = user.TenantId,
            FullName = user.FullName,
            Email = user.Email,
            PasswordHash = user.PasswordHash,
            Phone = user.Phone,
            Role = user.Role,
            IsActive = user.IsActive,
            RefreshToken = user.RefreshToken,
            RefreshTokenExpiryTime = user.RefreshTokenExpiryTime,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt,
            IsDeleted = user.IsDeleted
        };
        var refreshToken = jwtTokenService.GenerateRefreshToken();
        var expiryDays = int.TryParse(configuration["JwtSettings:RefreshTokenExpiryDays"], out var days) ? days : 7;
        var refreshExpiry = DateTime.UtcNow.AddDays(expiryDays);

        // Tenant-wide concurrent sessions — block when over AuthSessionLimits cap (0 = unlimited).
        var session = await authSessions.CreateSessionAsync(
            user.TenantId,
            user.Id,
            refreshToken,
            refreshExpiry,
            AuthSessionLimits.ClientKindWeb,
            cancellationToken);
        if (session.LimitReached)
        {
            return ApiResponse<LoginResponse>.FailResponse(
                AuthSessionLimits.LimitReachedMessage,
                code: AuthSessionLimits.LimitReachedCode);
        }

        var accessToken = jwtTokenService.GenerateAccessToken(domainUser, driverId, access, session.SessionId);

        logger.LogInformation("User {Email} logged in successfully", request.Email);
        try
        {
            await presence.MarkLoginAsync(user.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to record login presence for user {UserId}", user.Id);
        }

        await TryAuditLoginAsync(
            new AuditEventWrite(
                EventKey: AuditEventKeys.LoginSuccess,
                EntityType: "User",
                EntityId: user.Id,
                Action: "Login",
                Success: true,
                Message: "Login successful",
                TenantId: user.TenantId,
                TargetTenantId: user.TenantId,
                UserId: user.Id,
                IpAddress: request.ClientIp,
                FailPolicy: AuditFailPolicy.FailOpenLoud),
            cancellationToken);

        var orderedRoles = RoleCodePriority.OrderByPrivilege(access.RoleCodes);
        var primaryRole = RoleCodePriority.SelectPrimary(orderedRoles) ?? user.Role.ToString();
        var response = new LoginResponse(
            accessToken,
            refreshToken,
            user.FullName,
            primaryRole,
            user.Email,
            user.Phone,
            user.TenantId,
            user.Id,
            orderedRoles,
            access.Permissions);
        return ApiResponse<LoginResponse>.SuccessResponse(response, "Login successful.");
    }

    /// <summary>
    /// What a locked-out user reads: the minutes left, never a raw UTC timestamp, which a reader
    /// in another time zone takes for local time and waits hours too long (or not long enough).
    /// </summary>
    internal static string LockedOutMessage(DateTime lockoutEndUtc, DateTime nowUtc)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((lockoutEndUtc - nowUtc).TotalMinutes));
        var wait = minutes == 1 ? "1 minute" : $"{minutes} minutes";
        return $"Too many failed sign-in attempts. This account is locked for about {wait}. "
            + "Try again later, or reset your password.";
    }

    /// <summary>Bcrypt check against a hash nobody knows the password of; the result is always "no match".</summary>
    private void VerifyAgainstNoAccount(string password)
    {
        try
        {
            passwordHasher.Verify(password, DriverApp.Commands.DriverLoginCommandHandler.DummyPasswordHash);
        }
        catch (Exception)
        {
            // The outcome is not used; only the time spent matters.
        }
    }

    /// <summary>
    /// Login audit is fail-open (never block auth) but MUST alert on write failure (SG-07).
    /// </summary>
    private async Task TryAuditLoginAsync(AuditEventWrite write, CancellationToken cancellationToken)
    {
        try
        {
            await auditEngine.RecordAsync(write, cancellationToken);
        }
        catch (Exception ex)
        {
            AuditWriteMetrics.RecordFailure(write.EventKey, "login_audit");
            logger.LogError(ex,
                "Fail-open login audit write failed for {EventKey} — metric {Metric}",
                write.EventKey, AuditWriteMetrics.FailureCounterName);
        }
    }

    private async Task RecordFailedAttemptAsync(
        AuthLoginUser user,
        IReadOnlyDictionary<string, string> policies,
        ISecurityEngine securityEngine,
        CancellationToken cancellationToken)
    {
        var maxAttempts = securityEngine.GetInt(policies, SecurityPolicyKeys.LockoutMaxAttempts, 0);
        if (maxAttempts <= 0) return;

        var attempts = user.FailedLoginAttempts + 1;
        DateTime? lockoutEnd = null;
        if (attempts >= maxAttempts)
        {
            var minutes = securityEngine.GetInt(policies, SecurityPolicyKeys.LockoutMinutes, 15);
            lockoutEnd = DateTime.UtcNow.AddMinutes(Math.Max(1, minutes));
            attempts = 0;
        }

        await authRepository.RecordFailedLoginAttemptAsync(user.Id, attempts, lockoutEnd, cancellationToken);
    }
}
