using System.Globalization;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using static SheikhTravelSystem.Application.Features.Subscriptions.Rules.SubscriptionStatus;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

public enum ExtensionType
{
    /// <summary>The invoice stays open; full access until the new date.</summary>
    Grace,
    /// <summary>Moves paid-through and issues a zero-value credit note.</summary>
    Complimentary
}

/// <summary>
/// What each admin command and the hourly engine do to a subscription, as pure functions:
/// state in, <see cref="SubscriptionMutation"/> out, no database. The repository applies the
/// result in one transaction. Every function throws when the rules do not allow the change.
/// </summary>
public static class SubscriptionDecisions
{
    private static string Day(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    private static string Day(DateOnly? date) => date is { } d ? Day(d) : "—";

    private static SubscriptionEventDraft StatusEvent(string type, string summary, string? reason, object? data = null)
        => new(type, SubscriptionEventDraft.CategoryStatus, summary, reason, Data: data);

    // ── Start, activate ─────────────────────────────────────────────────────────────────────

    public static SubscriptionMutation StartTrial(SubscriptionState s, DateOnly today, int? trialDays, string reason)
    {
        if (s.Status != Pending) throw new InvalidSubscriptionTransitionException(s.Status, Trial);

        var days = trialDays ?? s.Rules.TrialDays;
        if (days <= 0)
            throw new SubscriptionRuleException("This plan has no trial. Activate the subscription instead.");

        var next = s with
        {
            Status = Trial,
            TrialEndsOn = today.AddDays(days),
            PaidThrough = null,
            CurrentPeriodStart = today,
            CurrentPeriodEnd = BillingCycleText.PeriodEnd(today, s.Cycle),
            AutoRenew = true,
            CancelAtPeriodEnd = false
        };
        return new(next, [StatusEvent("TrialStarted", $"Trial started, ends {Day(next.TrialEndsOn)}", reason)], StatusReason: reason);
    }

    /// <summary>Pending, Trial or Expired → Active, with a new period from today and its first invoice.</summary>
    public static SubscriptionMutation Activate(SubscriptionState s, DateOnly today, string reason)
    {
        if (s.Status is not (Pending or Trial or Expired))
            throw new InvalidSubscriptionTransitionException(s.Status, Active);

        if (s.OldestUnpaidDueOn is { } due && today > SubscriptionEvaluator.GraceEnd(due, s.Rules, s.GraceExtendedUntil))
            throw new SubscriptionRuleException(
                $"An invoice due {Day(due)} is still unpaid. Record the payment, void the invoice or extend access first.");

        var periodEnd = BillingCycleText.PeriodEnd(today, s.Cycle);
        var next = s with
        {
            Status = Active,
            TrialEndsOn = null,
            CurrentPeriodStart = today,
            CurrentPeriodEnd = periodEnd,
            AutoRenew = true,
            CancelAtPeriodEnd = false,
            IsManualHold = false,
            ManualHoldFrom = null,
            ManualHoldReason = null,
            GraceExtendedUntil = null
        };

        var invoices = next.RecurringAmount > 0
            ? new[] { RenewalInvoice(next, today, periodEnd, today) }
            : [];
        return new(next, [StatusEvent("Activated", $"Subscription activated for {Day(today)} – {Day(periodEnd)}", reason)],
            invoices, StatusReason: reason);
    }

    // ── Suspend, reactivate ─────────────────────────────────────────────────────────────────

    public static SubscriptionMutation Suspend(
        SubscriptionState s, DateOnly today, DateOnly? effectiveOn, int? keepIngestDays, string reason)
    {
        if (s.Status is Pending or Expired or Terminated)
            throw new InvalidSubscriptionTransitionException(s.Status, Suspended);
        if (s.IsManualHold && (s.ManualHoldFrom is null || s.ManualHoldFrom <= today))
            throw new SubscriptionRuleException("This subscription is already on a manual hold.");
        if (keepIngestDays is < 0 or > 365)
            throw new SubscriptionRuleException("GPS data can be kept for 0 to 365 days after suspension.");

        var holdFrom = effectiveOn is { } on && on > today ? on : (DateOnly?)null;
        var next = s with
        {
            IsManualHold = true,
            ManualHoldFrom = holdFrom,
            ManualHoldReason = reason,
            IngestDaysOverride = keepIngestDays ?? s.IngestDaysOverride
        };
        var summary = holdFrom is null
            ? "Subscription suspended (manual hold)"
            : $"Suspension scheduled for {Day(holdFrom)} (manual hold)";
        return new(next, [StatusEvent("Suspended", summary, reason, new { keepIngestDays = next.IngestDaysOverride })],
            StatusReason: reason);
    }

    /// <summary>Lifts a manual hold. What the status becomes is decided by what is owed.</summary>
    public static SubscriptionMutation Reactivate(SubscriptionState s, DateOnly today, string reason)
    {
        if (!s.IsManualHold)
            throw new SubscriptionRuleException(
                "This subscription is not on a manual hold. A suspension for non-payment ends when the payment is recorded or access is extended.");

        var next = s with { IsManualHold = false, ManualHoldFrom = null, ManualHoldReason = null, IngestDaysOverride = null };
        return new(next, [StatusEvent("Reactivated", "Manual hold lifted", reason)], StatusReason: reason);
    }

    // ── Extend ──────────────────────────────────────────────────────────────────────────────

    public static SubscriptionMutation Extend(
        SubscriptionState s, DateOnly today, ExtensionType type, DateOnly until, bool canExtendLong, string reason)
    {
        if (s.Status is Pending or Terminated)
            throw new SubscriptionRuleException($"A {s.Status.Display()} subscription cannot be extended.");
        if (until <= today)
            throw new SubscriptionRuleException("The new date must be after today.");

        var days = until.DayNumber - today.DayNumber;
        if (days > SubscriptionPermissions.ShortExtensionDays && !canExtendLong)
            throw new ForbiddenException(
                $"You may extend up to {SubscriptionPermissions.ShortExtensionDays} days. A longer extension needs a super admin.");
        if (s.IsManualHold)
            throw new SubscriptionRuleException("This subscription is on a manual hold. Reactivate it instead.");

        if (s.Status == Trial)
        {
            var trial = s with { TrialEndsOn = until };
            return new(trial, [StatusEvent("TrialExtended", $"Trial extended to {Day(until)}", reason,
                new { before = s.TrialEndsOn, after = until })], StatusReason: reason);
        }

        if (type == ExtensionType.Grace)
        {
            if (s.OldestUnpaidDueOn is null)
                throw new SubscriptionRuleException("Nothing is overdue, so there is no grace to extend. Use a complimentary period.");

            var grace = s with { GraceExtendedUntil = until };
            return new(grace, [StatusEvent("AccessExtended", $"Grace extended: full access until {Day(until)}", reason,
                new { type = "Grace", before = s.GraceExtendedUntil, after = until })], StatusReason: reason);
        }

        var creditNoteFrom = s.CurrentPeriodEnd >= today ? s.CurrentPeriodEnd.AddDays(1) : today;
        if (creditNoteFrom > until) creditNoteFrom = until;
        var complimentary = s with
        {
            TrialEndsOn = null,
            PaidThrough = Later(s.PaidThrough, until),
            CurrentPeriodEnd = until > s.CurrentPeriodEnd ? until : s.CurrentPeriodEnd,
            GraceExtendedUntil = s.OldestUnpaidDueOn is null ? s.GraceExtendedUntil : Later(s.GraceExtendedUntil, until)
        };
        var creditNote = new InvoiceDraft(
            InvoiceDraft.KindCreditNote, InvoiceDraft.SourceComplimentary, creditNoteFrom, until, today, today, 0m,
            s.CurrencyCode, [new InvoiceLine($"Complimentary access until {Day(until)}", 1, 0m, 0m)], s.PlanName,
            s.PlanVersionId, Notes: reason);
        return new(complimentary,
            [StatusEvent("AccessExtended", $"Complimentary period: paid through {Day(complimentary.PaidThrough)}", reason,
                new { type = "Complimentary", before = s.PaidThrough, after = complimentary.PaidThrough })],
            [creditNote], StatusReason: reason);
    }

    private static DateOnly Later(DateOnly? current, DateOnly candidate)
        => current is { } c && c > candidate ? c : candidate;

    // ── Change plan ─────────────────────────────────────────────────────────────────────────

    public static SubscriptionMutation ChangePlan(
        SubscriptionState s, DateOnly today, PlanVersionInfo target, BillingCycle cycle, int units,
        bool immediately, string reason)
    {
        if (s.Status == Terminated)
            throw new SubscriptionRuleException("A terminated subscription cannot change plan.");
        if (target.Status != SubscriptionPlanVersionSeed.StatusPublished)
            throw new SubscriptionRuleException("Only a published plan version can be assigned.");
        if (!target.Offers(cycle))
            throw new SubscriptionRuleException($"{target.PlanName} v{target.Version} is not offered on a {cycle} cycle.");
        // A flat plan without GPS is not counted in vehicles, so neither rule applies to it.
        var countsVehicles = !target.IsFlat || target.IncludesGps;
        if (countsVehicles && units < target.MinUnits)
            throw new SubscriptionRuleException($"{target.PlanName} needs at least {target.MinUnits} vehicles.");
        if (countsVehicles && units < s.UnitsInUse)
            throw new SubscriptionRuleException(
                $"{s.UnitsInUse} vehicles are in use. Licensed units cannot go below that.");
        if (!string.Equals(target.CurrencyCode, s.CurrencyCode, StringComparison.OrdinalIgnoreCase) && s.Outstanding > 0)
            throw new SubscriptionRuleException(
                $"The plan is priced in {target.CurrencyCode} but {s.CurrencyCode} is still owed. Settle the open invoices before changing currency.");

        var sameAsNow = s.PlanVersionId == target.Id && s.Cycle == cycle && s.LicensedUnits == units;
        if (sameAsNow && s.PendingPlanVersionId is null)
            throw new SubscriptionRuleException("The subscription is already on this plan, cycle and unit count.");

        var newPeriodAmount = target.PeriodAmount(units, cycle);
        var addOns = CarryAddOns(s, target)
            ?? throw new SubscriptionRuleException(
                $"{target.PlanName} is priced in {target.CurrencyCode} and has no price for every paid module of this company. End those modules first.");
        var inPaidPeriod = s.Status is Active or PastDue or Restricted or Cancelled && today <= s.CurrentPeriodEnd;

        if (!immediately && inPaidPeriod)
        {
            var scheduled = s with { PendingPlanVersionId = target.Id, PendingCycle = cycle, PendingUnits = units };
            return new(scheduled,
                [new SubscriptionEventDraft("PlanChangeScheduled", SubscriptionEventDraft.CategoryPlan,
                    $"Plan change to {target.PlanName} v{target.Version} ({target.TermsText(units, cycle)}) at renewal on {Day(s.CurrentPeriodEnd.AddDays(1))}",
                    reason)]);
        }

        var next = s with
        {
            PlanVersionId = target.Id,
            PlanCode = target.PlanCode,
            PlanName = target.PlanName,
            PlanVersion = target.Version,
            PricingModel = target.PricingModel,
            CurrencyCode = target.CurrencyCode,
            UnitPrice = target.UnitPriceMonthly,
            UnitPriceYearly = target.PriceYearly,
            MinUnits = target.MinUnits,
            LicensedUnits = units,
            Cycle = cycle,
            QuarterlyDiscountPct = target.QuarterlyDiscountPct,
            YearlyDiscountPct = target.YearlyDiscountPct,
            AddOns = addOns,
            PendingPlanVersionId = null,
            PendingCycle = null,
            PendingUnits = null
        };

        var invoices = new List<InvoiceDraft>();
        object? money = null;
        if (inPaidPeriod)
        {
            decimal credit, charge;
            int daysLeft, daysInPeriod;
            var addOnLines = new List<InvoiceLine>();
            if (cycle == s.Cycle)
            {
                var quote = SubscriptionPricing.QuoteImmediateChange(
                    s.CurrentPeriodStart, s.CurrentPeriodEnd, today, s.PlanAmount, newPeriodAmount, s.CurrencyCode);
                (credit, charge, daysLeft, daysInPeriod) = (quote.CreditUnused, quote.ChargeNew, quote.DaysLeft, quote.DaysInPeriod);

                // A paid module the new plan includes is credited for the days left; the others run on unchanged.
                foreach (var gone in s.AddOns.Where(a => !addOns.Any(n => SameModule(n, a))))
                    addOnLines.Add(CreditLine(s, gone, today));
            }
            else
            {
                // A new cycle starts a new period today: the unused part of the old one is credited in full.
                var quote = SubscriptionPricing.QuoteImmediateChange(
                    s.CurrentPeriodStart, s.CurrentPeriodEnd, today, s.PlanAmount, 0m, s.CurrencyCode);
                (credit, charge, daysLeft, daysInPeriod) = (quote.CreditUnused, newPeriodAmount, quote.DaysLeft, quote.DaysInPeriod);
                next = next with { CurrentPeriodStart = today, CurrentPeriodEnd = BillingCycleText.PeriodEnd(today, cycle) };

                addOnLines.AddRange(s.AddOns.Select(a => CreditLine(s, a, today)));
                addOnLines.AddRange(next.AddOns.Where(a => a.Renews).Select(a => AddOnLine(next, a, today, next.CurrentPeriodEnd)));
            }

            var net = charge - credit + addOnLines.Sum(l => l.Amount);
            money = new { credit, charge, net, daysLeft, daysInPeriod, paidModules = addOnLines.Sum(l => l.Amount) };
            var unitsText = target.IsFlat ? string.Empty : $" ({units} units)";
            InvoiceLine[] lines =
            [
                new InvoiceLine($"Credit — unused {s.PlanName} ({daysLeft} of {daysInPeriod} days)", 1, -credit, -credit),
                new InvoiceLine($"{target.PlanName} for {Day(today)} – {Day(next.CurrentPeriodEnd)}{unitsText}", 1, charge, charge),
                ..addOnLines
            ];

            if (net > 0)
            {
                invoices.Add(new InvoiceDraft(
                    InvoiceDraft.KindInvoice, InvoiceDraft.SourcePlanChange, today, next.CurrentPeriodEnd, today, today, net,
                    next.CurrencyCode, lines, target.PlanName, target.Id, units, target.UnitPriceMonthly,
                    "Plan change, prorated by day. Due on receipt."));
            }
            else if (net < 0)
            {
                invoices.Add(new InvoiceDraft(
                    InvoiceDraft.KindCreditNote, InvoiceDraft.SourcePlanChange, today, next.CurrentPeriodEnd, today, today, -net,
                    next.CurrencyCode, lines, target.PlanName, target.Id, units, target.UnitPriceMonthly,
                    "Plan change, prorated by day. Credit for the unused part of the previous plan."));
            }
        }

        var planEvent = new SubscriptionEventDraft("PlanChanged", SubscriptionEventDraft.CategoryPlan,
            $"Plan changed: {s.PlanName} v{s.PlanVersion} ({PlanVersionInfo.TermsText(s.PricingModel, s.LicensedUnits, s.Cycle)}) → {target.PlanName} v{target.Version} ({target.TermsText(units, cycle)})",
            reason,
            Data: new
            {
                before = new { s.PlanCode, s.PlanVersion, units = s.LicensedUnits, cycle = s.Cycle.ToString(), amount = s.RecurringAmount },
                after = new { target.PlanCode, planVersion = target.Version, units, cycle = cycle.ToString(), amount = newPeriodAmount },
                money
            });
        return new(next, [planEvent], invoices, SyncModules: true, StatusReason: reason);
    }

    private static bool SameModule(SubscriptionAddOn a, SubscriptionAddOn b)
        => string.Equals(a.ModuleCode, b.ModuleCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The paid modules that go along to another plan. One the plan includes is no longer paid for;
    /// the others keep the price the company bought them at, or take the plan's price when the
    /// currency changes. Null = the plan's currency has no price for one of them.
    /// </summary>
    private static IReadOnlyList<SubscriptionAddOn>? CarryAddOns(SubscriptionState s, PlanVersionInfo target)
    {
        if (s.AddOns.Count == 0) return s.AddOns;

        var sameCurrency = string.Equals(target.CurrencyCode, s.CurrencyCode, StringComparison.OrdinalIgnoreCase);
        var carried = new List<SubscriptionAddOn>();
        foreach (var addOn in s.AddOns)
        {
            if (target.Modules.Contains(addOn.ModuleCode, StringComparer.OrdinalIgnoreCase)) continue;
            if (sameCurrency) { carried.Add(addOn); continue; }
            if (!addOn.Renews) continue; // it ends with the period that is being replaced
            if (target.AddOnPrice(addOn.ModuleCode) is not { } price) return null;
            carried.Add(addOn with { PriceMonthly = price.PriceMonthly, PriceYearly = price.PriceYearly });
        }

        return carried.Count == s.AddOns.Count && sameCurrency ? s.AddOns : carried;
    }

    private static decimal Unused(SubscriptionState s, decimal periodAmount, DateOnly today)
        => SubscriptionPricing.QuoteImmediateChange(
            s.CurrentPeriodStart, s.CurrentPeriodEnd, today, periodAmount, 0m, s.CurrencyCode).CreditUnused;

    private static InvoiceLine CreditLine(SubscriptionState s, SubscriptionAddOn addOn, DateOnly today)
    {
        var credit = Unused(s, s.AddOnAmount(addOn), today);
        return new InvoiceLine($"Credit — unused {SubscriptionLabels.Module(addOn.ModuleCode)}", 1, -credit, -credit);
    }

    private static InvoiceLine AddOnLine(SubscriptionState s, SubscriptionAddOn addOn, DateOnly from, DateOnly to)
    {
        var amount = s.AddOnAmount(addOn);
        return new InvoiceLine($"{SubscriptionLabels.Module(addOn.ModuleCode)} — {Day(from)} – {Day(to)}", 1, amount, amount);
    }

    // ── Paid modules ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Adds a module the plan sells for its own price. It works from today and shares the
    /// subscription's renewal date: the days left of a paid period are invoiced now, and it is a
    /// line of its own on every renewal invoice after that. Nothing is invoiced during a trial.
    /// </summary>
    public static SubscriptionMutation AddPaidModule(
        SubscriptionState s, DateOnly today, PlanVersionInfo plan, string moduleCode, string reason)
    {
        var code = moduleCode.Trim().ToUpperInvariant();
        var name = SubscriptionLabels.Module(code);

        if (s.Status is not (Pending or Trial or Active or PastDue))
            throw new SubscriptionRuleException($"A module cannot be added while the subscription is {s.Status.Display()}.");
        if (s.CancelAtPeriodEnd)
            throw new SubscriptionRuleException("This subscription ends with the current period. Undo the cancellation first.");
        if (s.PendingPlanVersionId is not null)
            throw new SubscriptionRuleException("A plan change is waiting for the renewal. Add the module after it.");
        if (plan.Modules.Contains(code, StringComparer.OrdinalIgnoreCase))
            throw new SubscriptionRuleException($"{name} is already part of the {plan.PlanName} plan.");

        var existing = s.AddOns.FirstOrDefault(a => string.Equals(a.ModuleCode, code, StringComparison.OrdinalIgnoreCase));
        if (existing is { Renews: true })
            throw new SubscriptionRuleException($"{name} is already a paid module of this company.");

        if (plan.AddOnPrice(code) is not { } price)
            throw new SubscriptionRuleException($"{plan.PlanName} v{plan.Version} has no price for {name}. Set one in the plan editor first.");
        if (!string.Equals(plan.CurrencyCode, s.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            throw new SubscriptionRuleException(
                $"{name} is priced in {plan.CurrencyCode} but this subscription is billed in {s.CurrencyCode}.");

        // Still paid for until the period ends: it simply renews again.
        var resumed = existing is not null;
        var addOn = resumed
            ? existing! with { EndsOn = null }
            : new SubscriptionAddOn(code, price.PriceMonthly, price.PriceYearly, today);
        var next = s with { AddOns = [..s.AddOns.Where(a => !ReferenceEquals(a, existing)), addOn] };

        var lines = new List<InvoiceLine>();
        if (s.Status is Active or PastDue)
        {
            if (!resumed)
            {
                var amount = Unused(s, s.AddOnAmount(addOn), today);
                if (amount > 0)
                    lines.Add(new InvoiceLine($"{name} for {Day(today)} – {Day(s.CurrentPeriodEnd)}", 1, amount, amount));
            }

            // The next period's invoice went out without this module, so its share is invoiced here.
            if (s.NextPeriodInvoiced && s.AddOnAmount(addOn) > 0)
            {
                var start = s.CurrentPeriodEnd.AddDays(1);
                lines.Add(AddOnLine(s, addOn, start, BillingCycleText.PeriodEnd(start, s.Cycle)));
            }
        }

        var total = lines.Sum(l => l.Amount);
        InvoiceDraft[] invoices = total > 0
            ?
            [
                new InvoiceDraft(
                    InvoiceDraft.KindInvoice, InvoiceDraft.SourcePlanChange, today, s.CurrentPeriodEnd, today, today, total,
                    s.CurrencyCode, lines, s.PlanName, s.PlanVersionId, Notes: $"{name} added. Due on receipt.")
            ]
            : [];

        return new(next,
            [new SubscriptionEventDraft("PaidModuleAdded", SubscriptionEventDraft.CategoryPlan,
                resumed
                    ? $"{name} renews again with the subscription"
                    : $"{name} added as a paid module: {SubscriptionBannerBuilder.Money(s.AddOnAmount(addOn), s.CurrencyCode)} per {s.Cycle} period",
                reason, Data: new { module = code, addOn.PriceMonthly, addOn.PriceYearly, s.CurrencyCode, invoicedNow = total })],
            invoices, SyncModules: true, StatusReason: reason);
    }

    /// <summary>
    /// Ends a paid module with the period that is already paid for. During a trial, or before the
    /// subscription starts, nothing was paid and it ends today.
    /// </summary>
    public static SubscriptionMutation EndPaidModule(SubscriptionState s, DateOnly today, string moduleCode, string reason)
    {
        var addOn = s.AddOns.FirstOrDefault(a => string.Equals(a.ModuleCode, moduleCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? throw new SubscriptionRuleException($"{SubscriptionLabels.Module(moduleCode)} is not a paid module of this company.");
        var name = SubscriptionLabels.Module(addOn.ModuleCode);
        if (!addOn.Renews)
            throw new SubscriptionRuleException($"{name} already ends on {Day(addOn.EndsOn)}.");

        var others = s.AddOns.Where(a => !ReferenceEquals(a, addOn));
        var paidPeriod = s.Status is Active or PastDue or Restricted or Suspended or Cancelled && today <= s.CurrentPeriodEnd;
        if (!paidPeriod)
        {
            return new(s with { AddOns = [..others] },
                [new SubscriptionEventDraft("PaidModuleEnded", SubscriptionEventDraft.CategoryPlan, $"{name} ended today", reason,
                    Data: new { module = addOn.ModuleCode })],
                SyncModules: true, StatusReason: reason);
        }

        var next = s with { AddOns = [..others, addOn with { EndsOn = s.CurrentPeriodEnd }] };
        InvoiceDraft[] invoices = [];
        if (s.NextPeriodInvoiced && s.AddOnAmount(addOn) is > 0 and var amount)
        {
            // The next period is already invoiced with this module on it: give that part back.
            var start = s.CurrentPeriodEnd.AddDays(1);
            var end = BillingCycleText.PeriodEnd(start, s.Cycle);
            invoices =
            [
                new InvoiceDraft(
                    InvoiceDraft.KindCreditNote, InvoiceDraft.SourcePlanChange, start, end, today, today, amount, s.CurrencyCode,
                    [new InvoiceLine($"Credit — {name}, {Day(start)} – {Day(end)}", 1, -amount, -amount)],
                    s.PlanName, s.PlanVersionId, Notes: $"{name} ends on {Day(s.CurrentPeriodEnd)}.")
            ];
        }

        return new(next,
            [new SubscriptionEventDraft("PaidModuleEnding", SubscriptionEventDraft.CategoryPlan,
                $"{name} ends with the current period on {Day(s.CurrentPeriodEnd)}", reason,
                Data: new { module = addOn.ModuleCode, endsOn = s.CurrentPeriodEnd })],
            invoices, StatusReason: reason);
    }

    /// <summary>The plan change stored for the next renewal, applied when the period rolls.</summary>
    public static SubscriptionState ApplyPendingChange(SubscriptionState s, PlanVersionInfo? pending)
    {
        if (pending is null || s.PendingPlanVersionId != pending.Id) return s;
        return s with
        {
            PlanVersionId = pending.Id,
            PlanCode = pending.PlanCode,
            PlanName = pending.PlanName,
            PlanVersion = pending.Version,
            PricingModel = pending.PricingModel,
            CurrencyCode = pending.CurrencyCode,
            UnitPrice = pending.UnitPriceMonthly,
            UnitPriceYearly = pending.PriceYearly,
            MinUnits = pending.MinUnits,
            LicensedUnits = Math.Max(s.PendingUnits ?? s.LicensedUnits, pending.MinUnits),
            Cycle = s.PendingCycle ?? s.Cycle,
            QuarterlyDiscountPct = pending.QuarterlyDiscountPct,
            YearlyDiscountPct = pending.YearlyDiscountPct,
            // Checked when the change was scheduled; a module without a price in the new currency stops here.
            AddOns = CarryAddOns(s, pending)
                     ?? [..s.AddOns.Where(a => pending.AddOnPrice(a.ModuleCode) is not null)
                         .Select(a => a with
                         {
                             PriceMonthly = pending.AddOnPrice(a.ModuleCode)!.PriceMonthly,
                             PriceYearly = pending.AddOnPrice(a.ModuleCode)!.PriceYearly
                         })],
            PendingPlanVersionId = null,
            PendingCycle = null,
            PendingUnits = null
        };
    }

    // ── Cancel, auto-renew, terminate ───────────────────────────────────────────────────────

    public static SubscriptionMutation CancelAtPeriodEnd(SubscriptionState s, DateOnly today, string reason)
    {
        if (s.Status is not (Trial or Active or PastDue or Restricted))
            throw new InvalidSubscriptionTransitionException(s.Status, Cancelled);
        if (s.CancelAtPeriodEnd)
            throw new SubscriptionRuleException("This subscription is already set to end with the current period.");

        var next = s with { CancelAtPeriodEnd = true, AutoRenew = false, PendingPlanVersionId = null, PendingCycle = null, PendingUnits = null };
        return new(next, [StatusEvent("CancelRequested", $"Cancel at period end: ends {Day(s.CurrentPeriodEnd)}", reason)],
            StatusReason: reason);
    }

    public static SubscriptionMutation UndoCancel(SubscriptionState s, DateOnly today, string reason)
    {
        if (!s.CancelAtPeriodEnd)
            throw new SubscriptionRuleException("This subscription is not set to cancel.");
        if (today > s.CurrentPeriodEnd)
            throw new SubscriptionRuleException("The period has already ended. Renew the subscription instead.");

        var next = s with { CancelAtPeriodEnd = false, AutoRenew = true };
        return new(next, [StatusEvent("CancelUndone", "Cancellation undone; the subscription renews as before", reason)],
            StatusReason: reason);
    }

    public static SubscriptionMutation SetAutoRenew(SubscriptionState s, bool autoRenew, string reason)
    {
        if (s.Status is Expired or Terminated or Cancelled)
            throw new SubscriptionRuleException($"Auto-renew cannot be changed while the subscription is {s.Status.Display()}.");
        if (s.AutoRenew == autoRenew)
            throw new SubscriptionRuleException($"Auto-renew is already {(autoRenew ? "on" : "off")}.");

        var next = s with { AutoRenew = autoRenew };
        return new(next, [new SubscriptionEventDraft("AutoRenewChanged", SubscriptionEventDraft.CategoryPlan,
            $"Auto-renew switched {(autoRenew ? "on" : "off")}", reason)]);
    }

    /// <summary>
    /// Terminate needs two people: the first call records the request, the second call, by
    /// someone else, carries it out. Data is not deleted here.
    /// </summary>
    public static SubscriptionMutation Terminate(
        SubscriptionState s, DateOnly today, DateTime utcNow, int actorUserId, string confirmCode, string reason)
    {
        if (!SubscriptionStateMachine.CanMove(s.Status, Terminated) || s.Status == Terminated)
            throw new InvalidSubscriptionTransitionException(s.Status, Terminated);

        var expected = string.IsNullOrWhiteSpace(s.TenantCode) ? s.TenantId.ToString(CultureInfo.InvariantCulture) : s.TenantCode.Trim();
        if (!string.Equals(confirmCode?.Trim(), expected, StringComparison.OrdinalIgnoreCase))
            throw new SubscriptionRuleException($"Type {expected} to confirm.");

        if (s.Status is Suspended or Expired && s.Timeline(today).TerminationEligibleOn is { } eligible && today < eligible)
            throw new SubscriptionRuleException(
                $"The retention period ends on {Day(eligible)}. The subscription can be terminated from that day.");

        if (s.TerminationRequestedByUserId is null)
        {
            var requested = s with
            {
                TerminationRequestedByUserId = actorUserId,
                TerminationRequestedAtUtc = utcNow,
                TerminationReason = reason
            };
            return new(requested, [StatusEvent("TerminationRequested", "Termination requested; waiting for a second approver", reason)]);
        }

        if (s.TerminationRequestedByUserId == actorUserId)
            throw new SubscriptionRuleException("A second approver must confirm the termination. You requested it.");

        var next = s with
        {
            Status = Terminated,
            AutoRenew = false,
            TerminationRequestedByUserId = null,
            TerminationRequestedAtUtc = null,
            PendingPlanVersionId = null,
            PendingCycle = null,
            PendingUnits = null
        };
        return new(next, [StatusEvent("Terminated", "Subscription terminated", reason,
            new { requestedBy = s.TerminationRequestedByUserId, s.TerminationReason })],
            ReleaseDevices: true, StatusReason: reason);
    }

    public static SubscriptionMutation CancelTerminationRequest(SubscriptionState s, string reason)
    {
        if (s.TerminationRequestedByUserId is null)
            throw new SubscriptionRuleException("No termination is waiting for approval.");

        var next = s with { TerminationRequestedByUserId = null, TerminationRequestedAtUtc = null, TerminationReason = null };
        return new(next, [StatusEvent("TerminationRejected", "Termination request rejected", reason)]);
    }

    // ── The hourly engine ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// One engine pass over one subscription: roll the period on renewal (applying a scheduled
    /// plan change), and raise the next invoice when its lead time is reached. Returns null when
    /// nothing has to change; the status itself is evaluated by the repository afterwards.
    /// </summary>
    public static SubscriptionMutation? Tick(SubscriptionState s, DateOnly today, PlanVersionInfo? pendingPlan)
    {
        if (!Renews(s)) return null;

        var next = s;
        var events = new List<SubscriptionEventDraft>();
        var invoices = new List<InvoiceDraft>();
        var syncModules = false;

        // Renewal: the period that ended yesterday is followed by the next one.
        var guard = 0;
        while (today > next.CurrentPeriodEnd && guard++ < 36)
        {
            var hadPending = next.PendingPlanVersionId is not null;
            next = ApplyPendingChange(next, pendingPlan);
            if (hadPending && next.PendingPlanVersionId is null)
            {
                syncModules = true;
                events.Add(new SubscriptionEventDraft("PlanChanged", SubscriptionEventDraft.CategoryPlan,
                    $"Scheduled plan change applied: {next.PlanName} v{next.PlanVersion} ({PlanVersionInfo.TermsText(next.PricingModel, next.LicensedUnits, next.Cycle)})",
                    "Applied at renewal"));
            }

            var start = next.CurrentPeriodEnd.AddDays(1);
            var end = BillingCycleText.PeriodEnd(start, next.Cycle);
            next = next with { CurrentPeriodStart = start, CurrentPeriodEnd = end };
            if (next.AddOns.Any(a => a.EndsOn < start))
            {
                syncModules = true;
                foreach (var ended in next.AddOns.Where(a => a.EndsOn < start))
                    events.Add(new SubscriptionEventDraft("PaidModuleEnded", SubscriptionEventDraft.CategoryPlan,
                        $"{SubscriptionLabels.Module(ended.ModuleCode)} ended on {Day(ended.EndsOn)}", "Ended with its last paid period"));
                next = next with { AddOns = [..next.AddOns.Where(a => a.EndsOn is null || a.EndsOn >= start)] };
            }

            events.Add(new SubscriptionEventDraft("Renewed", SubscriptionEventDraft.CategoryPlan,
                $"Renewed for {Day(start)} – {Day(end)}", "Period rolled forward"));

            // Normally raised a week earlier; raised now if the engine was not running then.
            if (next.RecurringAmount > 0)
                invoices.Add(RenewalInvoice(next, start, end, today));
        }

        // Next invoice = current period end − lead days.
        var issueOn = next.CurrentPeriodEnd.AddDays(-next.Rules.InvoiceLeadDays);
        if (today >= issueOn && today <= next.CurrentPeriodEnd)
        {
            var upcoming = ApplyPendingChange(next, pendingPlan);
            var start = next.CurrentPeriodEnd.AddDays(1);
            var end = BillingCycleText.PeriodEnd(start, upcoming.Cycle);
            if (upcoming.RecurringAmount > 0)
                invoices.Add(RenewalInvoice(upcoming, start, end, today));
        }

        return events.Count == 0 && invoices.Count == 0
            ? null
            : new SubscriptionMutation(next, events, invoices, syncModules, StatusReason: "Lifecycle rule");
    }

    /// <summary>A subscription renews while it delivers service, auto-renew is on and nobody stopped it.</summary>
    public static bool Renews(SubscriptionState s)
        => s.AutoRenew && !s.CancelAtPeriodEnd && !s.IsManualHold
           && s.Status is Active or PastDue or Restricted;

    public static InvoiceDraft RenewalInvoice(SubscriptionState s, DateOnly periodStart, DateOnly periodEnd, DateOnly issuedOn)
    {
        var amount = s.PlanAmount;
        var flat = s.PricingModel == SubscriptionPlanVersionSeed.PricingFlat;
        var quantity = flat ? 1 : s.LicensedUnits;
        var unitForCycle = quantity == 0 ? 0m : Math.Round(amount / quantity, 2, MidpointRounding.AwayFromZero);
        var description = flat
            ? $"{s.PlanName} — {Day(periodStart)} – {Day(periodEnd)}"
            : $"{s.PlanName} — {quantity} vehicles, {Day(periodStart)} – {Day(periodEnd)}";

        // One invoice per company and period: the plan, then a line for each paid module.
        return new InvoiceDraft(
            InvoiceDraft.KindInvoice, InvoiceDraft.SourceRenewal, periodStart, periodEnd, issuedOn,
            issuedOn.AddDays(s.Rules.PaymentTermsDays), s.RecurringAmount, s.CurrencyCode,
            [
                new InvoiceLine(description, quantity, unitForCycle, amount),
                ..s.AddOns.Where(a => a.Renews).Select(a => AddOnLine(s, a, periodStart, periodEnd))
            ],
            s.PlanName, s.PlanVersionId, s.LicensedUnits, s.UnitPrice);
    }

    // ── Notices ─────────────────────────────────────────────────────────────────────────────

    /// <param name="Code">Stable code of the notice, also the template key.</param>
    /// <param name="DedupeKey">One notice per key per tenant, ever: the engine may run many times a day.</param>
    public sealed record Notice(string Code, string DedupeKey, string Title, string Message, bool Urgent);

    /// <summary>
    /// The notices due today for one subscription (design, dunning timeline): reminders before
    /// the due date, past due on day 1, restricted, 48 hours before suspension, suspended,
    /// and the trial ending.
    /// </summary>
    public static IReadOnlyList<Notice> NoticesDue(
        SubscriptionState s, DateOnly today, string? invoiceNumber, decimal invoiceBalance, DateOnly? invoiceDueOn,
        bool hasGps = true)
    {
        var notices = new List<Notice>();
        var money = SubscriptionBannerBuilder.Money(invoiceBalance > 0 ? invoiceBalance : s.Outstanding, s.CurrencyCode);
        var timeline = s.Timeline(today);

        if (s.Status == Trial && s.TrialEndsOn is { } trialEnd)
        {
            var left = trialEnd.DayNumber - today.DayNumber;
            if (left is 3 or 0)
                notices.Add(new("subscription_trial_ending", $"trial-{trialEnd:yyyyMMdd}-{left}",
                    left == 0 ? "Your trial ends today" : "Your trial ends in 3 days",
                    $"Your SheikhGo Nexus trial ends on {Day(trialEnd)}. Choose a plan to keep {(hasGps ? "tracking" : "working")} without interruption.",
                    left == 0));
        }

        if (invoiceDueOn is { } due && invoiceNumber is not null && s.Status is Active or Cancelled)
        {
            var offset = today.DayNumber - due.DayNumber; // negative before the due date
            if (offset <= 0 && s.Rules.ReminderDays.Contains(offset))
                notices.Add(new("subscription_invoice_reminder", $"reminder-{invoiceNumber}-{offset}",
                    offset == 0 ? $"Invoice {invoiceNumber} is due today" : $"Invoice {invoiceNumber} is due in {-offset} days",
                    $"Invoice {invoiceNumber} for {money} is due on {Day(due)}.", offset == 0));
        }

        if (s.Status == PastDue && timeline.ReadOnlyFrom is { } readOnlyFrom && invoiceNumber is not null)
            notices.Add(new("subscription_past_due", $"pastdue-{invoiceNumber}",
                "Subscription payment overdue",
                $"Invoice {invoiceNumber} for {money} is overdue. Your account becomes read-only on {Day(readOnlyFrom)}.", true));

        if (s.Status == Restricted && timeline.SuspendsOn is { } suspendsOn)
        {
            notices.Add(new("subscription_restricted", $"restricted-{timeline.ReadOnlyFrom:yyyyMMdd}",
                "Your account is now read-only",
                $"Your account is read-only because {money} is overdue. {(hasGps ? "Live map and vehicle records still work" : "You can still open your records")}. Service will be suspended on {Day(suspendsOn)}.",
                true));

            if (suspendsOn.DayNumber - today.DayNumber <= 2)
                notices.Add(new("subscription_suspension_soon", $"final-{suspendsOn:yyyyMMdd}",
                    "Final notice: suspension in 48 hours",
                    $"Service will be suspended on {Day(suspendsOn)}. Settle {money} or contact billing to keep access.", true));
        }

        if (s.Status == Suspended)
            notices.Add(new("subscription_suspended", $"suspended-{s.StatusChangedOn:yyyyMMdd}",
                "Your account is paused",
                s.IsManualHold
                    ? "Your SheikhGo Nexus account has been paused. Contact billing to restore access."
                    : $"Your account is paused because {money} is unpaid. {(hasGps ? "Your vehicles are still being tracked and no data is lost" : "No data is lost")}. Sign in to download the invoice.",
                true));

        return notices;
    }
}
