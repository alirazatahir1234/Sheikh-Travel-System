using System.Text;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.CustomerPortal.Queries;

namespace SheikhTravelSystem.Tests.CustomerPortal;

/// <summary>
/// QA R4-SEC-01: the portal invoice is the one place where the customer's name is written into
/// an HTML page by the server. It was appended as-is, so a name holding markup became markup
/// in the invoice the customer downloads and opens.
/// </summary>
public class PortalInvoiceHtmlEncodingTests
{
    private const int TenantId = 3;
    private const int BookingId = 77;
    private const string Phone = "03001234567";

    private static async Task<string> InvoiceHtmlAsync(PortalInvoiceRow row)
    {
        var repo = new Mock<ICustomerPortalRepository>();
        repo.Setup(r => r.CustomerOwnsBookingAsync(TenantId, BookingId, Phone, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        repo.Setup(r => r.GetInvoiceRowAsync(TenantId, BookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(row);

        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(TenantId);

        var result = await new GetPortalBookingInvoiceQueryHandler(repo.Object, tenant.Object)
            .Handle(new GetPortalBookingInvoiceQuery(BookingId, Phone), CancellationToken.None);

        result.Success.Should().BeTrue();
        return Encoding.UTF8.GetString(result.Data!);
    }

    [Fact]
    public async Task Customer_name_phone_route_and_booking_number_are_encoded()
    {
        var html = await InvoiceHtmlAsync(new PortalInvoiceRow
        {
            BookingNumber = "BK-1<svg onload=alert(4)>",
            RouteLabel = "Lahore <b>to</b> Islamabad",
            CustomerName = "<script>alert(1)</script>",
            CustomerPhone = "0300\"><img src=x onerror=alert(2)>",
            PickupTime = new DateTime(2026, 12, 22, 9, 0, 0),
            TotalAmount = 5000m,
            PaidAmount = 2000m
        });

        html.Should().NotContain("<script>");
        html.Should().NotContain("<img");
        html.Should().NotContain("<svg");
        html.Should().NotContain("<b>to</b>");

        html.Should().Contain("&lt;script&gt;alert(1)&lt;/script&gt;");
        html.Should().Contain("0300&quot;&gt;&lt;img src=x onerror=alert(2)&gt;");
        html.Should().Contain("Lahore &lt;b&gt;to&lt;/b&gt; Islamabad");
        html.Should().Contain("<title>Invoice BK-1&lt;svg onload=alert(4)&gt;</title>");
    }

    [Fact]
    public async Task An_ordinary_invoice_reads_the_same_as_before()
    {
        var html = await InvoiceHtmlAsync(new PortalInvoiceRow
        {
            BookingNumber = "BK-000123",
            RouteLabel = "Lahore - Islamabad",
            CustomerName = "Ahmed Khan",
            CustomerPhone = Phone,
            PickupTime = new DateTime(2026, 12, 22, 9, 0, 0),
            TotalAmount = 5000m,
            PaidAmount = 2000m
        });

        html.Should().Contain("<tr><th>Customer</th><td>Ahmed Khan (03001234567)</td></tr>");
        html.Should().Contain("<tr><th>Route</th><td>Lahore - Islamabad</td></tr>");
        html.Should().Contain("Invoice for booking <strong>BK-000123</strong>");
    }
}
