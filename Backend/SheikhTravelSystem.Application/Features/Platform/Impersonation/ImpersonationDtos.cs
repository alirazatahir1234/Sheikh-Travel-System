namespace SheikhTravelSystem.Application.Features.Platform;

public sealed record ImpersonationUserDto(int UserId, string FullName, string Email, string Role);

public sealed record ImpersonationProfileDto(
    int UserId,
    int TenantId,
    string FullName,
    string Email,
    string Role,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public sealed record ImpersonationStartedDto(
    string Token,
    DateTime ExpiresAtUtc,
    string TenantName,
    ImpersonationProfileDto User);
