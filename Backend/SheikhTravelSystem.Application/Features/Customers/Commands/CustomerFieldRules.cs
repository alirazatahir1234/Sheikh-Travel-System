using System.Linq.Expressions;
using FluentValidation;

namespace SheikhTravelSystem.Application.Features.Customers.Commands;

/// <summary>
/// Field rules shared by the create and update customer validators.
/// <para>
/// Every length is the size of the matching <c>Customers</c> column, so an over-long value is
/// refused with a message instead of failing in SQL Server. The one exception is the full name:
/// the column is NVARCHAR(200) but every writer of this table (this API, Travel Nexus, the
/// customer portal, WhatsApp) keeps it to 100, and a longer name saved here could not be
/// edited there.
/// </para>
/// </summary>
internal static class CustomerFieldRules
{
    public const int FullNameMaxLength = 100;
    public const int FatherOrHusbandNameMaxLength = 200;
    public const int PhoneMaxLength = 20;
    public const int EmailMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int GenderMaxLength = 20;
    public const int NationalityMaxLength = 120;

    public const int PhoneMinDigits = 7;
    public const int PhoneMaxDigits = 15;

    public const string PhoneMessage =
        "Enter a valid phone number: 7 to 15 digits, with an optional leading +, spaces, dashes or brackets.";

    public static void Apply<T>(
        AbstractValidator<T> v,
        Expression<Func<T, string>> fullName,
        Expression<Func<T, string>> phone,
        Expression<Func<T, string?>> email,
        Expression<Func<T, string?>> address,
        Expression<Func<T, string?>> cnic,
        Expression<Func<T, string?>> fatherOrHusbandName,
        Expression<Func<T, string?>> gender,
        Expression<Func<T, string?>> nationality)
    {
        v.RuleFor(fullName).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(FullNameMaxLength)
            .Must(IsPlainText).WithMessage(PlainTextMessage("Full name"));

        v.RuleFor(phone).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(PhoneMaxLength)
            .Must(IsPhone).WithMessage(PhoneMessage);

        v.RuleFor(email).MaximumLength(EmailMaxLength);

        v.RuleFor(address).MaximumLength(AddressMaxLength)
            .Must(IsAddressText).WithMessage("Address cannot contain control characters.");

        v.RuleFor(cnic).Must(CustomerIdentityNumber.IsValid).WithMessage(CustomerIdentityNumber.InvalidMessage);

        v.RuleFor(fatherOrHusbandName).MaximumLength(FatherOrHusbandNameMaxLength)
            .Must(IsPlainText).WithMessage(PlainTextMessage("Father / husband name"));

        v.RuleFor(gender).MaximumLength(GenderMaxLength);

        v.RuleFor(nationality).MaximumLength(NationalityMaxLength)
            .Must(IsPlainText).WithMessage(PlainTextMessage("Nationality"));
    }

    /// <summary>
    /// Digits with an optional leading +, spaces, dashes and brackets; 7 to 15 digits (E.164).
    /// Same characters as the Travel Nexus customer rule, which edits the same row.
    /// </summary>
    public static bool IsPhone(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        var digits = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c is >= '0' and <= '9') digits++;
            else if (c == '+' && i == 0) continue;
            else if (c is not (' ' or '-' or '(' or ')')) return false;
        }

        return digits is >= PhoneMinDigits and <= PhoneMaxDigits;
    }

    /// <summary>
    /// A name or nationality: no angle brackets and no control characters (tab, line break).
    /// Output encoding is what stops script injection; this only keeps markup out of a field
    /// that has no reason to hold it.
    /// </summary>
    public static bool IsPlainText(string? value) =>
        string.IsNullOrEmpty(value) || !value.Any(c => c is '<' or '>' || char.IsControl(c));

    /// <summary>An address may run over several lines; other control characters are refused.</summary>
    public static bool IsAddressText(string? value) =>
        string.IsNullOrEmpty(value) || !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));

    private static string PlainTextMessage(string field) =>
        $"{field} cannot contain < or > or control characters.";
}
