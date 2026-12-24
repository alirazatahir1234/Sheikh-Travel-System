using System.Linq.Expressions;
using FluentValidation;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.CargoTransport;

internal static class CargoTransportExtensions
{
    /// <summary>The branches or departments whose vehicles this user may see.</summary>
    public static Task<DataScopeResult> ForCargoAsync(
        this IDataScopeEngine engine, ICurrentUserService user, int tenantId, CancellationToken ct)
        => engine.ResolveAsync(user.UserId ?? throw new ForbiddenException(), tenantId, ct);

    public static void CoordinatesRule<T>(
        this AbstractValidator<T> validator, Expression<Func<T, double?>> latitude, Expression<Func<T, double?>> longitude)
    {
        var (lat, lng) = (latitude.Compile(), longitude.Compile());
        validator.RuleFor(latitude).InclusiveBetween(-90, 90);
        validator.RuleFor(longitude).InclusiveBetween(-180, 180);
        validator.RuleFor(x => x).Must(x => lat(x).HasValue == lng(x).HasValue)
            .WithName("Location").WithMessage("Send both latitude and longitude, or neither.");
    }
}
