using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Domain.Entities;
using SheikhTravelSystem.Domain.Enums;
using Rules = SheikhTravelSystem.Application.Common.Impersonation;

namespace SheikhTravelSystem.Application.Features.Platform;

public record StartImpersonationCommand(int TenantId, int UserId, string Reason)
    : IRequest<ApiResponse<ImpersonationStartedDto>>;

public class StartImpersonationCommandValidator : AbstractValidator<StartImpersonationCommand>
{
    public StartImpersonationCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.UserId).GreaterThan(0);
        RuleFor(x => x.Reason)
            .Must(r => (r?.Trim().Length ?? 0) >= Rules.MinReasonLength)
            .WithMessage($"Say why you need to view this account (at least {Rules.MinReasonLength} characters).")
            .Must(r => (r?.Trim().Length ?? 0) <= Rules.MaxReasonLength)
            .WithMessage($"Keep the reason under {Rules.MaxReasonLength} characters.");
    }
}

public class StartImpersonationCommandHandler(
    IImpersonationRepository repository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IUserAccessService userAccess,
    IJwtTokenService tokens)
    : IRequestHandler<StartImpersonationCommand, ApiResponse<ImpersonationStartedDto>>
{
    public async Task<ApiResponse<ImpersonationStartedDto>> Handle(
        StartImpersonationCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var actorUserId = currentUser.UserId ?? throw new ForbiddenException();

        if (request.TenantId == PlatformTenant.Id)
            throw new ForbiddenException("SheikhGo's own accounts cannot be viewed this way.");
        if (request.UserId == actorUserId)
            throw new ForbiddenException("You cannot act as yourself.");

        var target = await repository.GetCandidateAsync(request.TenantId, request.UserId, actorUserId, cancellationToken)
                     ?? throw new NotFoundException("User", request.UserId);

        var access = await userAccess.ResolveAsync(target.UserId, target.TenantId, cancellationToken);
        if (Rules.IsPlatformStaff(access.Permissions))
            throw new ForbiddenException("Platform staff accounts cannot be viewed this way.");

        var permissions = Rules.ReadOnlyPermissions(access.Permissions);
        var sessionId = Guid.NewGuid();
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(Rules.Minutes);

        // The session and its audit row exist before any token does.
        await repository.StartAsync(
            new ImpersonationStart(sessionId, actorUserId, target.TenantId, target.UserId, request.Reason.Trim(), expiresAtUtc),
            cancellationToken);

        var user = new User
        {
            Id = target.UserId,
            TenantId = target.TenantId,
            FullName = target.FullName,
            Email = target.Email,
            Role = (UserRole)target.Role
        };
        var readOnly = new UserAccessContext(target.UserId, target.TenantId, access.RoleCodes, permissions);
        var token = tokens.GenerateImpersonationToken(user, readOnly, sessionId, actorUserId, expiresAtUtc);

        var roles = RoleCodePriority.OrderByPrivilege(access.RoleCodes).ToList();
        var primary = RoleCodePriority.SelectPrimary(roles) ?? user.Role.ToString();

        return ApiResponse<ImpersonationStartedDto>.SuccessResponse(
            new ImpersonationStartedDto(
                token,
                expiresAtUtc,
                target.TenantName,
                new ImpersonationProfileDto(
                    user.Id, user.TenantId, user.FullName, user.Email, primary, roles, permissions)),
            "Read-only support session started.");
    }
}
