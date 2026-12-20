using System.Text.RegularExpressions;
using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Auth.Commands;
using SheikhTravelSystem.Application.Features.DriverApp;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.GetSubscriptionsPage;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionAction;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

public class SubscriptionReadOnlyRulesTests
{
    [Theory]
    [InlineData("DriverSosCommand")]
    [InlineData("DriverPostLocationCommand")]
    [InlineData("DriverPostLocationBatchCommand")]
    [InlineData("IngestPositionCommand")]
    public void Safety_commands_keep_working_while_a_company_is_read_only(string typeName)
    {
        var type = typeof(ApiResponse<>).Assembly.GetTypes().Single(t => t.Name == typeName);

        SubscriptionReadOnlyRules.IsGuardedWrite(type).Should().BeFalse();
    }

    [Fact]
    public void Signing_in_and_the_company_s_own_billing_actions_are_not_business_writes()
    {
        SubscriptionReadOnlyRules.IsGuardedWrite(typeof(LoginCommand)).Should().BeFalse();
        SubscriptionReadOnlyRules.IsGuardedWrite(typeof(SubscriptionActionCommand)).Should().BeFalse();
    }

    [Fact]
    public void A_query_is_never_blocked_and_an_ordinary_command_is()
    {
        SubscriptionReadOnlyRules.IsGuardedWrite(typeof(GetSubscriptionsPageQuery)).Should().BeFalse();

        var ordinary = typeof(ApiResponse<>).Assembly.GetTypes()
            .First(t => t.Name == "CreateVehicleCommand");
        SubscriptionReadOnlyRules.IsGuardedWrite(ordinary).Should().BeTrue();
    }

    [Fact]
    public void Most_commands_of_the_application_are_guarded()
    {
        var commands = typeof(ApiResponse<>).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Command", StringComparison.Ordinal) && !t.IsAbstract)
            .ToList();
        var guarded = commands.Count(SubscriptionReadOnlyRules.IsGuardedWrite);

        commands.Should().NotBeEmpty();
        guarded.Should().BeGreaterThan(commands.Count * 3 / 4, "read-only must stop business writes across the product");
    }
}

public class SubscriptionLoginGateTests
{
    private const int Tenant = 7;
    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<IEntitlementService> _entitlements = new();

    private void Company(SubscriptionStatus status, bool tenantActive = true)
    {
        _platform.Setup(p => p.GetTenantSubscriptionAccessAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((tenantActive, status.ToString(), (DateTime?)null, (DateTime?)null));
        var licensed = new HashSet<string>(["FLEET"], StringComparer.OrdinalIgnoreCase);
        _entitlements.Setup(e => e.GetAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Entitlements(
                Tenant, status, SubscriptionEvaluator.AccessFor(status), licensed,
                EntitlementResolver.EffectiveModules(licensed, status),
                new Dictionary<string, LimitUsage>(), null, null, true, "Starter", 2, "v"));
    }

    private Task<(string Message, string Code)?> Check(int tenantId, params string[] permissions)
        => SubscriptionLoginGate.CheckAsync(_platform.Object, _entitlements.Object, tenantId, permissions, CancellationToken.None);

    [Theory]
    [InlineData(SubscriptionStatus.Trial)]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Restricted)]
    [InlineData(SubscriptionStatus.Cancelled)]
    public async Task Everybody_signs_in_while_the_company_has_full_or_read_only_access(SubscriptionStatus status)
    {
        Company(status);

        (await Check(Tenant)).Should().BeNull();
    }

    [Theory]
    [InlineData(SubscriptionStatus.Suspended)]
    [InlineData(SubscriptionStatus.Expired)]
    [InlineData(SubscriptionStatus.Pending)]
    public async Task While_blocked_only_the_people_who_can_settle_the_bill_sign_in(SubscriptionStatus status)
    {
        Company(status);

        (await Check(Tenant, SubscriptionPermissions.TenantBillingView)).Should().BeNull("the owner must reach the invoice");
        var blocked = await Check(Tenant, "Vehicles.View");
        blocked.Should().NotBeNull();
        blocked!.Value.Code.Should().Be(SubscriptionBlockCodes.Suspended);
    }

    [Fact]
    public async Task Nobody_signs_in_to_a_terminated_company()
    {
        Company(SubscriptionStatus.Terminated);

        (await Check(Tenant, SubscriptionPermissions.TenantBillingView)).Should().NotBeNull();
    }

    [Fact]
    public async Task A_company_switched_off_by_an_admin_is_refused_before_the_subscription_is_looked_at()
    {
        Company(SubscriptionStatus.Active, tenantActive: false);

        var blocked = await Check(Tenant, SubscriptionPermissions.TenantBillingView);

        blocked!.Value.Code.Should().Be(SubscriptionLoginGate.CodeTenantDeactivated);
        blocked.Value.Message.Should().Be(SubscriptionLoginGate.SwitchedOffMessage);
        blocked.Value.Message.Should().NotContainEquivalentOf("billing");
        _entitlements.Verify(e => e.GetAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Platform_staff_are_never_blocked_and_the_exemption_is_a_permission_not_a_role_name()
    {
        Company(SubscriptionStatus.Suspended);

        (await Check(PlatformTenant.Id, SubscriptionPermissions.View)).Should().BeNull();
        // The same permission on a company's own account is not platform scope.
        (await Check(Tenant, SubscriptionPermissions.View)).Should().NotBeNull();
        // And a platform-tenant user without any platform-scope permission is an ordinary user.
        (await Check(PlatformTenant.Id, "Vehicles.View")).Should().NotBeNull();
    }

    [Theory]
    [InlineData("Platform.Subscriptions.View")]
    [InlineData("Platform.Plans.Manage")]
    [InlineData("Platform.Billing.RecordPayment")]
    [InlineData("Platform.Devices.Licence")]
    public void Subscription_management_permissions_only_work_on_a_platform_token(string permission)
        => PlatformPermissions.IsPlatformScopePermission(permission).Should().BeTrue();

    [Theory]
    [InlineData("Tenant.Billing.View")]
    [InlineData("Tenant.Billing.Manage")]
    public void A_company_s_own_billing_permissions_are_not_platform_scope(string permission)
        => PlatformPermissions.IsPlatformScopePermission(permission).Should().BeFalse();
}

public class SubscriptionViewBuilderTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");
    private static readonly DateOnly Today = D("2026-11-28");
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 7, 0, 0, TimeSpan.Zero); // noon in Karachi

    private static SubscriptionState S(
        int tenantId, string name, SubscriptionStatus status, decimal unitPrice, int units, string? dueOn = null,
        decimal outstanding = 0m, bool hold = false, string? trialEndsOn = null, bool cancel = false,
        BillingCycle cycle = BillingCycle.Monthly, string statusChangedOn = "2026-11-10", string periodEnd = "2026-12-20",
        bool autoRenew = true, int unitsInUse = 1)
        => SubscriptionDecisionsTests.State(
                status, dueOn, periodStart: "2026-11-21", periodEnd: periodEnd, paidThrough: trialEndsOn is null ? "2026-11-20" : null,
                trialEndsOn: trialEndsOn, unitPrice: unitPrice, units: units, minUnits: 1, unitsInUse: unitsInUse,
                autoRenew: autoRenew, cancelAtPeriodEnd: cancel, manualHold: hold, statusChangedOn: statusChangedOn,
                outstanding: outstanding, cycle: cycle)
            with { TenantId = tenantId, TenantName = name };

    /// <summary>The eight companies of the design's overview page.</summary>
    private static List<SubscriptionState> DesignCompanies() =>
    [
        S(1, "Sheikh Travel", SubscriptionStatus.Restricted, 5_500m, 30, "2026-11-17", 165_000m, unitsInUse: 2),
        S(2, "Al Noor Logistics", SubscriptionStatus.PastDue, 2_500m, 20, "2026-11-23", 50_000m, unitsInUse: 18),
        S(3, "Hannan Khokhar Travels", SubscriptionStatus.Trial, 1_500m, 10, trialEndsOn: "2026-12-01"),
        S(4, "Chand Travels", SubscriptionStatus.Active, 1_500m, 10, unitsInUse: 2),
        S(5, "Karachi Rent-a-Car", SubscriptionStatus.Cancelled, 2_500m, 15, cancel: true, cycle: BillingCycle.Yearly, periodEnd: "2026-12-31", autoRenew: false, unitsInUse: 12),
        S(6, "Ali", SubscriptionStatus.Suspended, 1_500m, 5, hold: true, unitsInUse: 0),
        S(7, "Rahbar Transport", SubscriptionStatus.Expired, 1_500m, 10, statusChangedOn: "2026-11-14", periodEnd: "2026-11-13", autoRenew: false, unitsInUse: 0),
        S(8, "Demo Fleet Co", SubscriptionStatus.Pending, 0m, 1, statusChangedOn: "2026-11-27", unitsInUse: 0)
    ];

    [Fact]
    public void The_status_counters_add_up_to_the_number_of_companies()
    {
        var kpis = SubscriptionViewBuilder.Kpis(DesignCompanies(), Now, null);

        (kpis.Pending + kpis.Trial + kpis.Active + kpis.PastDue + kpis.Restricted + kpis.Suspended
         + kpis.Cancelled + kpis.Expired + kpis.Terminated).Should().Be(kpis.Total);
        kpis.Total.Should().Be(8);
    }

    [Fact]
    public void Kpis_match_the_design_s_overview()
    {
        var kpis = SubscriptionViewBuilder.Kpis(DesignCompanies(), Now, null);

        kpis.Mrr.Should().ContainSingle().Which.Should().Be(new CurrencyAmountDto("PKR", 261_875m),
            "165,000 + 50,000 + 15,000 + a yearly 382,500 counted as 31,875 a month");
        kpis.Outstanding.Single().Amount.Should().Be(215_000m);
        kpis.TenantsWithOutstanding.Should().Be(2);
        kpis.RestrictedOutstanding.Single().Amount.Should().Be(165_000m);
        kpis.PastDueOutstanding.Single().Amount.Should().Be(50_000m);
        kpis.ManualHolds.Should().Be(1);
        kpis.TrialsEndingWithin7Days.Should().Be(1);
        kpis.ExpiredRetentionDaysLeft.Should().Be(76, "expired 14 Nov, retention 90 days ends 12 Feb");
        kpis.LifecycleRunOverdue.Should().BeTrue("no engine run has been recorded");
    }

    [Fact]
    public void Money_in_different_currencies_is_never_added_together()
    {
        var states = DesignCompanies();
        states[3] = states[3] with { CurrencyCode = "USD", UnitPrice = 6m };

        var kpis = SubscriptionViewBuilder.Kpis(states, Now, null);

        kpis.Mrr.Select(m => m.CurrencyCode).Should().BeEquivalentTo(["PKR", "USD"]);
        kpis.Mrr.Single(m => m.CurrencyCode == "USD").Amount.Should().Be(60m);
    }

    [Fact]
    public void Each_row_shows_the_date_that_matters_for_its_status()
    {
        var rows = DesignCompanies().ToDictionary(s => s.TenantName, s => SubscriptionViewBuilder.Row(s, Today));

        rows["Sheikh Travel"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Suspends" && r.KeyDate == D("2026-12-02") && r.KeyDateHint == "due 17 Nov" && r.PrimaryAction == "RecordPayment");
        rows["Al Noor Logistics"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Read-only" && r.KeyDate == D("2026-12-01") && r.PrimaryAction == "Remind");
        rows["Hannan Khokhar Travels"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Trial ends" && r.KeyDate == D("2026-12-01") && r.Mrr == 0m && r.PrimaryAction == "Convert");
        rows["Chand Travels"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Next invoice" && r.KeyDate == D("2026-12-13") && r.Mrr == 15_000m && r.PrimaryAction == null);
        rows["Karachi Rent-a-Car"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Ends" && r.KeyDate == D("2026-12-31") && r.Mrr == 31_875m && r.PrimaryAction == "UndoCancel");
        rows["Ali"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Manual hold" && r.IsManualHold && r.PrimaryAction == "Reactivate");
        rows["Rahbar Transport"].Should().Match<SubscriptionListRowDto>(r =>
            r.KeyDateLabel == "Retention ends" && r.KeyDate == D("2027-02-12") && r.PrimaryAction == "Renew");
        rows["Demo Fleet Co"].PrimaryAction.Should().Be("StartTrial");
    }

    [Fact]
    public void The_needs_action_queue_lists_what_needs_a_person_most_urgent_first()
    {
        var states = DesignCompanies();
        var kpis = SubscriptionViewBuilder.Kpis(states, Now, new LifecycleRunInfo(Now.UtcDateTime.AddMinutes(-20), Now.UtcDateTime.AddMinutes(-20), 8, 0, null));

        var queue = SubscriptionViewBuilder.NeedsAction(
            states, Now,
            [new PendingOverrideRecord(9, 1, "Sheikh Travel", OverrideRecord.KindAddModule, "TRAVEL_AGENCY", D("2027-01-26"), 5)],
            [], kpis);

        queue.Select(i => i.Kind).Should().Equal("Restricted", "PastDue", "TrialEnding", "OverrideApproval");
        queue[0].Line.Should().Be("Suspends 2 Dec · PKR 165,000 overdue");
        queue[1].Line.Should().Be("Read-only 1 Dec · PKR 50,000 overdue");
        queue[2].Line.Should().Be("Trial ends 1 Dec · 1 vehicle tracked");
        queue[3].Line.Should().Contain("TravelNexus");
    }

    [Fact]
    public void A_missed_engine_run_goes_to_the_top_of_the_queue()
    {
        var states = DesignCompanies();
        var stale = new LifecycleRunInfo(Now.UtcDateTime.AddHours(-5), Now.UtcDateTime.AddHours(-5), 8, 0, null);
        var kpis = SubscriptionViewBuilder.Kpis(states, Now, stale);

        SubscriptionViewBuilder.NeedsAction(states, Now, [], [], kpis)[0].Kind.Should().Be("LifecycleRun");
    }

    [Fact]
    public void The_status_sentence_says_what_happened_why_and_what_happens_next()
    {
        var state = DesignCompanies()[0];
        var data = new EntitlementData(state, [], [], [], new UsageCounts(5, 2, 2, 2, 2),
            "INV-2026-000141", 141, 165_000m, D("2026-11-17"));

        SubscriptionViewBuilder.StatusSentence(data, Today).Should().Be(
            "Read-only since 25 Nov because invoice INV-2026-000141 (PKR 165,000) is 11 days overdue. " +
            "Suspends automatically on 2 Dec 2026 unless paid or extended.");
    }

    [Fact]
    public void Reconciliation_names_the_period_no_invoice_covers_and_the_payment_without_proof()
    {
        SubscriptionInvoiceDto Invoice(int id, string start, string end, string status) => new(
            id, $"INV-2026-{id:D6}", null, "Invoice", "Legacy", "Enterprise", D(start), D(end), 25_000m, 25_000m, 0m, "PKR",
            D(start), D(start).AddDays(14), status, false, 0, [], null, null, []);
        SubscriptionPaymentDto Payment(int id, string on, bool proof) => new(
            id, D(on), 25_000m, "PKR", "Manual", $"PAY-{id:D6}", null, null, proof ? "receipt.pdf" : null, proof, "System Admin", "Completed");

        var notes = SubscriptionViewBuilder.Reconciliation(
            [Invoice(96, "2026-06-09", "2026-07-08", "Paid"), Invoice(141, "2026-11-09", "2026-12-08", "Open"), Invoice(71, "2026-05-09", "2026-06-08", "Paid")],
            [Payment(3, "2026-10-28", false), Payment(2, "2026-05-12", true)]);

        notes.Should().Equal(
            "No invoice covers 9 Jul 2026 – 8 Nov 2026.",
            "The 28 Oct 2026 payment (PAY-000003) has no proof attached.");
    }

    [Fact]
    public void With_enforcement_switched_off_the_status_is_still_reported_but_nobody_is_held_back()
    {
        var state = DesignCompanies()[5]; // suspended, on hold
        var data = new EntitlementData(state, [new PlanModuleRecord("FLEET", false), new PlanModuleRecord("GPS", false)],
            [], [], new UsageCounts(1, 0, 0, 0, 1), null, null, 0m, null);

        var enforced = EntitlementBuilder.Build(data, Today);
        var dryRun = EntitlementBuilder.Build(data, Today, enforce: false);

        enforced.Access.Should().Be(AccessLevel.BillingOnly);
        enforced.Modules.Should().BeEquivalentTo(["BILLING"]);
        dryRun.Status.Should().Be(SubscriptionStatus.Suspended);
        dryRun.Access.Should().Be(AccessLevel.Full);
        dryRun.Modules.Should().Contain("FLEET");
    }

    [Fact]
    public void The_preview_of_a_grace_extension_shows_the_dates_moving()
    {
        var state = DesignCompanies()[0];
        var mutation = SubscriptionDecisions.Extend(state, Today, ExtensionType.Grace, D("2026-12-05"), canExtendLong: false, "Promised payment");

        var lines = SubscriptionViewBuilder.Describe(state, mutation, Today).ToDictionary(l => l.Label);

        lines["Status"].Should().Match<PreviewLineDto>(l => l.Before == "Restricted" && l.After == "Past due (full access)" && l.Tone == "good");
        lines["Read-only from"].Should().Match<PreviewLineDto>(l => l.Before == "25 Nov" && l.After == "6 Dec 2026");
        lines["Suspends on"].Should().Match<PreviewLineDto>(l => l.Before == "2 Dec" && l.After == "13 Dec 2026");
    }

    [Fact]
    public void The_preview_of_a_plan_change_lists_credit_charge_and_the_invoice()
    {
        var chand = DesignCompanies()[3];
        var pro = new PlanVersionInfo(5, "PRO", "Pro", 2, "Published", SubscriptionPlanVersionSeed.PricingPerUnit, "PKR",
            2_500m, 5m, 15m, true, true, true, 10, LifecycleRules.Default);
        var mutation = SubscriptionDecisions.ChangePlan(chand, Today, pro, BillingCycle.Monthly, 10, true, "Upgrade");

        var lines = SubscriptionViewBuilder.Describe(chand, mutation, Today);

        lines.Should().Contain(l => l.After == "− PKR 11,500");
        lines.Should().Contain(l => l.After == "PKR 19,167");
        lines.Should().Contain(l => l.Label == "Invoice now, due on receipt" && l.After == "PKR 7,667");
        lines.Should().Contain(l => l.Label == "Recurring amount" && l.After == "PKR 25,000 / month");
    }
}

/// <summary>
/// Tenant isolation guard for the subscription repository: every SQL statement that touches a
/// tenant-owned subscription table carries a tenant filter, unless the statement is one of the
/// few platform-scope reads, which are marked as such in the code.
/// </summary>
public class SubscriptionRepositoryIsolationTests
{
    private static readonly string[] TenantTables =
    [
        "TenantInvoices", "TenantBillingHistory", "SubscriptionOverrides", "SubscriptionEvents",
        "DeviceLicences", "SubscriptionChangeRequests", "TenantSubscriptions"
    ];

    private static string RepositoryDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "SheikhTravelSystem.Infrastructure", "Persistence", "Repositories");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Repositories folder not found.");
    }

    public static IEnumerable<object[]> Statements()
    {
        foreach (var file in Directory.GetFiles(RepositoryDirectory(), "SubscriptionRepository*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match match in Regex.Matches(text, "\"\"\"(.*?)\"\"\"", RegexOptions.Singleline))
            {
                var sql = match.Groups[1].Value;
                if (!TenantTables.Any(t => Regex.IsMatch(sql, $@"\b{t}\b"))) continue;

                // The comment a platform-scope statement must carry, on the lines just above it.
                var before = text[Math.Max(0, match.Index - 420)..match.Index];
                var platformScope = before.Contains("Platform scope", StringComparison.Ordinal);

                // A SELECT list kept in a constant has no WHERE of its own: every place that uses
                // the constant must add the tenant filter, so those places are checked instead.
                var constant = Regex.Match(before, @"const string (\w+) = $");
                if (constant.Success && !Regex.IsMatch(sql, @"\bWHERE\b") && !platformScope)
                {
                    var name = constant.Groups[1].Value;
                    var uses = Regex.Matches(text, $@"\b{name} \+ ""([^""]*)""");
                    if (uses.Count == 0) yield return [Path.GetFileName(file), $"{name}: not used with a WHERE clause", false];
                    foreach (System.Text.RegularExpressions.Match use in uses)
                        yield return [Path.GetFileName(file), $"{name} + {use.Groups[1].Value}", false];
                    continue;
                }

                yield return [Path.GetFileName(file), sql.Trim(), platformScope];
            }
        }
    }

    [Fact]
    public void The_repository_has_statements_to_check()
        => Statements().Should().HaveCountGreaterThan(40);

    [Theory]
    [MemberData(nameof(Statements))]
    public void Every_statement_on_a_tenant_owned_table_filters_on_the_tenant(string file, string sql, bool markedPlatformScope)
    {
        if (markedPlatformScope) return;

        var filtered = Regex.IsMatch(sql, @"TenantId\s*=\s*@TenantId")
                       // Read from the tenant's own row, with every tenant-owned table joined on it.
                       || (Regex.IsMatch(sql, @"\bt\.Id\s*=\s*@TenantId") && Regex.IsMatch(sql, @"\.TenantId\s*=\s*t\.Id"))
                       || Regex.IsMatch(sql, @"\{1\}")                    // the state query: the caller supplies the tenant filter
                       || Regex.IsMatch(sql, @"@TenantId\b.*VALUES|VALUES\s*\(\s*@TenantId|SELECT\s+@TenantId", RegexOptions.Singleline) // inserts
                       || Regex.IsMatch(sql, @"IdempotencyKey\s*=\s*@Key");   // global by design: the key is unique across the platform

        filtered.Should().BeTrue($"{file} has a statement on a tenant-owned table without a tenant filter:\n{sql}");
    }
}
