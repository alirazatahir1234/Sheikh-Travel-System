using System.Globalization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using static SheikhTravelSystem.Application.Features.Subscriptions.Rules.SubscriptionStatus;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Turns stored subscriptions into what the screens show. Pure: every number on the
/// Subscriptions overview, the tenant page and the consequence previews comes from here, from
/// the same rules the engine uses, so two screens cannot show two different answers.
/// </summary>
public static class SubscriptionViewBuilder
{
    public static readonly TimeSpan LifecycleRunOverdueAfter = TimeSpan.FromHours(3);

    private static string Day(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    private static string Short(DateOnly date, DateOnly today) => SubscriptionBannerBuilder.Day(date, today);
    private static string Money(decimal amount, string currency) => SubscriptionBannerBuilder.Money(amount, currency);

    // ── S1 ──────────────────────────────────────────────────────────────────────────────────

    public static SubscriptionListRowDto Row(SubscriptionState s, DateOnly today)
    {
        var timeline = s.Timeline(today);
        string label;
        DateOnly? date;
        string? hint;
        var urgent = false;
        string? action;

        switch (s.Status)
        {
            case Restricted:
                (label, date, hint, urgent, action) = ("Suspends", timeline.SuspendsOn, DueHint(s, today), true, "RecordPayment");
                break;
            case PastDue:
                (label, date, hint, urgent, action) = ("Read-only", timeline.ReadOnlyFrom, DueHint(s, today), true, "Remind");
                break;
            case Trial:
                (label, date, hint, action) = ("Trial ends", s.TrialEndsOn, null, "Convert");
                break;
            case Cancelled:
                (label, date, hint, action) = ("Ends", s.CurrentPeriodEnd, "cancel at period end", "UndoCancel");
                break;
            case Suspended when s.IsManualHold:
                (label, date, hint, action) = ("Manual hold", null, s.ManualHoldReason, "Reactivate");
                break;
            case Suspended:
                (label, date, hint, action) = ("Suspended", s.StatusChangedOn,
                    timeline.IngestStopsOn is { } stops ? $"GPS data until {Short(stops, today)}" : null, "RecordPayment");
                break;
            case Expired:
                (label, date, hint, action) = ("Retention ends", timeline.TerminationEligibleOn,
                    $"expired {Short(s.StatusChangedOn, today)}", "Renew");
                break;
            case Pending:
                (label, date, hint, action) = ("Created", s.StatusChangedOn, null, "StartTrial");
                break;
            case Terminated:
                (label, date, hint, action) = ("Terminated", s.StatusChangedOn, null, null);
                break;
            default:
                if (timeline.NextInvoiceOn is { } next)
                    (label, date, hint) = ("Next invoice", next, $"period ends {Short(s.CurrentPeriodEnd, today)}");
                else
                    (label, date, hint) = ("Period ends", s.CurrentPeriodEnd, s.AutoRenew ? null : "renew off");
                action = null;
                break;
        }

        var overLimit = s.CountedUnits > s.LicensedUnits;
        var needsAction = s.Status is Restricted or PastDue
                          || (s.Status == Trial && s.TrialEndsOn is { } trialEnd && trialEnd.DayNumber - today.DayNumber <= 7)
                          || overLimit;

        return new SubscriptionListRowDto(
            s.TenantId, s.TenantName, s.TenantCode, s.PlanCode, s.PlanName, s.PlanVersion, s.Cycle, s.AutoRenew,
            s.Status, s.IsManualHold, s.ManualHoldReason, s.CountedUnits, s.LicensedUnits,
            label, date, hint, urgent, s.Outstanding,
            s.Status.CountsTowardsMrr() ? s.MonthlyRecurring : 0m, s.CurrencyCode,
            timeline.SuspendsOn, overLimit, needsAction, action);
    }

    private static string? DueHint(SubscriptionState s, DateOnly today)
        => s.OldestUnpaidDueOn is { } due ? $"due {Short(due, today)}" : null;

    private static IReadOnlyList<CurrencyAmountDto> ByCurrency(IEnumerable<(string Currency, decimal Amount)> amounts)
        => amounts
            .Where(a => a.Amount != 0)
            .GroupBy(a => a.Currency, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CurrencyAmountDto(g.Key.ToUpperInvariant(), g.Sum(a => a.Amount)))
            .OrderByDescending(a => a.Amount)
            .ToList();

    /// <summary>Per-currency totals of reporting figures, rounded once on the total (MRR, ARR).</summary>
    private static IReadOnlyList<CurrencyAmountDto> ReportingByCurrency(IEnumerable<(string Currency, decimal Amount)> amounts)
        => ByCurrency(amounts)
            .Select(a => a with { Amount = SubscriptionPricing.ReportingTotal(a.Amount) })
            .ToList();

    /// <summary>The first day of this month in Pakistan time, and that moment in UTC: the "this month" of revenue cards.</summary>
    public static (DateOnly MonthStart, DateTime MonthStartUtc) RevenueMonth(DateTimeOffset utcNow)
    {
        var today = SubscriptionClock.Today(utcNow, SubscriptionClock.DefaultTimeZoneId);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var local = monthStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return (monthStart, TimeZoneInfo.ConvertTimeToUtc(local, SubscriptionClock.Zone(SubscriptionClock.DefaultTimeZoneId)));
    }

    public static SubscriptionKpisDto Kpis(
        IReadOnlyList<SubscriptionState> states, DateTimeOffset utcNow, LifecycleRunInfo? lastRun,
        IReadOnlyList<CollectedTotal>? collected = null)
    {
        var recurring = states.Where(s => s.Status.CountsTowardsMrr()).ToList();
        int Count(SubscriptionStatus status) => states.Count(s => s.Status == status);

        var expiredRetention = states
            .Where(s => s.Status == Expired)
            .Select(s => s.Timeline(s.Today(utcNow)).TerminationEligibleOn is { } eligible
                ? eligible.DayNumber - s.Today(utcNow).DayNumber
                : (int?)null)
            .Where(d => d is not null)
            .Select(d => Math.Max(0, d!.Value))
            .DefaultIfEmpty(-1)
            .Min();

        var lastRunAt = lastRun?.FinishedAtUtc ?? lastRun?.StartedAtUtc;
        return new SubscriptionKpisDto(
            Total: states.Count,
            Pending: Count(Pending),
            Trial: Count(Trial),
            Active: Count(Active),
            PastDue: Count(PastDue),
            Restricted: Count(Restricted),
            Suspended: Count(Suspended),
            Cancelled: Count(Cancelled),
            Expired: Count(Expired),
            Terminated: Count(Terminated),
            TrialsEndingWithin7Days: states.Count(s =>
                s.Status == Trial && s.TrialEndsOn is { } end && end.DayNumber - s.Today(utcNow).DayNumber <= 7),
            ManualHolds: states.Count(s => s.Status == Suspended && s.IsManualHold),
            ExpiredRetentionDaysLeft: expiredRetention < 0 ? null : expiredRetention,
            PastDueOutstanding: ByCurrency(states.Where(s => s.Status == PastDue).Select(s => (s.CurrencyCode, s.Outstanding))),
            RestrictedOutstanding: ByCurrency(states.Where(s => s.Status == Restricted).Select(s => (s.CurrencyCode, s.Outstanding))),
            // Added unrounded and rounded once: ten companies at 17,000 a year = 14,166.67, not 14,166.70.
            Mrr: ReportingByCurrency(recurring.Select(s => (s.CurrencyCode, SubscriptionPricing.MonthlyShare(s.RecurringAmount, s.Cycle)))),
            Outstanding: ByCurrency(states.Select(s => (s.CurrencyCode, s.Outstanding))),
            TenantsWithOutstanding: states.Count(s => s.Outstanding > 0),
            SuspendingWithin7Days: states.Count(s =>
                s.Status is PastDue or Restricted
                && s.Timeline(s.Today(utcNow)).SuspendsOn is { } on && on.DayNumber - s.Today(utcNow).DayNumber <= 7),
            OverLimit: states.Count(s => s.CountedUnits > s.LicensedUnits),
            LastLifecycleRunUtc: lastRunAt,
            LifecycleRunOverdue: lastRunAt is null || utcNow.UtcDateTime - lastRunAt.Value > LifecycleRunOverdueAfter)
        {
            Arr = ReportingByCurrency(recurring.Select(s => (s.CurrencyCode, SubscriptionPricing.YearlyShare(s.RecurringAmount, s.Cycle)))),
            CollectedThisMonth = ByCurrency((collected ?? []).Select(c => (c.CurrencyCode, c.ThisMonth))),
            CollectedAllTime = ByCurrency((collected ?? []).Select(c => (c.CurrencyCode, c.AllTime)))
        };
    }

    public static IReadOnlyList<NeedsActionItemDto> NeedsAction(
        IReadOnlyList<SubscriptionState> states,
        DateTimeOffset utcNow,
        IReadOnlyList<PendingOverrideRecord> pendingOverrides,
        IReadOnlyList<ChangeRequestRecord> changeRequests,
        SubscriptionKpisDto kpis)
    {
        var items = new List<NeedsActionItemDto>();

        foreach (var s in states.Where(s => s.Status == Restricted).OrderBy(s => s.Timeline(s.Today(utcNow)).SuspendsOn))
        {
            var today = s.Today(utcNow);
            var suspends = s.Timeline(today).SuspendsOn;
            items.Add(new("Restricted", s.TenantId, s.TenantName, s.Status,
                $"Suspends {(suspends is { } on ? Short(on, today) : "soon")} · {Money(s.Outstanding, s.CurrencyCode)} overdue",
                ["RecordPayment", "Extend"]));
        }

        foreach (var s in states.Where(s => s.Status == PastDue).OrderBy(s => s.OldestUnpaidDueOn))
        {
            var today = s.Today(utcNow);
            var readOnly = s.Timeline(today).ReadOnlyFrom;
            items.Add(new("PastDue", s.TenantId, s.TenantName, s.Status,
                $"Read-only {(readOnly is { } on ? Short(on, today) : "soon")} · {Money(s.Outstanding, s.CurrencyCode)} overdue",
                ["SendReminder", "RecordPayment"]));
        }

        foreach (var s in states.Where(s => s.Status == Trial && s.TrialEndsOn is not null).OrderBy(s => s.TrialEndsOn))
        {
            var today = s.Today(utcNow);
            if (s.TrialEndsOn!.Value.DayNumber - today.DayNumber > 7) continue;
            items.Add(new("TrialEnding", s.TenantId, s.TenantName, s.Status,
                $"Trial ends {Short(s.TrialEndsOn.Value, today)} · {s.UnitsInUse} {(s.UnitsInUse == 1 ? "vehicle" : "vehicles")} tracked",
                ["Convert", "ExtendTrial"]));
        }

        foreach (var o in pendingOverrides)
        {
            items.Add(new("OverrideApproval", o.TenantId, o.TenantName, null,
                $"{SubscriptionLabels.Override(o.Kind, o.Key)} override · waiting for a second approver", ["Review"], o.Id));
        }

        foreach (var s in states.Where(s => s.TerminationRequestedByUserId is not null))
        {
            items.Add(new("TerminationApproval", s.TenantId, s.TenantName, s.Status,
                "Termination requested · waiting for a second approver", ["Review"]));
        }

        foreach (var r in changeRequests)
        {
            var what = r.Kind == "Cancel"
                ? "Asked to cancel at period end"
                : $"Asked for a plan change{(r.RequestedPlanCode is null ? string.Empty : $" to {r.RequestedPlanCode}")}";
            items.Add(new("ChangeRequest", r.TenantId, r.TenantName, null, what, ["Review"], r.Id));
        }

        foreach (var s in states.Where(s => s.CountedUnits > s.LicensedUnits && s.Status != Terminated))
        {
            items.Add(new("OverLimit", s.TenantId, s.TenantName, s.Status,
                $"{s.CountedUnits} vehicles in use, {s.LicensedUnits} licensed", ["ChangePlan"]));
        }

        if (kpis.LifecycleRunOverdue)
        {
            items.Insert(0, new("LifecycleRun", 0, "Lifecycle engine", null,
                kpis.LastLifecycleRunUtc is null
                    ? "The lifecycle engine has not run yet. Statuses on this page may be out of date."
                    : "No lifecycle run in the last 3 hours. Statuses on this page may be out of date.",
                []));
        }

        return items;
    }

    // ── S4 ──────────────────────────────────────────────────────────────────────────────────

    public static string StatusSentence(EntitlementData data, DateOnly today)
    {
        var s = data.State;
        var timeline = s.Timeline(today);
        var invoice = data.OldestOpenInvoiceNumber is { } number
            ? $"invoice {number} ({Money(data.OldestOpenInvoiceBalance, s.CurrencyCode)})"
            : "an invoice";
        var overdueDays = s.OldestUnpaidDueOn is { } due ? Math.Max(0, today.DayNumber - due.DayNumber) : 0;
        var days = overdueDays == 1 ? "1 day" : $"{overdueDays} days";

        return s.Status switch
        {
            Restricted => $"Read-only since {Short(timeline.ReadOnlyFrom ?? s.StatusChangedOn, today)} because {invoice} is {days} overdue. " +
                          $"Suspends automatically on {Day(timeline.SuspendsOn ?? today)} unless paid or extended.",
            PastDue => $"{char.ToUpper(invoice[0])}{invoice[1..]} is {days} overdue. Full access continues until " +
                       $"{Short(timeline.GraceEndsOn ?? today, today)}; read-only from {Day(timeline.ReadOnlyFrom ?? today)}.",
            Suspended when s.IsManualHold =>
                $"On a manual hold since {Short(s.ManualHoldFrom ?? s.StatusChangedOn, today)}" +
                $"{(string.IsNullOrWhiteSpace(s.ManualHoldReason) ? string.Empty : $": {s.ManualHoldReason}")}. " +
                "Only Reactivate lifts it; a payment does not.",
            Suspended => $"Suspended since {Short(s.StatusChangedOn, today)} because {invoice} is unpaid. " +
                         (timeline.IngestStopsOn is { } stops
                             ? $"GPS data is still recorded until {Day(stops)}."
                             : "GPS data is still recorded."),
            Trial => $"Trial until {Day(s.TrialEndsOn ?? today)}. No payment has been recorded yet.",
            Cancelled => $"Ends on {Day(s.CurrentPeriodEnd)} at the customer's request. Access continues until then, and the cancellation can be undone.",
            Expired => $"Expired on {Day(s.StatusChangedOn)}. " +
                       (timeline.TerminationEligibleOn is { } retention
                           ? $"Data is kept until {Day(retention)}; renew to restore access."
                           : "Renew to restore access."),
            Pending => "Not started yet. Start a trial or activate the subscription.",
            Terminated => $"Terminated on {Day(s.StatusChangedOn)}.",
            _ when data.OldestOpenInvoiceDueOn is { } openDue && data.OldestOpenInvoiceNumber is not null =>
                $"Active. {char.ToUpper(invoice[0])}{invoice[1..]} is due on {Day(openDue)}.",
            _ when timeline.NextInvoiceOn is { } next => $"Active. Nothing is overdue. Next invoice on {Day(next)}.",
            _ => $"Active until {Day(s.CurrentPeriodEnd)}. Auto-renew is off."
        };
    }

    public static IReadOnlyList<string> Actions(SubscriptionState s)
    {
        var owes = s.Outstanding > 0;
        IEnumerable<string> actions = s.Status switch
        {
            Pending => ["StartTrial", "Activate", "ChangePlan", "Terminate"],
            Trial => ["Activate", "Extend", "ChangePlan", "Suspend", "Cancel"],
            Active => owes
                ? ["RecordPayment", "ChangePlan", "Extend", "Suspend", "Cancel"]
                : ["ChangePlan", "Extend", "Suspend", "Cancel"],
            PastDue or Restricted => ["RecordPayment", "Extend", "ChangePlan", "Suspend", "Cancel"],
            Suspended when s.IsManualHold => owes ? ["Reactivate", "RecordPayment", "Terminate"] : ["Reactivate", "Terminate"],
            Suspended => ["RecordPayment", "Extend", "Suspend", "Terminate"],
            Cancelled => owes ? ["UndoCancel", "RecordPayment", "Suspend"] : ["UndoCancel", "Suspend"],
            Expired => ["Activate", "Extend", "ChangePlan", "Terminate"],
            _ => []
        };
        return actions.ToList();
    }

    public static IReadOnlyList<TimelinePointDto> Timeline(SubscriptionState s, DateOnly today)
    {
        var timeline = s.Timeline(today);
        var points = new List<TimelinePointDto> { new("PeriodStart", "period start", s.CurrentPeriodStart) };
        if (s.Status == Trial && s.TrialEndsOn is { } trialEnd) points.Add(new("TrialEnd", "trial ends", trialEnd));
        if (s.OldestUnpaidDueOn is { } due)
        {
            points.Add(new("Due", "invoice due", due));
            if (timeline.ReadOnlyFrom is { } readOnly) points.Add(new("ReadOnly", "read-only", readOnly));
            if (timeline.SuspendsOn is { } suspends) points.Add(new("Suspends", "suspends", suspends));
        }
        points.Add(new("Today", "today", today));
        points.Add(new("PeriodEnd", "period end", s.CurrentPeriodEnd));
        return points.OrderBy(p => p.Date).ThenBy(p => p.Code == "Today" ? 1 : 0).ToList();
    }

    public static TenantExperienceDto Experience(SubscriptionState s, DateOnly today, int activeDevices)
    {
        var access = s.Access;
        var ingestOn = SubscriptionEvaluator.IsIngestOn(s.Snapshot(), today);
        var stops = s.Timeline(today).IngestStopsOn;
        var devices = $"{activeDevices} {(activeDevices == 1 ? "device" : "devices")}";

        return new TenantExperienceDto(
            LoginAllowed: access != AccessLevel.None,
            Login: access switch
            {
                AccessLevel.Full or AccessLevel.ReadOnly => "all users",
                AccessLevel.BillingOnly => "owner and billing admins only, billing page",
                _ => "nobody"
            },
            Modules: access switch
            {
                AccessLevel.Full => "all licensed modules",
                AccessLevel.ReadOnly => "Core, read-only — Dashboard, Live map, Fleet",
                AccessLevel.BillingOnly => "none, billing only",
                _ => "none"
            },
            WritesAllowed: access == AccessLevel.Full,
            Writes: access switch
            {
                AccessLevel.Full => "allowed",
                AccessLevel.ReadOnly => "read-only",
                _ => "blocked"
            },
            GpsIntakeOn: ingestOn,
            GpsData: ingestOn
                ? s.Status == Suspended && stops is { } until ? $"receiving · {devices} · until {Day(until)}" : $"receiving · {devices}"
                : "not recorded",
            SafetyAlertsDelivered: access is AccessLevel.Full or AccessLevel.ReadOnly,
            SafetyAlerts: access is AccessLevel.Full or AccessLevel.ReadOnly
                ? "SOS and power-cut always delivered"
                : "not delivered");
    }

    public static IReadOnlyList<UsageLimitDto> Usage(IReadOnlyDictionary<string, LimitUsage> limits, IEnumerable<string> keys)
        // A limit of zero with nothing used belongs to a product the company does not have: not a row worth showing.
        => keys.Where(key => limits.TryGetValue(key, out var limit) && limit is not { Limit: 0, Used: 0 }).Select(key =>
        {
            var l = limits[key];
            return new UsageLimitDto(
                key, SubscriptionLabels.Limit(key), l.Used, l.Limit, l.PlanLimit, l.Source, l.IsHard,
                l.Used is { } used && EntitlementResolver.IsNearLimit(used, l.Limit),
                l.Used is { } u && EntitlementResolver.IsOverLimit(u, l.Limit));
        }).ToList();

    /// <summary>
    /// Paid / nothing due when nothing is owed; otherwise Overdue once the oldest unpaid due date has passed,
    /// PartiallyPaid when the oldest open invoice has had a payment, else Due.
    /// </summary>
    public static string PaymentStatus(
        SubscriptionState s, DateOnly today, int? oldestOpenInvoiceId, IReadOnlyList<SubscriptionPaymentDto> payments)
    {
        var completed = payments.Where(p => p.Status == "Completed").ToList();
        if (s.Outstanding <= 0)
            return completed.Count > 0 ? SubscriptionPaymentStatus.Paid : SubscriptionPaymentStatus.NothingDue;
        if (s.OldestUnpaidDueOn is { } due && due < today)
            return SubscriptionPaymentStatus.Overdue;
        return oldestOpenInvoiceId is { } open && completed.Any(p => p.InvoiceId == open)
            ? SubscriptionPaymentStatus.PartiallyPaid
            : SubscriptionPaymentStatus.Due;
    }

    /// <summary>Completed payments in the subscription's currency, all time.</summary>
    public static decimal PaidToDate(SubscriptionState s, IReadOnlyList<SubscriptionPaymentDto> payments)
        => payments
            .Where(p => p.Status == "Completed" && string.Equals(p.CurrencyCode, s.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            .Sum(p => p.Amount);

    public static SubscriptionDatesDto Dates(SubscriptionState s, DateOnly today)
    {
        var timeline = s.Timeline(today);
        DateOnly? nextStart = timeline.NextInvoiceOn is null ? null : s.CurrentPeriodEnd.AddDays(1);
        return new SubscriptionDatesDto(
            today, s.TimeZoneId, s.CurrentPeriodStart, s.CurrentPeriodEnd, s.PaidThrough, s.TrialEndsOn,
            s.OldestUnpaidDueOn, timeline.GraceEndsOn, timeline.ReadOnlyFrom, timeline.SuspendsOn,
            timeline.IngestStopsOn, timeline.TerminationEligibleOn, timeline.NextInvoiceOn,
            nextStart, nextStart is { } start ? BillingCycleText.PeriodEnd(start, s.PendingCycle ?? s.Cycle) : null,
            s.GraceExtendedUntil, s.StatusChangedOn)
        {
            ExpiresOn = s.Status == Trial ? s.TrialEndsOn : s.CurrentPeriodEnd,
            RenewsOn = SubscriptionDecisions.Renews(s) ? s.CurrentPeriodEnd.AddDays(1) : null
        };
    }

    public static PlanSummaryDto Plan(SubscriptionState s) => new(
        s.PlanVersionId, s.PlanCode, s.PlanName, s.PlanVersion, s.PricingModel, s.UnitPrice, s.LicensedUnits, s.MinUnits,
        s.Cycle, s.CurrencyCode, s.RecurringAmount, s.MonthlyRecurring, s.AutoRenew, s.CancelAtPeriodEnd);

    // ── S5 ──────────────────────────────────────────────────────────────────────────────────

    public static IReadOnlyList<EntitlementModuleDto> Modules(EntitlementData data, DateOnly today)
    {
        var s = data.State;
        var licensed = EntitlementBuilder.LicensedModules(data, today);
        var included = data.PlanModules.Where(m => !m.IsAddOn).Select(m => m.ModuleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addOns = data.PlanModules.Where(m => m.IsAddOn).Select(m => m.ModuleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var overrides = data.Overrides
            .Where(o => o.Kind is OverrideRecord.KindAddModule or OverrideRecord.KindRemoveModule
                        && o.Status is OverrideRecord.StatusPending or OverrideRecord.StatusActive)
            .GroupBy(o => o.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.Id).First(), StringComparer.OrdinalIgnoreCase);

        EntitlementModuleDto Build(string code, IReadOnlyList<EntitlementFeatureDto> features)
        {
            overrides.TryGetValue(code, out var over);
            var isBilling = code == EntitlementResolver.BillingModuleCode;
            var isLicensed = isBilling || licensed.Contains(code);
            var pending = over is { Status: OverrideRecord.StatusPending, Kind: OverrideRecord.KindAddModule };

            var paid = s.AddOns.FirstOrDefault(a => string.Equals(a.ModuleCode, code, StringComparison.OrdinalIgnoreCase));

            var source = isBilling ? "Always"
                : over is null && paid is not null ? "PaidAddOn"
                : over is not null ? "Override"
                : included.Contains(code) ? (TenantModuleCatalog.IsCore(code) ? "PlanCore" : "Plan")
                : addOns.Contains(code) ? "AddOn"
                : "NotInPlan";

            string now;
            if (pending) now = "Pending";
            else if (!isLicensed) now = "Off";
            else
            {
                now = EntitlementResolver.BlockedReason(code, s.Status)
                      ?? (code == AlertModuleCatalog.AlertsModuleCode ? "Delivering"
                          : s.Access == AccessLevel.ReadOnly
                            && code is "FLEET" or "ACCESS" or TenantModuleCatalog.TravelAgencyModuleCode
                                or TenantModuleCatalog.CargoClearanceModuleCode ? "ReadOnly"
                          : "Available");
            }

            string? note = over is null
                ? paid is null
                    ? null
                    : $"{Money(s.AddOnAmount(paid), s.CurrencyCode)} / {CycleWord(s.Cycle)}" +
                      $"{(paid.EndsOn is { } last ? $" · ends {Day(last)}" : string.Empty)}"
                : $"{(over.Kind == OverrideRecord.KindAddModule ? "Override +" : "Override −")}" +
                  $"{(over.ExpiresOn is { } e ? $" · until {Day(e)}" : string.Empty)}" +
                  $"{(pending ? " · waiting for a second approver" : string.Empty)}";

            return new EntitlementModuleDto(
                code, SubscriptionLabels.Module(code), SubscriptionLabels.ModuleGroup(code), source, now,
                isLicensed, included.Contains(code), addOns.Contains(code), over?.Id, note, features);
        }

        var alertFeatures = SubscriptionLabels.AssignableModules
            .Where(SubscriptionLabels.IsAlertFeature)
            .OrderBy(SubscriptionLabels.ModuleSortOrder)
            .Select(code => new EntitlementFeatureDto(code, SubscriptionLabels.Module(code), licensed.Contains(code)))
            .ToList();

        var modules = new List<EntitlementModuleDto> { Build(EntitlementResolver.BillingModuleCode, []) };
        modules.AddRange(SubscriptionLabels.AssignableModules
            .Where(code => !SubscriptionLabels.IsAlertFeature(code))
            .OrderBy(SubscriptionLabels.ModuleSortOrder)
            .Select(code => Build(code, code == AlertModuleCatalog.AlertsModuleCode ? alertFeatures : [])));

        foreach (var entry in ModuleRegistrySeed.All.Where(e =>
                     string.Equals(e.Status, "ComingSoon", StringComparison.OrdinalIgnoreCase)
                     && !modules.Any(m => m.Code.Equals(e.Code, StringComparison.OrdinalIgnoreCase))))
        {
            modules.Add(new EntitlementModuleDto(
                entry.Code, entry.DisplayName, "Coming soon", "ComingSoon", "Off", false, false, false, null, null, []));
        }

        return modules;
    }

    /// <summary>The modules a company pays for next to its plan.</summary>
    public static IReadOnlyList<PaidModuleDto> PaidModules(SubscriptionState s) => s.AddOns
        .OrderBy(a => SubscriptionLabels.ModuleSortOrder(a.ModuleCode))
        .Select(a => new PaidModuleDto(
            a.ModuleCode, SubscriptionLabels.Module(a.ModuleCode), s.AddOnAmount(a), s.Cycle, s.CurrencyCode, a.StartsOn, a.EndsOn))
        .ToList();

    /// <summary>The priced add-ons of the company's plan it does not have in any way yet.</summary>
    public static IReadOnlyList<PaidModuleOfferDto> PaidModuleOffers(EntitlementData data, DateOnly today)
    {
        var s = data.State;
        var licensed = EntitlementBuilder.LicensedModules(data, today);
        return data.PlanModules
            .Where(m => m.IsAddOn && m.PriceMonthly is > 0 && !licensed.Contains(m.ModuleCode))
            .OrderBy(m => SubscriptionLabels.ModuleSortOrder(m.ModuleCode))
            .Select(m => new PaidModuleOfferDto(
                m.ModuleCode, SubscriptionLabels.Module(m.ModuleCode),
                s.AddOnAmount(new SubscriptionAddOn(m.ModuleCode, m.PriceMonthly!.Value, m.PriceYearly, today)),
                s.Cycle, s.CurrencyCode, m.PriceIsPlaceholder))
            .ToList();
    }

    public static OverrideDto Override(OverrideRecord o, IReadOnlyList<PlanLimitRecord> planLimits) => new(
        o.Id, o.Kind, o.Key, SubscriptionLabels.Override(o.Kind, o.Key), o.Value,
        o.Kind == OverrideRecord.KindLimit
            ? planLimits.FirstOrDefault(l => string.Equals(l.LimitKey, o.Key, StringComparison.OrdinalIgnoreCase))?.LimitValue
            : null,
        o.StartsOn, o.ExpiresOn, o.Status, o.Reason, o.RequestedByUserId, o.RequestedByName, o.RequestedAtUtc,
        o.ApprovedByName, o.ApprovedAtUtc);

    // ── S7 ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>Gaps between invoiced periods and payments without proof, in plain words.</summary>
    public static IReadOnlyList<string> Reconciliation(
        IReadOnlyList<SubscriptionInvoiceDto> invoices, IReadOnlyList<SubscriptionPaymentDto> payments)
    {
        var notes = new List<string>();
        var periods = invoices
            .Where(i => i.Kind == InvoiceDraft.KindInvoice && i.Status != InvoiceDraft.StatusVoid
                        && i.Source is InvoiceDraft.SourceRenewal or InvoiceDraft.SourceLegacy
                        && i.PeriodStart is not null && i.PeriodEnd is not null)
            .OrderBy(i => i.PeriodStart)
            .ToList();

        for (var i = 1; i < periods.Count; i++)
        {
            var gapStart = periods[i - 1].PeriodEnd!.Value.AddDays(1);
            var gapEnd = periods[i].PeriodStart!.Value.AddDays(-1);
            if (gapEnd >= gapStart)
                notes.Add($"No invoice covers {Day(gapStart)} – {Day(gapEnd)}.");
        }

        foreach (var p in payments.Where(p => !p.HasProof && p.Status == "Completed"))
            notes.Add($"The {Day(p.ReceivedOn)} payment ({p.Reference ?? "no reference"}) has no proof attached.");

        return notes;
    }

    // ── S8 ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// "What happens": the difference between the subscription now and after the change,
    /// worked out by the same rules that will apply it.
    /// </summary>
    public static IReadOnlyList<PreviewLineDto> Describe(SubscriptionState before, SubscriptionMutation mutation, DateOnly today)
    {
        var after = mutation.Next;
        var lines = new List<PreviewLineDto>();

        var statusBefore = before.Status;
        var statusAfter = SubscriptionStateMachine.CanMove(before.Status, after.Status) && after.Status != before.Status
            ? after.Status
            : SubscriptionEvaluator.Evaluate(after.Snapshot(), today);
        // A command may set a status the evaluator then moves on from (activate -> past due).
        if (after.Status != before.Status)
            statusAfter = SubscriptionEvaluator.Evaluate(after.Snapshot(), today);

        var access = SubscriptionEvaluator.AccessFor(statusAfter);
        var tone = access switch
        {
            AccessLevel.Full => statusAfter == Cancelled ? "warn" : "good",
            AccessLevel.ReadOnly => "warn",
            _ => "bad"
        };
        var suffix = statusAfter == Suspended && after.IsManualHold ? " (hold)"
            : statusAfter == PastDue ? " (full access)"
            : string.Empty;
        lines.Add(new("Status", statusBefore.Display(), statusAfter.Display() + suffix, tone, Strong: true));

        var t0 = before.Timeline(today);
        var t1 = after.Timeline(today);
        void DateLine(string label, DateOnly? was, DateOnly? now)
        {
            if (was == now) return;
            lines.Add(new(label, was is { } w ? Short(w, today) : "—", now is { } n ? Day(n) : "—"));
        }

        DateLine("Trial ends", before.TrialEndsOn, after.TrialEndsOn);
        DateLine("Read-only from", t0.ReadOnlyFrom, t1.ReadOnlyFrom);
        DateLine("Suspends on", t0.SuspendsOn, t1.SuspendsOn);
        DateLine("Paid through", before.PaidThrough, after.PaidThrough);
        if (before.CurrentPeriodStart != after.CurrentPeriodStart || before.CurrentPeriodEnd != after.CurrentPeriodEnd)
            lines.Add(new("Service period",
                $"{Short(before.CurrentPeriodStart, today)} – {Short(before.CurrentPeriodEnd, today)}",
                $"{Day(after.CurrentPeriodStart)} – {Day(after.CurrentPeriodEnd)}"));

        var planMoves = before.PlanVersionId != after.PlanVersionId || before.LicensedUnits != after.LicensedUnits || before.Cycle != after.Cycle;
        if (planMoves)
        {
            lines.Add(new("Plan",
                $"{before.PlanName} v{before.PlanVersion} · {PlanVersionInfo.TermsText(before.PricingModel, before.LicensedUnits, before.Cycle, " · ")}",
                $"{after.PlanName} v{after.PlanVersion} · {PlanVersionInfo.TermsText(after.PricingModel, after.LicensedUnits, after.Cycle, " · ")}"));
        }

        foreach (var added in after.AddOns.Where(a => a.Renews && !before.AddOns.Any(b => b.Renews && b.ModuleCode == a.ModuleCode)))
            lines.Add(new(SubscriptionLabels.Module(added.ModuleCode), "off",
                $"{Money(after.AddOnAmount(added), after.CurrencyCode)} / {CycleWord(after.Cycle)}", "good"));
        foreach (var gone in before.AddOns.Where(b => b.Renews && !after.AddOns.Any(a => a.Renews && a.ModuleCode == b.ModuleCode)))
        {
            var ending = after.AddOns.FirstOrDefault(a => a.ModuleCode == gone.ModuleCode);
            lines.Add(new(SubscriptionLabels.Module(gone.ModuleCode),
                $"{Money(before.AddOnAmount(gone), before.CurrencyCode)} / {CycleWord(before.Cycle)}",
                ending?.EndsOn is { } last ? $"works until {Day(last)}" : planMoves ? "part of the new plan" : "off today", "warn"));
        }

        if (planMoves || before.RecurringAmount != after.RecurringAmount)
        {
            lines.Add(new("Recurring amount",
                $"{Money(before.RecurringAmount, before.CurrencyCode)} / {CycleWord(before.Cycle)}",
                $"{Money(after.RecurringAmount, after.CurrencyCode)} / {CycleWord(after.Cycle)}", Strong: true));
        }

        if (after.PendingPlanVersionId is not null && after.PendingPlanVersionId != before.PendingPlanVersionId)
            lines.Add(new("Takes effect", null, $"at renewal on {Day(before.CurrentPeriodEnd.AddDays(1))}"));

        foreach (var invoice in mutation.Invoices ?? [])
        {
            foreach (var line in invoice.Lines.Where(l => l.Amount != 0 || invoice.Lines.Count == 1))
            {
                lines.Add(new(line.Description, null,
                    line.Amount < 0 ? $"− {Money(-line.Amount, invoice.CurrencyCode)}" : Money(line.Amount, invoice.CurrencyCode)));
            }

            var isCredit = invoice.Kind == InvoiceDraft.KindCreditNote;
            lines.Add(new(
                isCredit ? "Credit note" : invoice.DueOn == invoice.IssuedOn ? "Invoice now, due on receipt" : $"Invoice now, due {Day(invoice.DueOn)}",
                null, Money(invoice.Amount, invoice.CurrencyCode), isCredit ? "good" : "neutral", Strong: true));
        }

        if (t0.IngestStopsOn != t1.IngestStopsOn || (statusAfter == Suspended && statusBefore != Suspended))
        {
            var keeps = SubscriptionEvaluator.IsIngestOn(after.Snapshot() with { Status = statusAfter }, today);
            lines.Add(new("GPS intake", null,
                keeps
                    ? t1.IngestStopsOn is { } stops ? $"devices keep reporting until {Day(stops)}" : "devices keep reporting"
                    : "stops now", keeps ? "neutral" : "bad"));
        }

        if (after.AutoRenew != before.AutoRenew)
            lines.Add(new("Auto-renew", before.AutoRenew ? "on" : "off", after.AutoRenew ? "on" : "off"));

        return lines;
    }

    private static string CycleWord(BillingCycle cycle) => cycle switch
    {
        BillingCycle.Quarterly => "quarter",
        BillingCycle.Yearly => "year",
        _ => "month"
    };

    // ── S2 ──────────────────────────────────────────────────────────────────────────────────

    public static PlanCatalogDto PlanCatalog(IReadOnlyList<PlanVersionDto> versions)
    {
        var plans = versions
            .GroupBy(v => v.PlanCode, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var ordered = g.OrderByDescending(v => v.Version).ToList();
                var current = ordered.FirstOrDefault(v => v.Status == SubscriptionPlanVersionSeed.StatusPublished);
                var draft = ordered.FirstOrDefault(v => v.Status == SubscriptionPlanVersionSeed.StatusDraft);
                return new PlanCardDto(
                    g.Key, ordered[0].PlanName, ordered[0].PlanDescription,
                    IsArchived: current is null && draft is null,
                    current, draft?.Id, draft?.Version, ordered.Count, ordered.Sum(v => v.TenantCount),
                    ordered.Where(v => v != current && v.Status == SubscriptionPlanVersionSeed.StatusArchived).ToList());
            })
            .OrderBy(p => p.IsArchived)
            .ThenBy(p => p.Current?.UnitPriceMonthly ?? decimal.MaxValue)
            .ToList();

        var live = plans.Where(p => p.Current is not null).ToList();
        var matrix = SubscriptionLabels.AssignableModules
            .OrderBy(SubscriptionLabels.ModuleSortOrder)
            .Select(code => new PlanMatrixRowDto(
                code, SubscriptionLabels.Module(code), SubscriptionLabels.ModuleGroup(code),
                live.Select(p => new PlanMatrixCellDto(p.PlanCode,
                    p.Current!.Modules.Contains(code, StringComparer.OrdinalIgnoreCase) ? "Included"
                    : p.Current.AddOnModules.Contains(code, StringComparer.OrdinalIgnoreCase) ? "AddOn"
                    : "None")).ToList()))
            .ToList();

        var options = SubscriptionLabels.AssignableModules
            .OrderBy(SubscriptionLabels.ModuleSortOrder)
            .Select(code => new PlanModuleOptionDto(code, SubscriptionLabels.Module(code), SubscriptionLabels.ModuleGroup(code)))
            .ToList();

        return new PlanCatalogDto(plans, matrix, options, live.Count,
            versions.Count(v => v.Status == SubscriptionPlanVersionSeed.StatusArchived));
    }

    /// <summary>What a draft changes compared with the version it replaces, for the publish box.</summary>
    public static IReadOnlyList<string> VersionChanges(PlanVersionDto draft, PlanVersionDto? published)
    {
        if (published is null) return ["First version of this plan."];

        var changes = new List<string>();
        void Number(string label, decimal was, decimal now, string unit = "")
        {
            if (was == now) return;
            var pct = was != 0 ? $" ({(now - was) / was * 100m:+0.#;-0.#}%)" : string.Empty;
            changes.Add($"{label} {was:#,##0.##} → {now:#,##0.##}{unit}{pct}");
        }

        if (draft.CurrencyCode != published.CurrencyCode)
            changes.Add($"Currency {published.CurrencyCode} → {draft.CurrencyCode}");
        var per = draft.PricingModel == SubscriptionPlanVersionSeed.PricingFlat ? " / company" : " / vehicle";
        Number("Price", published.UnitPriceMonthly, draft.UnitPriceMonthly, per + " / month");
        if (draft.OfferYearly || published.OfferYearly)
            Number("Yearly price", published.YearlyUnitPrice, draft.YearlyUnitPrice, per + " / year");
        Number("Minimum vehicles", published.MinUnits, draft.MinUnits);
        Number("Quarterly discount %", published.QuarterlyDiscountPct, draft.QuarterlyDiscountPct);
        Number("Yearly discount %", published.YearlyDiscountPct, draft.YearlyDiscountPct);
        Number("Trial days", published.TrialDays, draft.TrialDays);
        Number("Grace days", published.GraceDays, draft.GraceDays);
        Number("Restricted days", published.RestrictDays, draft.RestrictDays);
        Number("Payment terms", published.PaymentTermsDays, draft.PaymentTermsDays, " days");
        Number("GPS intake when suspended", published.SuspendedIngestDays, draft.SuspendedIngestDays, " days");
        Number("Retention", published.RetentionDays, draft.RetentionDays, " days");

        foreach (var limit in draft.Limits)
        {
            var was = published.Limits.FirstOrDefault(l => l.Key == limit.Key);
            if (was?.Value == limit.Value) continue;
            changes.Add($"{limit.Label} {(was?.Value is { } w ? w.ToString("#,##0") : "unlimited")} → " +
                        $"{(limit.Value is { } n ? n.ToString("#,##0") : "unlimited")}");
        }

        foreach (var added in draft.Modules.Except(published.Modules, StringComparer.OrdinalIgnoreCase))
            changes.Add($"Added: {SubscriptionLabels.Module(added)}");
        foreach (var removed in published.Modules.Except(draft.Modules, StringComparer.OrdinalIgnoreCase))
            changes.Add($"Removed: {SubscriptionLabels.Module(removed)}");

        foreach (var code in draft.AddOnPrices.Concat(published.AddOnPrices).Select(p => p.ModuleCode).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            decimal Price(PlanVersionDto version) => version.AddOnPrices
                .FirstOrDefault(p => string.Equals(p.ModuleCode, code, StringComparison.OrdinalIgnoreCase))?.PriceMonthly ?? 0m;
            Number($"{SubscriptionLabels.Module(code)} add-on", Price(published), Price(draft), " / company / month");
        }

        return changes.Count == 0 ? ["No changes compared with the published version."] : changes;
    }
}
