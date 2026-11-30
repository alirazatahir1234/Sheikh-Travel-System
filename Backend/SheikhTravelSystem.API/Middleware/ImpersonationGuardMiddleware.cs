using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.API.Middleware;

/// <summary>
/// "Act as" requests: records each one, then lets only reads and "stop" through. A request that
/// cannot be recorded does not run.
/// </summary>
public sealed class ImpersonationGuardMiddleware(RequestDelegate next, ILogger<ImpersonationGuardMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IImpersonationRepository repository)
    {
        var sessionClaim = context.User.FindFirst(Impersonation.SessionClaim)?.Value;
        if (sessionClaim is null)
        {
            await next(context);
            return;
        }

        if (!Guid.TryParse(sessionClaim, out var sessionId)
            || !int.TryParse(context.User.FindFirst("tenant_id")?.Value, out var tenantId))
        {
            await Refuse(context, StatusCodes.Status403Forbidden, Impersonation.ReadOnlyMessage);
            return;
        }

        var method = context.Request.Method;
        var path = context.Request.Path.Value ?? "";
        try
        {
            // Path only: query strings can carry names or phone numbers.
            await repository.LogRequestAsync(sessionId, tenantId, method, path, context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not record a support-session request; refusing it");
            await Refuse(context, StatusCodes.Status503ServiceUnavailable, "The support session cannot be recorded right now.");
            return;
        }

        int? headerTenantId =
            int.TryParse(context.Request.Headers[TenantResolutionMiddleware.TenantIdHeader].FirstOrDefault(), out var fromHeader)
                ? fromHeader
                : null;

        if (Impersonation.Refuse(method, path, tenantId, headerTenantId) is { } why)
        {
            await Refuse(context, StatusCodes.Status403Forbidden, why);
            return;
        }

        await next(context);
    }

    private static Task Refuse(HttpContext context, int status, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { success = false, message, code = Impersonation.ReadOnlyCode });
    }
}
