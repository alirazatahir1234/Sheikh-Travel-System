using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Subscriptions;

public sealed class SubscriptionNotifier(
    ISubscriptionRepository repository,
    INotificationService notifications,
    IOptionsMonitor<SubscriptionManagementOptions> options,
    ILogger<SubscriptionNotifier> logger) : ISubscriptionNotifier
{
    public async Task<int> SendDueAsync(SubscriptionState state, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        if (!options.CurrentValue.NotificationsEnabled) return 0;

        var today = state.Today(utcNow);
        var data = await repository.GetEntitlementDataAsync(state.TenantId, utcNow, ct);
        if (data is null) return 0;

        var due = SubscriptionDecisions.NoticesDue(
            data.State, today, data.OldestOpenInvoiceNumber, data.OldestOpenInvoiceBalance, data.OldestOpenInvoiceDueOn,
            hasGps: EntitlementBuilder.LicensedModules(data, today).Contains(TenantModuleCatalog.GpsModuleCode));
        if (due.Count == 0) return 0;

        var sent = 0;
        string? email = null;
        foreach (var notice in due)
        {
            // Recorded first, with a key that is unique per tenant: an engine that runs twice,
            // or on two nodes, still sends each notice once.
            if (!await repository.TryRecordNoticeAsync(state.TenantId, notice.DedupeKey, notice.Code, $"Notice sent — {notice.Title}", ct))
                continue;

            email ??= await repository.GetBillingEmailAsync(state.TenantId, ct);
            if (string.IsNullOrWhiteSpace(email))
            {
                logger.LogWarning("Subscription notice {NoticeCode} for tenant {TenantId} has no billing email to go to",
                    notice.Code, state.TenantId);
                continue;
            }

            await DispatchAsync(state.TenantId, email, notice.Code, notice.Title, notice.Message, notice.Urgent, null, ct);
            sent++;
        }

        return sent;
    }

    public async Task<bool> SendInvoiceAsync(int tenantId, SubscriptionInvoiceDto invoice, CancellationToken ct = default)
    {
        if (!options.CurrentValue.NotificationsEnabled) return false;

        var email = await repository.GetBillingEmailAsync(tenantId, ct);
        if (string.IsNullOrWhiteSpace(email)) return false;

        var period = invoice.PeriodStart is { } from && invoice.PeriodEnd is { } to
            ? $"Service period: {from:d MMM yyyy} – {to:d MMM yyyy}\n"
            : string.Empty;
        var body =
            $"Dear SheikhGo Nexus customer,\n\n" +
            $"Invoice {invoice.Number} for {invoice.PlanName ?? "your subscription"} is ready.\n" +
            period +
            $"Amount due: {SubscriptionBannerBuilder.Money(invoice.Balance, invoice.CurrencyCode)}\n" +
            $"Due date: {invoice.DueOn:d MMM yyyy}\n\n" +
            "Pay by bank transfer and share the reference with SheikhGo billing. " +
            "You can see and print this invoice under Settings → Billing & subscription.\n\n" +
            "Thank you for choosing SheikhGo Nexus.";

        await DispatchAsync(tenantId, email, "subscription_invoice", $"Subscription invoice {invoice.Number}", body, false, invoice.Id, ct);
        await repository.MarkInvoiceEmailedAsync(tenantId, invoice.Id, ct);
        return true;
    }

    public async Task<bool> SendReminderAsync(int tenantId, SubscriptionInvoiceDto invoice, CancellationToken ct = default)
    {
        var email = await repository.GetBillingEmailAsync(tenantId, ct);
        if (string.IsNullOrWhiteSpace(email)) return false;

        var overdue = invoice.IsOverdue
            ? $"It was due on {invoice.DueOn:d MMM yyyy} and is {invoice.OverdueDays} {(invoice.OverdueDays == 1 ? "day" : "days")} overdue."
            : $"It is due on {invoice.DueOn:d MMM yyyy}.";
        var body =
            $"Dear SheikhGo Nexus customer,\n\n" +
            $"This is a reminder for invoice {invoice.Number}: {SubscriptionBannerBuilder.Money(invoice.Balance, invoice.CurrencyCode)}. {overdue}\n\n" +
            "Pay by bank transfer and share the reference with SheikhGo billing. " +
            "You can see and print the invoice under Settings → Billing & subscription.";

        await DispatchAsync(tenantId, email, "subscription_invoice_reminder", $"Reminder: invoice {invoice.Number}", body, invoice.IsOverdue, invoice.Id, ct);
        return true;
    }

    public async Task<bool> SendReceiptAsync(
        int tenantId, string invoiceNumber, decimal amount, string currencyCode, string reference, CancellationToken ct = default)
    {
        if (!options.CurrentValue.NotificationsEnabled) return false;
        var email = await repository.GetBillingEmailAsync(tenantId, ct);
        if (string.IsNullOrWhiteSpace(email)) return false;

        var body =
            $"Dear SheikhGo Nexus customer,\n\n" +
            $"We received {SubscriptionBannerBuilder.Money(amount, currencyCode)} for invoice {invoiceNumber} (reference {reference}).\n\n" +
            "Thank you.";
        await DispatchAsync(tenantId, email, "subscription_payment_receipt", $"Payment received for {invoiceNumber}", body, false, null, ct);
        return true;
    }

    private Task DispatchAsync(
        int tenantId, string email, string templateKey, string title, string message, bool urgent, int? referenceId, CancellationToken ct)
        => notifications.CreateAndDispatchAsync(new NotificationCreateOptions(
            UserId: null,
            TenantId: tenantId,
            Title: title,
            Message: message,
            Type: NotificationType.PaymentReceived,
            ReferenceId: referenceId,
            Priority: urgent ? 3 : 2,
            Channel: NotificationChannels.Email,
            Email: email.Trim(),
            Module: "Platform",
            TemplateKey: templateKey,
            SendNow: true,
            Variables: new Dictionary<string, string> { ["TenantId"] = tenantId.ToString() },
            Channels: [NotificationChannels.Email]), ct);
}

/// <summary>
/// One pass of the lifecycle engine over every subscription. Idempotent: a second pass on the
/// same day changes nothing, raises no second invoice and sends no second notice. Only one node
/// of the farm runs it at a time.
/// </summary>
public sealed class SubscriptionLifecycleRunner(
    ISubscriptionRepository repository,
    IEntitlementService entitlements,
    ISubscriptionModuleSync modules,
    ISubscriptionNotifier notifier,
    ISubscriptionTraccarSync traccarSync,
    ILogger<SubscriptionLifecycleRunner> logger) : ISubscriptionLifecycle
{
    /// <summary>Null when another node holds the engine lock.</summary>
    public Task<LifecycleRunStats?> RunAsync(DateTimeOffset utcNow, CancellationToken ct = default)
        => repository.RunExclusiveAsync(c => RunCoreAsync(utcNow, c), utcNow, ct);

    private async Task<LifecycleRunStats> RunCoreAsync(DateTimeOffset utcNow, CancellationToken ct)
    {
        var touched = new HashSet<int>();
        foreach (var tenantId in await repository.MaintainDeviceLicencesAsync(utcNow, ct)) touched.Add(tenantId);
        foreach (var tenantId in await repository.ExpireOverridesAsync(utcNow, ct)) touched.Add(tenantId);

        int evaluated = 0, changed = 0, invoices = 0, notices = 0;
        var withoutFullService = new List<int>();
        foreach (var tenantId in await repository.GetLiveTenantIdsAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var result = await repository.MutateAsync(
                    tenantId, null, SubscriptionActor.System, utcNow, SubscriptionDecisions.Tick, ct);
                evaluated++;
                if (result.Changed) touched.Add(tenantId);
                if (result.StatusChanged)
                {
                    changed++;
                    logger.LogInformation(
                        "Subscription of tenant {TenantId} moved from {FromStatus} to {ToStatus}",
                        tenantId, result.PreviousStatus, result.State.Status);
                }

                if (result.InvoiceNumbers.Count > 0)
                {
                    invoices += result.InvoiceNumbers.Count;
                    var issued = await repository.GetInvoicesAsync(tenantId, result.State.Today(utcNow), ct);
                    foreach (var invoice in issued.Where(i => result.InvoiceNumbers.Contains(i.Number) && i.Balance > 0))
                        await notifier.SendInvoiceAsync(tenantId, invoice, ct);
                }

                notices += await notifier.SendDueAsync(result.State, utcNow, ct);
                if (result.State.Access is AccessLevel.BillingOnly or AccessLevel.None)
                    withoutFullService.Add(tenantId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One tenant's failure must not stop the others; it is tried again next hour.
                logger.LogError(ex, "Lifecycle evaluation failed for tenant {TenantId}", tenantId);
            }
        }

        foreach (var tenantId in touched)
        {
            try
            {
                await modules.SyncAsync(tenantId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Module sync failed for tenant {TenantId}", tenantId);
            }

            entitlements.Invalidate(tenantId);
        }

        // The day GPS intake ends for a suspended tenant is not a status change, so nothing
        // else would tell Traccar. A no-op unless GPS intake enforcement is switched on.
        foreach (var tenantId in withoutFullService)
        {
            try
            {
                await traccarSync.ApplyTenantAsync(tenantId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Traccar sync failed for tenant {TenantId}", tenantId);
            }
        }

        logger.LogInformation(
            "Lifecycle run: {Evaluated} evaluated, {Changed} changed, {Invoices} invoices, {Notices} notices",
            evaluated, changed, invoices, notices);
        return new LifecycleRunStats(evaluated, changed, invoices, notices);
    }
}

/// <summary>Runs the lifecycle engine every hour (configurable). Replaces the daily billing job.</summary>
public sealed class SubscriptionLifecycleHostedService(
    IServiceProvider services,
    IOptionsMonitor<SubscriptionManagementOptions> options,
    ILogger<SubscriptionLifecycleHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let startup and migrations finish first.
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                if (options.CurrentValue.LifecycleEngineEnabled)
                {
                    try
                    {
                        using var scope = services.CreateScope();
                        var runner = scope.ServiceProvider.GetRequiredService<SubscriptionLifecycleRunner>();
                        await runner.RunAsync(DateTimeOffset.UtcNow, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // The heartbeat row is missing for this run; the overview page flags it after 3 hours.
                        logger.LogError(ex, "Subscription lifecycle run failed");
                    }
                }

                var minutes = Math.Clamp(options.CurrentValue.LifecycleIntervalMinutes, 5, 24 * 60);
                await Task.Delay(TimeSpan.FromMinutes(minutes), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }
}
