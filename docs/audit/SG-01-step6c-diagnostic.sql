-- SG-01 Step 6c — gateway payments already filed under the wrong company.
-- Before 6c, PaymentGatewayPaymentRecorder inserted Payments without TenantId, and the column defaults to 1,
-- so EasyPaisa / JazzCash / Stripe payments for other companies' bookings were stored under company 1.
-- READ-ONLY. SELECT statements only. Returns ids and company ids — no amounts, names, phones or references.
-- Any rows are a data repair to plan and review separately. Do NOT backfill as part of 6c.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED; -- diagnostic only; avoid blocking live writers

-- 1. How many payments disagree with their booking's company, by stored vs. owning company.
SELECT p.TenantId AS StoredTenantId, b.TenantId AS BookingTenantId, COUNT(*) AS Payments_
FROM Payments p
INNER JOIN Bookings b ON b.Id = p.BookingId
WHERE p.IsDeleted = 0
  AND p.TenantId <> b.TenantId
GROUP BY p.TenantId, b.TenantId
ORDER BY COUNT(*) DESC;

-- 2. The affected payment and booking ids (first 200).
SELECT TOP 200 p.Id AS PaymentId, p.BookingId, p.TenantId AS StoredTenantId, b.TenantId AS BookingTenantId,
       p.PaymentMethod, p.CreatedAt
FROM Payments p
INNER JOIN Bookings b ON b.Id = p.BookingId
WHERE p.IsDeleted = 0
  AND p.TenantId <> b.TenantId
ORDER BY p.Id;

-- 3. Payments whose booking no longer exists (orphans — see SG-03).
SELECT 'payment_without_booking' AS Check_, COUNT(*) AS Rows_
FROM Payments p
WHERE p.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM Bookings b WHERE b.Id = p.BookingId);

-- 4. Duplicate gateway references (the dedup check has no unique index behind it).
SELECT 'duplicate_transaction_reference' AS Check_, COUNT(*) AS References_
FROM (
    SELECT TransactionReference
    FROM Payments
    WHERE IsDeleted = 0 AND TransactionReference IS NOT NULL AND TransactionReference <> ''
    GROUP BY TransactionReference
    HAVING COUNT(*) > 1
) d;
