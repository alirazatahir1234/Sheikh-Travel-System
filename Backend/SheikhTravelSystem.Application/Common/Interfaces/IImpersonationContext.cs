namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>Set when the current request carries an "Act as" token.</summary>
public interface IImpersonationContext
{
    Guid? SessionId { get; }
    int? ActorUserId { get; }
}
