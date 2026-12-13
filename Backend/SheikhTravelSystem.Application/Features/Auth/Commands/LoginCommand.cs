using MediatR;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Application.Features.Auth.Commands;

/// <param name="ClientKind">Normalised <c>X-Client-Kind</c> header (mobile) or null for web.</param>
public record LoginCommand(string Email, string Password, string? ClientIp = null, string? ClientKind = null)
    : IRequest<ApiResponse<LoginResponse>>;

public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    string FullName,
    string Role,
    string? Email = null,
    string? PhoneNumber = null,
    int? TenantId = null,
    int? UserId = null,
    IReadOnlyList<string>? Roles = null,
    IReadOnlyList<string>? Permissions = null);
