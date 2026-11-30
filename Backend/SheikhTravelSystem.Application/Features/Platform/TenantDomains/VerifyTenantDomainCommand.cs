using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record VerifyTenantDomainCommand(int TenantId, int DomainId) : IRequest<ApiResponse<TenantDomainDto>>;

/// <summary>Checks the TXT record now. Rate-limited per domain; the outcome is stored either way.</summary>
public class VerifyTenantDomainCommandHandler(
    ITenantDomainRepository domains,
    IDnsTxtResolver dns,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IAuditEngine auditEngine,
    ILogger<VerifyTenantDomainCommandHandler> logger)
    : IRequestHandler<VerifyTenantDomainCommand, ApiResponse<TenantDomainDto>>
{
    public async Task<ApiResponse<TenantDomainDto>> Handle(VerifyTenantDomainCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var domain = await domains.GetAsync(request.TenantId, request.DomainId, cancellationToken)
            ?? throw new NotFoundException("TenantDomain", request.DomainId);

        if (domain.LastCheckedAtUtc is { } last && DateTime.UtcNow - last < TenantDomainRules.MinRecheckInterval)
            return ApiResponse<TenantDomainDto>.FailResponse("Checked a moment ago. DNS changes take a few minutes — try again shortly.");

        var expected = TenantDomainRules.RecordValue(domain.VerificationToken);
        var recordName = TenantDomainRules.RecordName(domain.Hostname);
        bool verified;
        string? error = null;
        try
        {
            var records = await dns.GetTxtRecordsAsync(recordName, cancellationToken);
            verified = records.Any(r => string.Equals(r.Trim(), expected, StringComparison.Ordinal));
            if (!verified)
                error = records.Count == 0
                    ? $"No TXT record found at {recordName}."
                    : $"TXT record at {recordName} does not match the expected value.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "DNS lookup failed for {RecordName}", recordName);
            verified = false;
            error = "DNS lookup failed. Try again in a minute.";
        }

        await domains.RecordCheckAsync(request.TenantId, domain.Id, verified, error, cancellationToken);

        if (verified && domain.Status != TenantDomainRules.StatusVerified)
        {
            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: AuditEventKeys.DomainVerify,
                EntityType: "TenantDomain",
                EntityId: domain.Id,
                Action: "Verify",
                Success: true,
                Message: $"Custom domain {domain.Hostname} verified",
                TenantId: request.TenantId,
                TargetTenantId: request.TenantId,
                UserId: currentUser.UserId), cancellationToken);
        }

        var updated = await domains.GetAsync(request.TenantId, domain.Id, cancellationToken);
        var dto = TenantDomainRules.ToDto(updated!);
        return verified
            ? ApiResponse<TenantDomainDto>.SuccessResponse(dto, "Domain verified.")
            : ApiResponse<TenantDomainDto>.SuccessResponse(dto, error ?? "Not verified yet.");
    }
}
