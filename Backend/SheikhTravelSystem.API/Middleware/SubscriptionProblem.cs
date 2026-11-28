using System.Text.Json;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.API.Middleware;

/// <summary>
/// The answer to any request the subscription stops: HTTP 402 as <c>application/problem+json</c>.
/// Clients switch on <c>code</c>, never on the wording. <c>message</c> and <c>success</c> repeat
/// the title for callers that read the usual response envelope.
/// </summary>
public static class SubscriptionProblem
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Task WriteAsync(HttpContext context, SubscriptionBlockedException blocked)
        => WriteAsync(context, blocked.Code, blocked.Title, blocked.Status, blocked.SuspendsOn, blocked.Detail);

    public static async Task WriteAsync(
        HttpContext context, string code, string title, SubscriptionStatus status, DateOnly? suspendsOn, string? detail = null)
    {
        if (context.Response.HasStarted) return;

        context.Response.StatusCode = StatusCodes.Status402PaymentRequired;
        context.Response.ContentType = "application/problem+json";
        var body = new Dictionary<string, object?>
        {
            ["type"] = $"https://sheikhgo.com/errors/{code.ToLowerInvariant().Replace('_', '-')}",
            ["title"] = title,
            ["status"] = StatusCodes.Status402PaymentRequired,
            ["detail"] = detail,
            ["code"] = code,
            ["subscriptionStatus"] = status.ToString(),
            ["suspendsOn"] = suspendsOn?.ToString("yyyy-MM-dd"),
            ["success"] = false,
            ["message"] = detail ?? title
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, Json));
    }
}
