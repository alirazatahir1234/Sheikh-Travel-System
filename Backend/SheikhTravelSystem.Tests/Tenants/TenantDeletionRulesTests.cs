using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Tests.Tenants;

public class TenantDeletionRulesTests
{
    [Theory]
    [InlineData("Active", true)]
    [InlineData("PastDue", true)]
    [InlineData("Restricted", true)]
    [InlineData("Cancelled", true)]
    [InlineData("Suspended", true)]
    [InlineData("Expired", false)]
    [InlineData("Trial", false)]
    public void IsProtectedStatus_covers_MRR_plus_Suspended(string raw, bool expected)
    {
        var status = Enum.Parse<SubscriptionStatus>(raw, true);
        TenantDeletionRules.IsProtectedStatus(status).Should().Be(expected);
    }

    [Fact]
    public void Platform_company_always_protected()
    {
        var facts = new TenantDeletionProtectionFacts();
        TenantDeletionRules.WhyProtected(PlatformTenant.Id, facts).Should().NotBeNull();
    }

    [Fact]
    public void Paid_active_subscription_blocks_delete()
    {
        var facts = new TenantDeletionProtectionFacts
        {
            SubscriptionStatus = "Active",
            SubscriptionAmount = 500m,
            UnpaidInvoiceCount = 0,
            UnpaidBalance = 0,
        };
        TenantDeletionRules.WhyProtected(99, facts).Should().Contain("subscription");
    }

    [Fact]
    public void Unpaid_invoices_block_delete()
    {
        var facts = new TenantDeletionProtectionFacts
        {
            SubscriptionStatus = "Expired",
            SubscriptionAmount = 0,
            UnpaidInvoiceCount = 2,
            UnpaidBalance = 1200m,
            CurrencyCode = "PKR",
        };
        var reason = TenantDeletionRules.WhyProtected(99, facts);
        reason.Should().Contain("unpaid").And.Contain("1,200");
    }

    [Fact]
    public void Expired_no_debt_is_allowed()
    {
        var facts = new TenantDeletionProtectionFacts
        {
            SubscriptionStatus = "Expired",
            SubscriptionAmount = 0,
            UnpaidInvoiceCount = 0,
            UnpaidBalance = 0,
        };
        TenantDeletionRules.WhyProtected(99, facts).Should().BeNull();
    }

    [Fact]
    public void Null_subscription_is_allowed()
    {
        var facts = new TenantDeletionProtectionFacts();
        TenantDeletionRules.WhyProtected(99, facts).Should().BeNull();
    }

    [Theory]
    [InlineData("Fleet Co", "fleet co", true)]
    [InlineData("Fleet Co", " Fleet Co ", true)]
    [InlineData("Fleet Co", "fleet", false)]
    [InlineData("Fleet Co", "", false)]
    public void NameMatches_ignores_case_and_whitespace(string actual, string typed, bool expected)
    {
        TenantDeletionRules.NameMatches(typed, actual).Should().Be(expected);
    }
}
