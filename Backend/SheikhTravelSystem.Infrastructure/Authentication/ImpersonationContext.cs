using Microsoft.AspNetCore.Http;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Authentication;

public sealed class ImpersonationContext(IHttpContextAccessor httpContextAccessor) : IImpersonationContext
{
    public Guid? SessionId =>
        Guid.TryParse(Claim(Impersonation.SessionClaim), out var id) ? id : null;

    public int? ActorUserId =>
        int.TryParse(Claim(Impersonation.ActorClaim), out var id) ? id : null;

    private string? Claim(string type) => httpContextAccessor.HttpContext?.User.FindFirst(type)?.Value;
}
