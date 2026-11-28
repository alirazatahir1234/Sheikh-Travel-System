using System.Globalization;

namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>The one invoice number scheme: <c>INV-2026-000141</c>. Credit notes use <c>CN-</c>.</summary>
public static class SubscriptionInvoiceNumber
{
    public static string Format(int year, int sequence)
        => string.Create(CultureInfo.InvariantCulture, $"INV-{year:D4}-{sequence:D6}");

    public static string FormatCreditNote(int year, int sequence)
        => string.Create(CultureInfo.InvariantCulture, $"CN-{year:D4}-{sequence:D6}");
}
