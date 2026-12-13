using MediatR;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Application.Features.Auth.Commands;

/// <param name="ClientKind">Normalised <c>X-Client-Kind</c> header (mobile / driver) or null for web.</param>
public record RefreshTokenCommand(string RefreshToken, string? ClientKind = null)
    : IRequest<ApiResponse<LoginResponse>>;
