namespace SheikhTravelSystem.Application.Common.Exceptions;

public class NotFoundException(string name, object key)
    : Exception($"{name} with key '{key}' was not found.");

public class ConflictException(string message, string? code = null)
    : Exception(message)
{
    /// <summary>Machine-readable code (e.g. tenant_slug_taken, admin_email_taken).</summary>
    public string? Code { get; } = code;
}

public class ForbiddenException(string message = "You do not have permission to perform this action.")
    : Exception(message);
