using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Services.WhatsApp;

namespace SheikhTravelSystem.Infrastructure.Services.Payments;

internal sealed class PaymentGatewayPaymentRecorder(
    IDbConnectionFactory dbFactory,
    IServiceScopeFactory scopeFactory,
    ILogger<PaymentGatewayPaymentRecorder> logger)
{
    public async Task<bool> RecordAsync(
        int bookingId,
        decimal amount,
        string paymentMethod,
        string transactionReference,
        string notes,
        CancellationToken cancellationToken)
    {
        if (bookingId <= 0 || amount <= 0 || string.IsNullOrWhiteSpace(transactionReference))
        {
            return false;
        }

        using var connection = dbFactory.CreateConnection();

        // Deliberately GLOBAL (not per tenant): a gateway transaction reference is unique across companies, and a
        // replayed callback must never be recorded twice — even against a different booking.
        var exists = await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                @"SELECT CASE WHEN EXISTS(
                    SELECT 1 FROM Payments
                    WHERE TransactionReference = @TransactionReference AND IsDeleted = 0) THEN 1 ELSE 0 END",
                new { TransactionReference = transactionReference },
                cancellationToken: cancellationToken));

        if (exists)
        {
            return true;
        }

        // SG-01 Step 6c: gateway callbacks are anonymous (verified by hash/signature), so the company comes from
        // the booking itself — never from the request or ITenantContext. Payments.TenantId defaults to 1, so an
        // insert without it filed every gateway payment under the platform company.
        // The paid total is deliberately NOT filtered by company: payments filed that way before this fix still
        // count against their booking, otherwise the customer could be charged again.
        var booking = await connection.QuerySingleOrDefaultAsync<BookingPaymentState>(
            new CommandDefinition(
                @"SELECT b.TenantId, b.TotalAmount,
                         ISNULL(SUM(CASE WHEN p.Status IN (@Paid, @Partial) THEN p.Amount ELSE 0 END), 0) AS PaidAmount
                  FROM Bookings b
                  LEFT JOIN Payments p ON p.BookingId = b.Id AND p.IsDeleted = 0
                  WHERE b.Id = @BookingId AND b.IsDeleted = 0
                  GROUP BY b.TenantId, b.TotalAmount",
                new
                {
                    BookingId = bookingId,
                    Paid = (int)PaymentStatus.Paid,
                    Partial = (int)PaymentStatus.PartiallyPaid
                },
                cancellationToken: cancellationToken));

        if (booking is null)
        {
            return false;
        }

        var remaining = booking.TotalAmount - booking.PaidAmount;
        if (amount > remaining)
        {
            return false;
        }

        var status = booking.PaidAmount + amount >= booking.TotalAmount
            ? PaymentStatus.Paid
            : PaymentStatus.PartiallyPaid;

        await connection.ExecuteAsync(
            new CommandDefinition(
                @"INSERT INTO Payments (TenantId, BookingId, Amount, PaymentMethod, Status, PaymentDate, TransactionReference, Notes, ReceiptImageData, CreatedAt, IsDeleted)
                  VALUES (@TenantId, @BookingId, @Amount, @PaymentMethod, @Status, @PaymentDate, @TransactionReference, @Notes, NULL, @CreatedAt, 0)",
                new
                {
                    booking.TenantId,
                    BookingId = bookingId,
                    Amount = amount,
                    PaymentMethod = paymentMethod,
                    Status = (int)status,
                    PaymentDate = DateTime.UtcNow,
                    TransactionReference = transactionReference,
                    Notes = notes,
                    CreatedAt = DateTime.UtcNow
                },
                cancellationToken: cancellationToken));

        _ = Task.Run(async () =>
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var notifier = scope.ServiceProvider.GetRequiredService<IWhatsAppPaymentNotifier>();
                await notifier.NotifyPaymentReceivedAsync(
                    bookingId, amount, paymentMethod, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "WhatsApp payment notify failed for booking {BookingId}", bookingId);
            }
        }, CancellationToken.None);

        return true;
    }

    private sealed class BookingPaymentState
    {
        public int TenantId { get; init; }
        public decimal TotalAmount { get; init; }
        public decimal PaidAmount { get; init; }
    }
}
