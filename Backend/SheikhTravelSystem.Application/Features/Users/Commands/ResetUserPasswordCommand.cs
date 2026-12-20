using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Users.Commands;

/// <summary>
/// Resets a user's password and returns a temporary password.
/// </summary>
public record ResetUserPasswordCommand(int Id) : IRequest<ApiResponse<ResetUserPasswordResponse>>, IAuditableCommand
{
    public string AuditAction => "ResetPassword";
    public string AuditEntityName => "User";
    public int? AuditEntityId => Id;
}

/// <summary>
/// Response payload for password reset operation.
/// </summary>
public record ResetUserPasswordResponse(string TemporaryPassword);

/// <summary>
/// Validates reset password request.
/// </summary>
public class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}

/// <summary>
/// Handles password reset operations for users.
/// </summary>
public class ResetUserPasswordCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IAuthSessionService authSessions,
    IPlatformScope platformScope) : IRequestHandler<ResetUserPasswordCommand, ApiResponse<ResetUserPasswordResponse>>
{
    public async Task<ApiResponse<ResetUserPasswordResponse>> Handle(ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        var tenantId = await userRepository.GetTenantIdAsync(request.Id, cancellationToken);
        if (!tenantId.HasValue)
            throw new NotFoundException("User", request.Id);

        platformScope.EnsureTenantAccess(tenantId.Value);

        var temporaryPassword = TemporaryPasswordGenerator.Generate();
        var passwordHash = passwordHasher.Hash(temporaryPassword);

        await userRepository.AdminResetPasswordAsync(request.Id, tenantId.Value, passwordHash, cancellationToken);
        await userRepository.SetMustChangePasswordAsync(request.Id, tenantId.Value, true, cancellationToken);
        await authSessions.RevokeAllForUserAsync(request.Id, AuthSessionLimits.RevokeReasonPasswordReset, cancellationToken);

        var response = new ResetUserPasswordResponse(temporaryPassword);
        return ApiResponse<ResetUserPasswordResponse>.SuccessResponse(response, "Password reset successfully.");
    }
}
