using MediatR;
using Microsoft.Extensions.Configuration;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.Auth.Commands;

/// <summary>
/// Rotates refresh tokens and returns a new access token pair for the same auth session.
/// </summary>
public class RefreshTokenCommandHandler(
    IAuthRepository authRepository,
    IAuthSessionService authSessions,
    IJwtTokenService jwtTokenService,
    IUserAccessService userAccessService,
    IPlatformRepository platformRepository,
    SheikhTravelSystem.Application.Features.Subscriptions.IEntitlementService entitlements,
    IConfiguration configuration) : IRequestHandler<RefreshTokenCommand, ApiResponse<LoginResponse>>
{
    public async Task<ApiResponse<LoginResponse>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var session = await authSessions.FindActiveByRefreshTokenAsync(request.RefreshToken, cancellationToken);
        Domain.Entities.User? user = null;
        Guid? sessionId = null;

        if (session is not null)
        {
            sessionId = session.Id;
            user = await authRepository.GetActiveUserByIdAsync(session.UserId, cancellationToken);
        }
        else
        {
            // Legacy path: refresh token only on Users (pre-AuthSessions).
            user = await authRepository.FindUserByValidRefreshTokenAsync(request.RefreshToken, cancellationToken);
        }

        if (user is null)
            return ApiResponse<LoginResponse>.FailResponse("Session is no longer valid. Please log in again.");

        int? driverId = null;
        if (user.Role == UserRole.Driver)
        {
            driverId = await authRepository.GetDriverIdByUserIdAsync(user.Id, cancellationToken);
        }

        var access = await userAccessService.ResolveAsync(user.Id, user.TenantId, cancellationToken);
        // The subscription decides who may sign in. Platform staff (a platform-scope permission
        // on a platform-tenant account) are never blocked by a company's status.
        var blocked = await SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionLoginGate.CheckAsync(
            platformRepository, entitlements, user.TenantId, access.Permissions, cancellationToken);
        if (blocked is { } gate)
            return ApiResponse<LoginResponse>.FailResponse(gate.Message, code: gate.Code);

        var newRefreshToken = jwtTokenService.GenerateRefreshToken();
        // A phone keeps its long, sliding window (it used to drop to the 7-day web value on the
        // first refresh). Sessions created before this change were all stored as "web", so the
        // app's X-Client-Kind header also counts: either one saying phone is enough.
        var kind = AuthSessionLimits.IsMobileKind(request.ClientKind)
            ? request.ClientKind
            : session?.ClientKind ?? request.ClientKind;
        var expiryDays = AuthSessionLimits.RefreshDaysFor(
            kind,
            configuration["JwtSettings:RefreshTokenExpiryDays"],
            configuration["JwtSettings:MobileRefreshTokenExpiryDays"]);
        var refreshExpiry = DateTime.UtcNow.AddDays(expiryDays);

        if (sessionId is Guid sid)
        {
            await authSessions.RotateRefreshTokenAsync(sid, user.Id, newRefreshToken, refreshExpiry, cancellationToken);
        }
        else
        {
            // Promote legacy token into AuthSessions (counts toward tenant concurrency).
            var created = await authSessions.CreateSessionAsync(
                user.TenantId,
                user.Id,
                newRefreshToken,
                refreshExpiry,
                kind ?? AuthSessionLimits.ClientKindWeb,
                cancellationToken);
            if (created.LimitReached)
            {
                return ApiResponse<LoginResponse>.FailResponse(
                    AuthSessionLimits.LimitReachedMessage,
                    code: AuthSessionLimits.LimitReachedCode);
            }

            sessionId = created.SessionId;
        }

        var accessToken = jwtTokenService.GenerateAccessToken(user, driverId, access, sessionId);

        var orderedRoles = RoleCodePriority.OrderByPrivilege(access.RoleCodes);
        var primaryRole = RoleCodePriority.SelectPrimary(orderedRoles) ?? user.Role.ToString();
        var response = new LoginResponse(
            accessToken,
            newRefreshToken,
            user.FullName,
            primaryRole,
            user.Email,
            user.Phone,
            user.TenantId,
            user.Id,
            orderedRoles,
            access.Permissions);
        return ApiResponse<LoginResponse>.SuccessResponse(response, "Token refreshed successfully.");
    }
}
