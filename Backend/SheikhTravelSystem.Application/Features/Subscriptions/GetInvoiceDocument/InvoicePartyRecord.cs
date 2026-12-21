namespace SheikhTravelSystem.Application.Features.Subscriptions.GetInvoiceDocument;

/// <summary>
/// The billing party for an invoice: the company's details from TenantBilling.
/// A class (not a tuple) so Dapper 2.0.35 can populate it reliably.
/// </summary>
public sealed class InvoicePartyRecord
{
    public string? LegalName { get; set; }
    public string? CompanyTRN { get; set; }
    public string? BillingAddress { get; set; }
    public string? BillingContactName { get; set; }
}
