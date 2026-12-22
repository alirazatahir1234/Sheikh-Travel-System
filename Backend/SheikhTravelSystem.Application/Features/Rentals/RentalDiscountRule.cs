using FluentValidation;
using FluentValidation.Results;

namespace SheikhTravelSystem.Application.Features.Rentals;

/// <summary>
/// A discount may waive the whole rental charge (total 0) but never exceed it. The charge comes from the
/// company's rate, so this rule cannot live in a validator; the handlers that price a booking (create and
/// quote) call it once the charge is known, and both answer with the same field message as any other
/// validation failure (HTTP 400). The total is never clamped to zero to hide an impossible discount.
/// </summary>
public static class RentalDiscountRule
{
    public const string Message = "Discount cannot be more than the rental charge.";

    public static void Ensure(decimal discount, decimal rentalCharge, string field)
    {
        if (discount > rentalCharge)
            throw new ValidationException([new ValidationFailure(field, Message) { AttemptedValue = discount }]);
    }
}
