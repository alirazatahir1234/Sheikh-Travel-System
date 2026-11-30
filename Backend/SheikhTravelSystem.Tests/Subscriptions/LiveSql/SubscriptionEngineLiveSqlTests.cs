using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Infrastructure.Services.Subscriptions;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions.LiveSql;

/// <summary>
/// The repository and the lifecycle engine on a real SQL Server: the design's acceptance
/// criteria that need a database (dunning with one event per change, payment lifts automatic
/// blocks, a manual hold stays, stale row version, race-safe limits, tenant isolation).
/// Each test works on its own company; the clock is moved by passing a later "now".
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class SubscriptionEngineLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly SubscriptionActor Admin = new(SubscriptionActor.TypePlatform, 9001, "Platform Admin", "127.0.0.1");
    private static readonly SubscriptionActor SecondAdmin = new(SubscriptionActor.TypePlatform, 9002, "Second Admin", "127.0.0.1");

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;
    private static DateTimeOffset InDays(int days) => DateTimeOffset.UtcNow.AddDays(days);

    private async Task<TenantSeed> NewCompanyAsync(string prefix)
        => await fixture.CreateTenantAsync($"{prefix}-{Guid.NewGuid():N}"[..24], enableTravel: false);

    private IServiceScope Scope() => fixture.Provider.CreateScope();

    private static ISubscriptionRepository Repo(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();

    /// <summary>An Enterprise company: no trial, so it starts Active with its first invoice due in 14 days.</summary>
    private async Task<(TenantSeed Tenant, SubscriptionState State, SubscriptionInvoiceDto Invoice)> ActiveWithInvoiceAsync(string prefix)
    {
        var tenant = await NewCompanyAsync(prefix);
        using var scope = Scope();
        var repo = Repo(scope);
        var state = await repo.InitialiseAsync(tenant.TenantId,
            new SubscriptionSetup("ENTERPRISE", BillingCycle.Monthly, null, SubscriptionSetupMode.Provisioned), Admin, Now);
        var invoice = (await repo.GetInvoicesAsync(tenant.TenantId, state.Today(Now))).Single();
        return (tenant, state, invoice);
    }

    private static PaymentInput Payment(SubscriptionInvoiceDto invoice, decimal? amount = null, Guid? key = null)
        => new(amount ?? invoice.Balance, invoice.CurrencyCode, DateOnly.FromDateTime(DateTime.UtcNow), "Bank transfer (IBFT)",
            "IBFT 7781 2290", "receipt.pdf", "subscriptions/proof/receipt.pdf", key ?? Guid.NewGuid(), "Bank transfer received");

    private static Task<SubscriptionMutationResult> TickAsync(ISubscriptionRepository repo, int tenantId, DateTimeOffset at)
        => repo.MutateAsync(tenantId, null, SubscriptionActor.System, at, SubscriptionDecisions.Tick);

    [TravelLiveSqlFact]
    public async Task A_provisioned_company_on_a_plan_with_trial_days_starts_in_trial_and_a_payment_makes_it_active()
    {
        var tenant = await NewCompanyAsync("sub-trial");
        using var scope = Scope();
        var repo = Repo(scope);

        var trial = await repo.InitialiseAsync(tenant.TenantId,
            new SubscriptionSetup("PRO", BillingCycle.Monthly, null, SubscriptionSetupMode.Provisioned), Admin, Now);
        trial.Status.Should().Be(SubscriptionStatus.Trial);
        trial.TrialEndsOn.Should().Be(trial.Today(Now).AddDays(14));
        trial.LicensedUnits.Should().Be(10, "Pro's minimum commitment");
        trial.UnitPrice.Should().Be(2500m);

        var activated = await repo.MutateAsync(tenant.TenantId, Convert.ToBase64String(trial.RowVersion), Admin, Now,
            (s, today, _) => SubscriptionDecisions.Activate(s, today, "Converted from trial"));
        activated.State.Status.Should().Be(SubscriptionStatus.Active);
        activated.InvoiceNumbers.Should().ContainSingle().Which.Should().StartWith("INV-");

        var invoice = (await repo.GetInvoicesAsync(tenant.TenantId, trial.Today(Now))).Single();
        invoice.Total.Should().Be(25_000m);
        invoice.Actions.Should().Contain("RecordPayment").And.Contain("Void");

        var key = Guid.NewGuid();
        var paid = await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(invoice, key: key), Admin, Now);
        paid.InvoiceStatus.Should().Be("Paid");
        paid.Subscription.State.PaidThrough.Should().Be(invoice.PeriodEnd);
        paid.Subscription.State.Status.Should().Be(SubscriptionStatus.Active);

        // The same request again (same idempotency key) records nothing new.
        var replay = await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(invoice, key: key), Admin, Now);
        replay.Replayed.Should().BeTrue();
        (await repo.GetPaymentsAsync(tenant.TenantId)).Should().ContainSingle();
    }

    [TravelLiveSqlFact]
    public async Task Dunning_follows_the_clock_with_one_event_per_change_and_a_payment_lifts_it()
    {
        var (tenant, state, invoice) = await ActiveWithInvoiceAsync("sub-dun");
        using var scope = Scope();
        var repo = Repo(scope);
        invoice.Total.Should().Be(165_000m, "30 units x 5,500");
        var due = invoice.DueOn.DayNumber - state.Today(Now).DayNumber; // 14

        (await TickAsync(repo, tenant.TenantId, InDays(due))).State.Status.Should().Be(SubscriptionStatus.Active, "the due day is not late");
        (await TickAsync(repo, tenant.TenantId, InDays(due + 1))).State.Status.Should().Be(SubscriptionStatus.PastDue);
        (await TickAsync(repo, tenant.TenantId, InDays(due + 7))).State.Status.Should().Be(SubscriptionStatus.PastDue);
        (await TickAsync(repo, tenant.TenantId, InDays(due + 8))).State.Status.Should().Be(SubscriptionStatus.Restricted);
        // A second pass on the same day changes nothing.
        (await TickAsync(repo, tenant.TenantId, InDays(due + 8))).Changed.Should().BeFalse();
        var suspended = await TickAsync(repo, tenant.TenantId, InDays(due + 15));
        suspended.State.Status.Should().Be(SubscriptionStatus.Suspended);
        suspended.State.IsManualHold.Should().BeFalse();

        var changes = (await repo.GetActivityAsync(tenant.TenantId, SubscriptionEventDraft.CategoryStatus, 50))
            .Where(e => e.ToStatus is not null && e.FromStatus is not null)
            .OrderBy(e => e.Id)
            .Select(e => (e.FromStatus, e.ToStatus))
            .ToList();
        changes.Should().Equal(
            (SubscriptionStatus.Active, SubscriptionStatus.PastDue),
            (SubscriptionStatus.PastDue, SubscriptionStatus.Restricted),
            (SubscriptionStatus.Restricted, SubscriptionStatus.Suspended));

        // An automatic suspension ends the moment the overdue balance is settled.
        var open = (await repo.GetInvoicesAsync(tenant.TenantId, state.Today(InDays(due + 15)))).Single(i => i.Id == invoice.Id);
        open.IsOverdue.Should().BeTrue();
        var paid = await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(open), Admin, InDays(due + 15));
        paid.Subscription.State.Status.Should().Be(SubscriptionStatus.Active);
    }

    [TravelLiveSqlFact]
    public async Task A_partial_payment_does_not_lift_the_block_until_nothing_is_overdue()
    {
        var (tenant, state, invoice) = await ActiveWithInvoiceAsync("sub-part");
        using var scope = Scope();
        var repo = Repo(scope);
        var late = InDays(invoice.DueOn.DayNumber - state.Today(Now).DayNumber + 9);
        (await TickAsync(repo, tenant.TenantId, late)).State.Status.Should().Be(SubscriptionStatus.Restricted);

        var part = await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(invoice, amount: 65_000m), Admin, late);
        part.InvoiceStatus.Should().Be("PartiallyPaid");
        part.InvoiceBalance.Should().Be(100_000m);
        part.Subscription.State.Status.Should().Be(SubscriptionStatus.Restricted);

        var tooMuch = () => repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(invoice, amount: 100_001m), Admin, late);
        await tooMuch.Should().ThrowAsync<SubscriptionRuleException>();

        var rest = await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(invoice, amount: 100_000m), Admin, late);
        rest.Subscription.State.Status.Should().Be(SubscriptionStatus.Active);
    }

    [TravelLiveSqlFact]
    public async Task A_manual_hold_is_not_lifted_by_a_payment_only_by_reactivate()
    {
        var (tenant, state, invoice) = await ActiveWithInvoiceAsync("sub-hold");
        using var scope = Scope();
        var repo = Repo(scope);

        var held = await repo.MutateAsync(tenant.TenantId, null, Admin, Now,
            (s, today, _) => SubscriptionDecisions.Suspend(s, today, null, 30, "Customer request"));
        held.State.Status.Should().Be(SubscriptionStatus.Suspended);
        held.State.IsManualHold.Should().BeTrue();

        var paid = await repo.RecordPaymentAsync(tenant.TenantId, invoice.Id, Payment(invoice), Admin, Now);
        paid.InvoiceStatus.Should().Be("Paid");
        paid.Subscription.State.Status.Should().Be(SubscriptionStatus.Suspended, "a payment never lifts a manual hold");

        var reactivated = await repo.MutateAsync(tenant.TenantId, null, Admin, Now,
            (s, today, _) => SubscriptionDecisions.Reactivate(s, today, "Customer back"));
        reactivated.State.Status.Should().Be(SubscriptionStatus.Active);
    }

    [TravelLiveSqlFact]
    public async Task A_stale_row_version_is_a_conflict()
    {
        var (tenant, state, _) = await ActiveWithInvoiceAsync("sub-stale");
        using var scope = Scope();
        var repo = Repo(scope);
        var stale = Convert.ToBase64String(state.RowVersion);

        await repo.MutateAsync(tenant.TenantId, stale, Admin, Now,
            (s, _, _) => SubscriptionDecisions.SetAutoRenew(s, false, "Customer asked"));

        var second = () => repo.MutateAsync(tenant.TenantId, stale, Admin, Now,
            (s, _, _) => SubscriptionDecisions.SetAutoRenew(s, true, "Changed again"));
        await second.Should().ThrowAsync<ConflictException>();
    }

    [TravelLiveSqlFact]
    public async Task The_engine_raises_the_next_invoice_once_and_rolls_the_period()
    {
        var (tenant, state, first) = await ActiveWithInvoiceAsync("sub-renew");
        using var scope = Scope();
        var repo = Repo(scope);
        await repo.RecordPaymentAsync(tenant.TenantId, first.Id, Payment(first), Admin, Now);

        var today = state.Today(Now);
        var leadDay = InDays(state.CurrentPeriodEnd.DayNumber - today.DayNumber - 7);
        var issued = await TickAsync(repo, tenant.TenantId, leadDay);
        issued.InvoiceNumbers.Should().ContainSingle();
        (await TickAsync(repo, tenant.TenantId, leadDay)).InvoiceNumbers.Should().BeEmpty("the period already has its invoice");

        var rolled = await TickAsync(repo, tenant.TenantId, InDays(state.CurrentPeriodEnd.DayNumber - today.DayNumber + 1));
        rolled.State.CurrentPeriodStart.Should().Be(state.CurrentPeriodEnd.AddDays(1));
        rolled.InvoiceNumbers.Should().BeEmpty();

        var invoices = await repo.GetInvoicesAsync(tenant.TenantId, today);
        invoices.Should().HaveCount(2);
        invoices.Select(i => i.PeriodStart).Should().OnlyHaveUniqueItems();
    }

    [TravelLiveSqlFact]
    public async Task Two_simultaneous_creates_at_the_limit_end_in_one_success_and_one_limit_reached()
    {
        var (tenant, _, _) = await ActiveWithInvoiceAsync("sub-race");
        using var scope = Scope();
        var repo = Repo(scope);
        // The company has its head office; allow exactly one more branch.
        await repo.AddOverrideAsync(tenant.TenantId, OverrideRecord.KindLimit, EntitlementResolver.LimitBranches, 2,
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), null, "Race test", false, Admin);

        async Task<bool> CreateBranchAsync(string name)
        {
            using var inner = Scope();
            using var db = fixture.OpenDb();
            using var tx = db.BeginTransaction();
            try
            {
                await Repo(inner).EnsureCapacityAsync(db, tx, tenant.TenantId, EntitlementResolver.LimitBranches);
                await db.ExecuteAsync("INSERT INTO Branches (TenantId, Name, BranchCode, IsActive) VALUES (@TenantId, @Name, @Name, 1)",
                    new { tenant.TenantId, Name = name }, tx);
                await Task.Delay(150); // hold the transaction open while the other request arrives
                tx.Commit();
                return true;
            }
            catch (SubscriptionBlockedException ex)
            {
                ex.Code.Should().Be(SubscriptionBlockCodes.LimitReached);
                tx.Rollback();
                return false;
            }
        }

        var results = await Task.WhenAll(CreateBranchAsync("Branch A"), CreateBranchAsync("Branch B"));

        results.Count(ok => ok).Should().Be(1);
        using var check = fixture.OpenDb();
        (await check.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Branches WHERE TenantId = @TenantId", new { tenant.TenantId }))
            .Should().Be(2);
    }

    [TravelLiveSqlFact]
    public async Task A_company_s_change_request_is_listed_for_that_company_only_and_closing_it_names_the_company()
    {
        var a = await NewCompanyAsync("sub-req-a");
        var b = await NewCompanyAsync("sub-req-b");
        using var scope = Scope();
        var repo = Repo(scope);
        var owner = new SubscriptionActor(SubscriptionActor.TypeTenant, 77, "Owner", "127.0.0.1");

        var requestId = await repo.CreateChangeRequestAsync(a.TenantId, "ChangePlan", "PRO", 12, "Monthly", "Two more vehicles from January", owner);

        (await repo.GetOpenChangeRequestsAsync(a.TenantId)).Should().ContainSingle(r => r.Id == requestId)
            .Which.Should().Match<ChangeRequestRecord>(r => r.TenantId == a.TenantId && r.RequestedPlanCode == "PRO" && r.RequestedUnits == 12);
        (await repo.GetOpenChangeRequestsAsync(b.TenantId)).Should().BeEmpty("another company's request is never listed");
        // Platform scope: the queue of every company contains it, with the company it belongs to.
        (await repo.GetOpenChangeRequestsAsync(null)).Should().Contain(r => r.Id == requestId && r.TenantId == a.TenantId);

        var closedFor = await repo.CloseChangeRequestAsync(requestId, "Done", "Moved to Pro", Admin);

        closedFor.Should().Be(a.TenantId, "the audit event must name the company the request belonged to");
        (await repo.GetOpenChangeRequestsAsync(a.TenantId)).Should().BeEmpty();
        var again = async () => await repo.CloseChangeRequestAsync(requestId, "Dismissed", null, Admin);
        await again.Should().ThrowAsync<NotFoundException>("a closed request cannot be closed twice");
    }

    [TravelLiveSqlFact]
    public async Task One_company_cannot_reach_another_company_s_billing_overrides_or_licences()
    {
        var (a, _, invoiceA) = await ActiveWithInvoiceAsync("sub-iso-a");
        var (b, stateB, _) = await ActiveWithInvoiceAsync("sub-iso-b");
        using var scope = Scope();
        var repo = Repo(scope);
        var today = stateB.Today(Now);

        using (var db = fixture.OpenDb())
        {
            await db.ExecuteAsync("INSERT INTO GpsDevices (UniqueId, Name, TenantId, IsDeleted) VALUES (@UniqueId, N'Tracker', @TenantId, 0)",
                new { UniqueId = $"86{a.TenantId:D6}9999999", a.TenantId });
        }
        await repo.MaintainDeviceLicencesAsync(Now);
        var licenceA = (await repo.GetDeviceLicencesAsync(a.TenantId, null)).Single();
        var overrideA = await repo.AddOverrideAsync(a.TenantId, OverrideRecord.KindAddModule, "TRAVEL_AGENCY", null, today, today.AddDays(60),
            "Pilot", needsSecondApprover: true, Admin);

        // Company B's id with company A's rows: nothing is returned and nothing is changed.
        (await repo.GetInvoiceAsync(b.TenantId, invoiceA.Id, today)).Should().BeNull();
        (await repo.GetInvoicesAsync(b.TenantId, today)).Should().NotContain(i => i.Id == invoiceA.Id);
        (await repo.GetDeviceLicencesAsync(b.TenantId, null)).Should().BeEmpty();
        (await repo.GetOverridesAsync(b.TenantId)).Should().BeEmpty();
        (await repo.GetActivityAsync(b.TenantId, null, 200)).Should().NotContain(e => e.Summary.Contains("TravelNexus"));
        (await repo.GetPaymentProofAsync(b.TenantId, 1)).Path.Should().BeNull();

        var pay = () => repo.RecordPaymentAsync(b.TenantId, invoiceA.Id, Payment(invoiceA), Admin, Now);
        await pay.Should().ThrowAsync<NotFoundException>();
        var voidIt = () => repo.VoidInvoiceAsync(b.TenantId, invoiceA.Id, "x", Admin, Now);
        await voidIt.Should().ThrowAsync<NotFoundException>();
        var approve = () => repo.ApproveOverrideAsync(b.TenantId, overrideA, SecondAdmin);
        await approve.Should().ThrowAsync<NotFoundException>();
        var licence = () => repo.ChangeDeviceLicenceAsync(b.TenantId, licenceA.Id,
            new DeviceLicenceChange("Suspend", "x", null, true, null), Admin, Now);
        await licence.Should().ThrowAsync<NotFoundException>();

        (await repo.GetInvoiceAsync(a.TenantId, invoiceA.Id, today))!.Status.Should().Be("Open");
        (await repo.GetOverridesAsync(a.TenantId)).Single().Status.Should().Be(OverrideRecord.StatusPending);
    }

    [TravelLiveSqlFact]
    public async Task A_module_outside_the_plan_needs_an_approved_override_and_switches_off_when_it_ends()
    {
        var (tenant, state, _) = await ActiveWithInvoiceAsync("sub-ovr");
        using var scope = Scope();
        var repo = Repo(scope);
        var entitlements = scope.ServiceProvider.GetRequiredService<IEntitlementService>();
        var modules = scope.ServiceProvider.GetRequiredService<ISubscriptionModuleSync>();
        var today = state.Today(Now);

        (await entitlements.GetAsync(tenant.TenantId)).HasModule("TRAVEL_AGENCY").Should().BeFalse("it is an add-on on Enterprise");

        var id = await repo.AddOverrideAsync(tenant.TenantId, OverrideRecord.KindAddModule, "TRAVEL_AGENCY", null, today, today.AddDays(1),
            "Umrah season pilot", needsSecondApprover: true, Admin);
        entitlements.Invalidate(tenant.TenantId);
        (await entitlements.GetAsync(tenant.TenantId)).HasModule("TRAVEL_AGENCY").Should().BeFalse("it is still waiting for approval");

        var sameUser = () => repo.ApproveOverrideAsync(tenant.TenantId, id, Admin);
        await sameUser.Should().ThrowAsync<SubscriptionRuleException>().WithMessage("*second approver*");

        await repo.ApproveOverrideAsync(tenant.TenantId, id, SecondAdmin);
        await modules.SyncAsync(tenant.TenantId);
        entitlements.Invalidate(tenant.TenantId);
        (await entitlements.GetAsync(tenant.TenantId)).HasModule("TRAVEL_AGENCY").Should().BeTrue();

        using (var db = fixture.OpenDb())
        {
            var installed = await db.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM TenantModules tm INNER JOIN Modules m ON m.Id = tm.ModuleId
                WHERE tm.TenantId = @TenantId AND m.ModuleCode = N'TRAVEL_AGENCY'
                """, new { tenant.TenantId });
            installed.Should().Be(1, "the module rows follow plan + overrides");
        }

        // Two days later its end date has passed: the engine expires it.
        (await repo.ExpireOverridesAsync(InDays(2))).Should().Contain(tenant.TenantId);
        (await repo.GetOverridesAsync(tenant.TenantId)).Single().Status.Should().Be(OverrideRecord.StatusExpired);
        var data = await repo.GetEntitlementDataAsync(tenant.TenantId, InDays(2));
        EntitlementBuilder.LicensedModules(data!, data!.State.Today(InDays(2))).Should().NotContain("TRAVEL_AGENCY");
    }

    [TravelLiveSqlFact]
    public async Task A_suspended_company_keeps_its_licence_but_can_use_only_billing()
    {
        var (tenant, _, _) = await ActiveWithInvoiceAsync("sub-ent");
        using var scope = Scope();
        var repo = Repo(scope);
        var entitlements = scope.ServiceProvider.GetRequiredService<IEntitlementService>();

        await repo.MutateAsync(tenant.TenantId, null, Admin, Now,
            (s, today, _) => SubscriptionDecisions.Suspend(s, today, null, null, "Non-payment"));
        entitlements.Invalidate(tenant.TenantId);
        var entitlement = await entitlements.GetAsync(tenant.TenantId);

        entitlement.Status.Should().Be(SubscriptionStatus.Suspended);
        entitlement.Access.Should().Be(AccessLevel.BillingOnly);
        entitlement.Modules.Should().BeEquivalentTo(["BILLING"]);
        entitlement.IsLicensed("FLEET").Should().BeTrue();
        entitlement.GpsIntakeOn.Should().BeTrue("GPS data keeps flowing for the configured days");
        entitlement.CanLogin(isBillingUser: true).Should().BeTrue();
        entitlement.CanLogin(isBillingUser: false).Should().BeFalse();
    }

    [TravelLiveSqlFact]
    public async Task A_device_licence_can_be_suspended_and_cannot_be_activated_beyond_the_licensed_units()
    {
        var tenant = await NewCompanyAsync("sub-dev");
        using var scope = Scope();
        var repo = Repo(scope);
        using (var db = fixture.OpenDb())
        {
            for (var i = 0; i < 2; i++)
                await db.ExecuteAsync("INSERT INTO GpsDevices (UniqueId, Name, TenantId, IsDeleted) VALUES (@UniqueId, N'Tracker', @TenantId, 0)",
                    new { UniqueId = $"86{tenant.TenantId:D6}{i:D7}", tenant.TenantId });
        }

        await repo.InitialiseAsync(tenant.TenantId,
            new SubscriptionSetup("STARTER", BillingCycle.Monthly, null, SubscriptionSetupMode.Provisioned), Admin, Now);
        await repo.MaintainDeviceLicencesAsync(Now);
        var licences = await repo.GetDeviceLicencesAsync(tenant.TenantId, null);
        licences.Should().HaveCount(2).And.OnlyContain(l => l.Status == "Active");
        licences[0].ImeiMasked.Should().MatchRegex(@"^86\d•{7}\d{5}$");

        await repo.ChangeDeviceLicenceAsync(tenant.TenantId, licences[0].Id,
            new DeviceLicenceChange("Suspend", "Vehicle in workshop", "Gearbox repair", true, null), Admin, Now);
        (await repo.GetDeviceLicencesAsync(tenant.TenantId, null)).Single(l => l.Id == licences[0].Id).Status.Should().Be("Suspended");

        var again = () => repo.ChangeDeviceLicenceAsync(tenant.TenantId, licences[0].Id,
            new DeviceLicenceChange("Suspend", "x", null, true, null), Admin, Now);
        await again.Should().ThrowAsync<SubscriptionRuleException>();

        var messages = await repo.GetOutboxSinceAsync(0, 10_000);
        messages.Should().Contain(m => m.TenantId == tenant.TenantId && m.Type == SubscriptionOutboxTypes.DeviceLicenceChanged);
    }

    [TravelLiveSqlFact]
    public async Task A_published_plan_version_never_changes_and_publishing_a_draft_archives_the_old_one()
    {
        using var scope = Scope();
        var repo = Repo(scope);
        var code = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var draft = new PlanVersionDraft(
            SubscriptionPlanVersionSeed.PricingPerUnit, "PKR", 1_000m, 5m, 15m, true, true, true, 2, 0m,
            14, 7, 14, 7, 7, 30, 90, [-7, -3, 0], "Standard", true, false, "First version",
            ["DASHBOARD", "GPS", "FLEET"], ["CRM"],
            [new PlanLimitDto(EntitlementResolver.LimitUsers, "Users", 5, true, null)]);

        var v1 = await repo.CreatePlanAsync(code, "Test plan", null, draft, Admin);
        await repo.PublishVersionAsync(v1, Admin);

        var edit = () => repo.SaveDraftVersionAsync(v1, draft with { UnitPriceMonthly = 1_200m }, Admin);
        await edit.Should().ThrowAsync<SubscriptionRuleException>().WithMessage("*Only a draft*");

        var v2 = await repo.CreateDraftVersionAsync(code, Admin);
        (await repo.CreateDraftVersionAsync(code, Admin)).Should().Be(v2, "a plan has one draft at a time");
        await repo.SaveDraftVersionAsync(v2, draft with { UnitPriceMonthly = 1_200m }, Admin);
        await repo.PublishVersionAsync(v2, Admin);

        var versions = (await repo.GetPlanVersionsAsync()).Where(v => v.PlanCode == code).OrderBy(v => v.Version).ToList();
        versions.Select(v => (v.Version, v.Status, v.UnitPriceMonthly)).Should().Equal(
            (1, "Archived", 1_000m), (2, "Published", 1_200m));
        versions[1].Modules.Should().BeEquivalentTo(["DASHBOARD", "GPS", "FLEET"]);
        versions[1].AddOnModules.Should().BeEquivalentTo(["CRM"]);
        (await repo.GetPublishedPlanVersionAsync(code, "PKR"))!.Id.Should().Be(v2);
    }

    [TravelLiveSqlFact]
    public async Task The_engine_run_is_idempotent_leaves_a_heartbeat_and_only_one_node_runs_it()
    {
        var (tenant, _, _) = await ActiveWithInvoiceAsync("sub-run");
        using var scope = Scope();
        var repo = Repo(scope);
        var runner = scope.ServiceProvider.GetRequiredService<SubscriptionLifecycleRunner>();

        var first = await runner.RunAsync(Now);
        first.Should().NotBeNull();
        first!.Evaluated.Should().BeGreaterThan(0);

        var second = await runner.RunAsync(Now);
        second!.Changed.Should().Be(0, "nothing changes on a second pass at the same time");
        second.InvoicesIssued.Should().Be(0);
        (await repo.GetStateAsync(tenant.TenantId))!.Status.Should().Be(SubscriptionStatus.Active);

        var heartbeat = await repo.GetLastLifecycleRunAsync();
        heartbeat.Should().NotBeNull();
        heartbeat!.FinishedAtUtc.Should().NotBeNull();

        // While one node holds the lock, a second node's run is skipped.
        LifecycleRunStats? inner = new(0, 0, 0, 0);
        await repo.RunExclusiveAsync(async ct =>
        {
            using var other = Scope();
            inner = await Repo(other).RunExclusiveAsync(_ => Task.FromResult(new LifecycleRunStats(1, 1, 1, 1)), Now, ct);
            return new LifecycleRunStats(0, 0, 0, 0);
        }, Now);
        inner.Should().BeNull();
    }
}
