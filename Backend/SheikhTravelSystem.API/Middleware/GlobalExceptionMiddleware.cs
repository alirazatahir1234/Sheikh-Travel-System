using System.Net;
using System.Text.Json;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;

namespace SheikhTravelSystem.API.Middleware;

/// <summary>
/// Catches unhandled exceptions and returns consistent API error responses.
/// </summary>
public class GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
{
    /// <summary>
    /// Invokes the next middleware and centralizes exception handling.
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        // A subscription block is an expected answer, not a fault: 402 with a machine code.
        if (exception is SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionBlockedException blocked)
        {
            logger.LogInformation("Request blocked by subscription: {Code}", blocked.Code);
            await SubscriptionProblem.WriteAsync(context, blocked);
            return;
        }

        // Map domain/application exceptions to client-safe status codes/messages.
        var (statusCode, message) = exception switch
        {
            NotFoundException => (HttpStatusCode.NotFound, exception.Message),
            ConflictException => (HttpStatusCode.Conflict, exception.Message),
            ForbiddenException => (HttpStatusCode.Forbidden, exception.Message),
            // A rule of the subscription model said no: the message is safe to show.
            SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionRuleException
                => (HttpStatusCode.UnprocessableEntity, exception.Message),
            SheikhTravelSystem.Application.Features.Subscriptions.InvalidSubscriptionTransitionException
                => (HttpStatusCode.UnprocessableEntity, exception.Message),
            FluentValidation.ValidationException validationEx => (HttpStatusCode.BadRequest, FormatValidationMessage(validationEx)),
            UnauthorizedAccessException => (HttpStatusCode.Unauthorized, "Unauthorized"),
            Microsoft.Data.SqlClient.SqlException sqlEx when IsSqlConnectivityFailure(sqlEx)
                => (HttpStatusCode.ServiceUnavailable,
                    "Database is unreachable. Check SQL Server connectivity (host/firewall/VPN) and restart the API."),
            _ => (HttpStatusCode.InternalServerError, "An unexpected error occurred.")
        };

        // A 422 is a business rule saying no (e.g. below a plan's minimum), not a fault.
        if (statusCode == HttpStatusCode.UnprocessableEntity)
            logger.LogWarning("Request refused by a rule: {Message}", exception.Message);
        else
            logger.LogError(exception, "Unhandled exception: {Message}", exception.Message);

        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/json";

        var conflictCode = (exception as ConflictException)?.Code;
        var response = ApiResponse<object>.FailResponse(message, code: conflictCode);
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        await context.Response.WriteAsync(json);
    }

    private static string FormatValidationMessage(FluentValidation.ValidationException validationEx)
    {
        var fromFailures = string.Join("; ",
            validationEx.Errors.Select(e => e.ErrorMessage).Where(m => !string.IsNullOrWhiteSpace(m)));
        return !string.IsNullOrWhiteSpace(fromFailures) ? fromFailures : validationEx.Message;
    }

    private static bool IsSqlConnectivityFailure(Microsoft.Data.SqlClient.SqlException ex)
    {
        // -2 timeout, 53 network, 40 network, 35 internal SNI (common when host is down)
        return ex.Number is -2 or 53 or 40 or 35
               || ex.Message.Contains("network-related", StringComparison.OrdinalIgnoreCase)
               || ex.Message.Contains("pre-login handshake", StringComparison.OrdinalIgnoreCase)
               || ex.Message.Contains("server was not found", StringComparison.OrdinalIgnoreCase);
    }
}
