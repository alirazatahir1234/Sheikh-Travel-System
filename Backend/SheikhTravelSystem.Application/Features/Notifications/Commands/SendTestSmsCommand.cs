using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.Notifications.Commands;

/// <summary>
/// Sends one test SMS to the caller's own profile number, so they can see alert SMS working
/// without waiting for a vehicle event. Tenant and user come from the JWT in the controller.
/// </summary>
public record SendTestSmsCommand(int TenantId, int UserId) : IRequest<ApiResponse<SmsTestResultDto>>;

public class SendTestSmsCommandValidator : AbstractValidator<SendTestSmsCommand>
{
    public SendTestSmsCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.UserId).GreaterThan(0);
    }
}

public class SendTestSmsCommandHandler(ISmsAlertService smsAlerts)
    : IRequestHandler<SendTestSmsCommand, ApiResponse<SmsTestResultDto>>
{
    public async Task<ApiResponse<SmsTestResultDto>> Handle(
        SendTestSmsCommand request, CancellationToken cancellationToken)
    {
        var result = await smsAlerts.SendTestAsync(request.TenantId, request.UserId, cancellationToken);
        return ApiResponse<SmsTestResultDto>.SuccessResponse(result, result.Message);
    }
}
