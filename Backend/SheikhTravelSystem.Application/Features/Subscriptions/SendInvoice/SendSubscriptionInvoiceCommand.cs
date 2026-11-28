using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.SendInvoice;

/// <summary>Emails an invoice, or a reminder for it, to the company's billing contact.</summary>
public sealed record SendSubscriptionInvoiceCommand(int TenantId, int? InvoiceId, bool Reminder)
    : IRequest<ApiResponse<bool>>;

public sealed class SendSubscriptionInvoiceCommandValidator : AbstractValidator<SendSubscriptionInvoiceCommand>
{
    public SendSubscriptionInvoiceCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.InvoiceId).NotNull().GreaterThan(0).When(x => !x.Reminder);
    }
}

public sealed class SendSubscriptionInvoiceCommandHandler(
    ISubscriptionRepository repository,
    SubscriptionOperations operations,
    ISubscriptionNotifier notifier)
    : IRequestHandler<SendSubscriptionInvoiceCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SendSubscriptionInvoiceCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        var state = await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var today = state.Today(utcNow);
        var invoices = await repository.GetInvoicesAsync(request.TenantId, today, ct);

        // A reminder without an invoice goes for the oldest one still owed.
        var invoice = request.InvoiceId is { } id
            ? invoices.FirstOrDefault(i => i.Id == id)
            : invoices.Where(i => i.Kind == InvoiceDraft.KindInvoice && i.Balance > 0
                                  && i.Status is InvoiceDraft.StatusOpen or InvoiceDraft.StatusPartiallyPaid)
                .OrderBy(i => i.DueOn).FirstOrDefault();
        if (invoice is null)
            return ApiResponse<bool>.FailResponse(request.Reminder ? "Nothing is owed, so there is nothing to remind about." : "Invoice not found.");

        var sent = request.Reminder
            ? await notifier.SendReminderAsync(request.TenantId, invoice, ct)
            : await notifier.SendInvoiceAsync(request.TenantId, invoice, ct);
        if (!sent)
            return ApiResponse<bool>.FailResponse("This company has no billing email on file, or subscription emails are switched off.");

        await repository.AppendEventAsync(request.TenantId, new SubscriptionEventDraft(
            request.Reminder ? "ReminderSent" : "InvoiceSent", SubscriptionEventDraft.CategoryNotice,
            request.Reminder ? $"Reminder sent for {invoice.Number} — email to billing contact" : $"Invoice {invoice.Number} emailed to billing contact"),
            context.Actor, ct);
        return ApiResponse<bool>.SuccessResponse(true, request.Reminder ? "Reminder sent." : "Invoice sent.");
    }
}
