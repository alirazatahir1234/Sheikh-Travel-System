using MediatR;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using Rules = SheikhTravelSystem.Application.Common.Impersonation;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>
/// Second lock behind the API guard: while acting, no command runs, even one reached through a GET.
/// </summary>
public sealed class ImpersonationReadOnlyBehavior<TRequest, TResponse>(IImpersonationContext impersonation)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private static readonly bool IsWrite =
        typeof(TRequest).Name.EndsWith("Command", StringComparison.Ordinal)
        && typeof(TRequest) != typeof(StopImpersonationCommand);

    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (IsWrite && impersonation.SessionId is not null)
            throw new ForbiddenException(Rules.ReadOnlyMessage);

        return await next();
    }
}
