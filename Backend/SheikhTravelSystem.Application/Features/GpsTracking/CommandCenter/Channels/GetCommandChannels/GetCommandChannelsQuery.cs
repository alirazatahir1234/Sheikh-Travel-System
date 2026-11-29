using MediatR;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Channels.GetCommandChannels;

/// <summary>"GPRS online · SMS not connected" in the Command Center header.</summary>
public sealed record GetCommandChannelsQuery : IRequest<ApiResponse<CommandChannelsDto>>;

public sealed class GetCommandChannelsQueryHandler(IGpsCommandChannels channels)
    : IRequestHandler<GetCommandChannelsQuery, ApiResponse<CommandChannelsDto>>
{
    public Task<ApiResponse<CommandChannelsDto>> Handle(GetCommandChannelsQuery request, CancellationToken cancellationToken)
        => Task.FromResult(ApiResponse<CommandChannelsDto>.SuccessResponse(new CommandChannelsDto(true, channels.SmsConfigured)));
}
