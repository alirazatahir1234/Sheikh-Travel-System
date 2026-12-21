using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions.LiveSql;

/// <summary>
/// SG-47 on a real SQL Server: the yearly price columns, a flat PKR 17,000-a-year plan from draft to
/// the company's invoice and payment, the collected totals, and restoring an archived plan.
/// The plan and its price are test data made by the test itself. Skipped without
/// SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class SubscriptionAnnualPriceLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly SubscriptionActor Admin = new(SubscriptionActor.TypePlatform, 9001, "Platform Admin", "127.0.0.1");
    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    private IServiceScope Scope() => fixture.Provider.CreateScope();
    private static ISubscriptionRepository Repo(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();

    private static PlanVersionDraft FlatYearly(decimal? yearly) => new(
        SubscriptionPlanVersionSeed.PricingFlat, "PKR", 1_500m, 0m, 15m, true, false, true, 1, 0m,
        0, 7, 14, 7, 7, 30, 90, [-7, -3, 0], "Standard", true, false, "Annual test plan",
        ["DASHBOARD", "GPS", "FLEET"], [], [])
    { PriceYearly = yearly };

    [TravelLiveSqlFact]
    public async Task The_migration_adds_two_empty_columns_and_running_it_again_changes_nothing()
    {
        await SubscriptionAnnualPriceMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        await SubscriptionAnnualPriceMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);

        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM sys.columns
            WHERE is_nullable = 1 AND precision = 18 AND scale = 2
              AND ((object_id = OBJECT_ID('dbo.SubscriptionPlanVersions') AND name = N'PriceYearly')
                OR (object_id = OBJECT_ID('dbo.TenantSubscriptions') AND name = N'UnitPriceYearly'));
            """)).Should().Be(2);
    }

    [TravelLiveSqlFact]
    public async Task A_flat_17000_a_year_plan_is_invoiced_17000_once_and_the_payment_shows_as_collected()
    {
        using var scope = Scope();
        var repo = Repo(scope);
        var code = $"A{Guid.NewGuid():N}"[..12].ToUpperInvariant();

        // The plan: saved, read back, published.
        var versionId = await repo.CreatePlanAsync(code, "Annual test", null, FlatYearly(17_000m), Admin);
        await repo.PublishVersionAsync(versionId, Admin);
        var listed = (await repo.GetPlanVersionsAsync()).Single(v => v.Id == versionId);
        listed.PriceYearly.Should().Be(17_000m);
        listed.YearlyUnitPrice.Should().Be(17_000m);
        var info = (await repo.GetPlanVersionAsync(versionId))!;
        info.PriceYearly.Should().Be(17_000m);

        // A company moved onto it, yearly, then activated by staff.
        var tenant = await fixture.CreateTenantAsync($"an-{Guid.NewGuid():N}"[..20], enableTravel: false);
        await repo.InitialiseAsync(tenant.TenantId,
            new SubscriptionSetup("STARTER", BillingCycle.Monthly, null, SubscriptionSetupMode.Pending), Admin, Now);
        await repo.MutateAsync(tenant.TenantId, null, Admin, Now,
            (s, today, _) => SubscriptionDecisions.ChangePlan(s, today, info, BillingCycle.Yearly, 1, immediately: true, "Annual offer"));
        var activated = await repo.MutateAsync(tenant.TenantId, null, Admin, Now,
            (s, today, _) => SubscriptionDecisions.Activate(s, today, "Paid by bank transfer"));

        var state = (await repo.GetStateAsync(tenant.TenantId))!;
        state.UnitPriceYearly.Should().Be(17_000m);
        state.Cycle.Should().Be(BillingCycle.Yearly);
        state.RecurringAmount.Should().Be(17_000m);
        state.MonthlyRecurring.Should().Be(1_416.67m);
        state.CurrentPeriodEnd.Should().Be(state.CurrentPeriodStart.AddYears(1).AddDays(-1));

        await using (var db = fixture.OpenDb())
            (await db.ExecuteScalarAsync<decimal?>("SELECT UnitPriceYearly FROM TenantSubscriptions WHERE TenantId = @Id",
                new { Id = tenant.TenantId })).Should().Be(17_000m);

        var invoice = (await repo.GetInvoicesAsync(tenant.TenantId, state.Today(Now))).Single(i => i.Kind == "Invoice");
        invoice.Total.Should().Be(17_000m);

        // The payment, then the collected totals (delta, other tests share the database).
        var (monthStart, monthStartUtc) = SubscriptionViewBuilder.RevenueMonth(Now);
        decimal Pkr(IReadOnlyList<CollectedTotal> all, Func<CollectedTotal, decimal> pick)
            => all.FirstOrDefault(c => c.CurrencyCode == "PKR") is { } c ? pick(c) : 0m;
        var before = await repo.GetCollectedAsync(monthStart, monthStartUtc);

        await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id,
            new PaymentInput(17_000m, "PKR", state.Today(Now), "Bank transfer (IBFT)", "IBFT 17000", "receipt.pdf",
                "subscriptions/proof/receipt.pdf", Guid.NewGuid(), "Year paid"), Admin, Now);

        var after = await repo.GetCollectedAsync(monthStart, monthStartUtc);
        (Pkr(after, c => c.ThisMonth) - Pkr(before, c => c.ThisMonth)).Should().Be(17_000m);
        (Pkr(after, c => c.AllTime) - Pkr(before, c => c.AllTime)).Should().Be(17_000m);
        activated.Should().NotBeNull();
    }

    [TravelLiveSqlFact]
    public async Task Collected_counts_completed_payments_only_and_splits_this_month_from_earlier()
    {
        using var scope = Scope();
        var repo = Repo(scope);
        var tenant = await fixture.CreateTenantAsync($"co-{Guid.NewGuid():N}"[..20], enableTravel: false);
        var (monthStart, monthStartUtc) = SubscriptionViewBuilder.RevenueMonth(Now);
        var currency = $"Q{Guid.NewGuid():N}"[..3].ToUpperInvariant(); // a currency nobody else uses here

        await using (var db = fixture.OpenDb())
        {
            await db.ExecuteAsync("""
                INSERT INTO TenantBillingHistory (TenantId, Amount, CurrencyCode, Status, Kind, ReceivedOn, PaidAt)
                VALUES (@T, 100, @C, N'Completed', N'Payment', @ThisMonth, SYSUTCDATETIME()),
                       (@T, 40,  @C, N'Completed', N'Payment', @LastMonth, SYSUTCDATETIME()),
                       (@T, 7,   @C, N'Refunded',  N'Payment', @ThisMonth, SYSUTCDATETIME()),
                       (@T, 9,   @C, N'Pending',   N'Payment', @ThisMonth, SYSUTCDATETIME()),
                       (@T, 3,   @C, N'Completed', N'Payment', NULL, @UtcThisMonth);
                """, new
            {
                T = tenant.TenantId, C = currency,
                ThisMonth = monthStart.ToDateTime(TimeOnly.MinValue),
                LastMonth = monthStart.AddDays(-1).ToDateTime(TimeOnly.MinValue),
                UtcThisMonth = monthStartUtc.AddMinutes(1)
            });
        }

        var mine = (await repo.GetCollectedAsync(monthStart, monthStartUtc)).Single(c => c.CurrencyCode == currency);
        mine.ThisMonth.Should().Be(103m);
        mine.AllTime.Should().Be(143m);
    }

    [TravelLiveSqlFact]
    public async Task An_archived_plan_can_be_restored_and_assigned_again()
    {
        using var scope = Scope();
        var repo = Repo(scope);
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        var code = $"R{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var versionId = await repo.CreatePlanAsync(code, "Restore test", null, FlatYearly(17_000m), Admin);
        await repo.PublishVersionAsync(versionId, Admin);

        // Archive: open connection/tx as the handler now does.
        using (var conn = dbFactory.CreateConnection())
        {
            conn.Open();
            using var tx = conn.BeginTransaction();
            await repo.SetPlanArchivedAsync(conn, tx, code, archived: true);
            tx.Commit();
        }
        (await repo.GetPublishedPlanVersionAsync(code, "PKR")).Should().BeNull();

        // Restore
        using (var conn = dbFactory.CreateConnection())
        {
            conn.Open();
            using var tx = conn.BeginTransaction();
            await repo.SetPlanArchivedAsync(conn, tx, code, archived: false);
            tx.Commit();
        }
        (await repo.GetPublishedPlanVersionAsync(code, "PKR"))!.Id.Should().Be(versionId);
        (await repo.GetPlanVersionAsync(versionId))!.PriceYearly.Should().Be(17_000m);
    }
}
