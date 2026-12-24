using System.Linq.Expressions;
using FluentValidation;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Application.Features.CargoTransport;

internal static class CargoTransportExtensions
{
    /// <summary>The branches or departments whose vehicles this user may see.</summary>
    public static Task<DataScopeResult> ForCargoAsync(
        this IDataScopeEngine engine, ICurrentUserService user, int tenantId, CancellationToken ct)
        => engine.ResolveAsync(user.UserId ?? throw new ForbiddenException(), tenantId, ct);

    /// <summary>
    /// Only a company without GPS &amp; Fleet keeps its vehicles in the cargo pages. With Fleet they are counted against the
    /// plan and have their own permissions, so they are added there.
    /// </summary>
    public static async Task RequireOwnVehicleListAsync(this IEntitlementService entitlements, int tenantId, CancellationToken ct)
    {
        if ((await entitlements.GetAsync(tenantId, ct)).IsLicensed(TenantModuleCatalog.FleetModuleCode))
            throw new ConflictException("Your company has GPS & Fleet. Add and change vehicles on its Vehicles page.", "vehicles_in_fleet");
    }

    public static IRuleBuilderOptions<T, string?> PhoneRule<T>(this IRuleBuilder<T, string?> rule)
        => rule.MaximumLength(30).Matches(@"^[0-9+()\-\s]*$").WithMessage("Enter the phone number with digits only.");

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
