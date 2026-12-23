using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Users.Commands;

/// <summary>
/// Resets a user's password either to a caller-supplied password or to a generated temporary password.
/// </summary>
public record ResetUserPasswordCommand(int Id, string? NewPassword = null)
    : IRequest<ApiResponse<ResetUserPasswordResponse>>, IAuditableCommand
{
    public string AuditAction => "ResetPassword";
    public string AuditEntityName => "User";
    public int? AuditEntityId => Id;
}

/// <summary>
/// Response payload for password reset operation.
/// </summary>
public record ResetUserPasswordResponse(string TemporaryPassword, bool Generated = true);

/// <summary>
/// Validates reset password request.
/// </summary>
public class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        When(x => x.NewPassword is not null, () =>
        {
            RuleFor(x => x.NewPassword!)
                .Must(p => !string.IsNullOrWhiteSpace(p))
                .WithMessage("Password cannot be blank.")
                .MinimumLength(6)
                .WithMessage("Password must be at least 6 characters.")
                .MaximumLength(128)
                .WithMessage("Password must be at most 128 characters.");
        });
    }
}

/// <summary>
/// Handles password reset operations for users.
/// </summary>
public class ResetUserPasswordCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IPlatformScope platformScope,
    IAuthSessionService? authSessions = null) : IRequestHandler<ResetUserPasswordCommand, ApiResponse<ResetUserPasswordResponse>>
{
    public async Task<ApiResponse<ResetUserPasswordResponse>> Handle(ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        var tenantId = await userRepository.GetTenantIdAsync(request.Id, cancellationToken);
        if (!tenantId.HasValue)
            throw new NotFoundException("User", request.Id);

        platformScope.EnsureTenantAccess(tenantId.Value);

        var isCustom = !string.IsNullOrEmpty(request.NewPassword);
        var effectivePassword = isCustom ? request.NewPassword! : TemporaryPasswordGenerator.Generate();
        var passwordHash = passwordHasher.Hash(effectivePassword);

        await userRepository.AdminResetPasswordAsync(request.Id, tenantId.Value, passwordHash, cancellationToken);
        if (authSessions is not null)
        {
            await authSessions.RevokeAllForUserAsync(request.Id, AuthSessionLimits.RevokeReasonPasswordReset, cancellationToken);
        }

        var response = new ResetUserPasswordResponse(effectivePassword, Generated: !isCustom);
        return ApiResponse<ResetUserPasswordResponse>.SuccessResponse(response, "Password reset successfully.");
    }
}
