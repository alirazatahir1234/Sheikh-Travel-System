using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.Payments;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// SG-01 Step 6c — gateway payments (EasyPaisa, JazzCash, Stripe) must be filed under the company that owns the
/// booking. Callbacks are anonymous (hash / signature verified), so the tenant comes from the booking row, never
/// from the request or ITenantContext. Payments.TenantId defaults to 1, so an insert without it silently filed
/// every gateway payment under the platform company.
/// </summary>
public class Sg01PaymentGatewayRecorderTests
{
    private static readonly string Backend = FindBackendRoot();

    private static string RecordBody() => Normalize(MethodBody(Source("PaymentGatewayPaymentRecorder.cs"), "RecordAsync"));

    [Fact]
    public void Insert_writes_the_bookings_tenant()
    {
        var body = RecordBody();

        body.Should().Contain("INSERT INTO Payments (TenantId, BookingId,");
        body.Should().Contain("VALUES (@TenantId, @BookingId,");
        body.Should().Contain("booking.TenantId,", "the tenant is taken from the booking row");
    }

    [Fact]
    public void Booking_query_returns_the_tenant_and_counts_every_payment_of_the_booking()
    {
        var body = RecordBody();

        body.Should().Contain("SELECT b.TenantId, b.TotalAmount,");
        body.Should().Contain("LEFT JOIN Payments p ON p.BookingId = b.Id AND p.IsDeleted = 0",
            "payments mis-filed under company 1 before the fix must still count, or the booking can be paid twice");
        body.Should().Contain("GROUP BY b.TenantId, b.TotalAmount");
    }

    [Fact]
    public void Duplicate_check_is_global_by_transaction_reference_and_runs_before_insert()
    {
        var body = RecordBody();
        var dedup = body.IndexOf("WHERE TransactionReference = @TransactionReference AND IsDeleted = 0", StringComparison.Ordinal);
        var insert = body.IndexOf("INSERT INTO Payments", StringComparison.Ordinal);

        dedup.Should().BeGreaterThan(0);
        insert.Should().BeGreaterThan(dedup, "a replayed callback must be detected before anything is written");
    }

    [Fact]
    public void Recorder_does_not_take_the_tenant_from_the_request_context()
    {
        var ctor = typeof(PaymentGatewayPaymentRecorder).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single();
        ctor.GetParameters().Select(p => p.ParameterType)
            .Should().NotContain(typeof(ITenantContext), "gateway webhooks are anonymous; the booking decides the company");

        typeof(PaymentGatewayPaymentRecorder).GetMethod("RecordAsync")!.GetParameters()
            .Select(p => p.Name)
            .Should().NotContain(n => n!.Contains("tenant", StringComparison.OrdinalIgnoreCase),
                "callers must not be able to choose the company");
    }

    [Theory]
    [InlineData("EasyPaisaPaymentGatewayService.cs", "VerifyEasyPaisaHash(values, hashKey)")]
    [InlineData("JazzCashPaymentGatewayService.cs", "VerifyJazzCashHash(values, integritySalt)")]
    [InlineData("StripePaymentGatewayService.cs", "EventUtility.ConstructEvent(payload, signature, webhookSecret)")]
    public void Every_gateway_verifies_the_callback_before_recording(string file, string verification)
    {
        var text = Source(file);
        var verify = text.IndexOf(verification, StringComparison.Ordinal);
        var record = text.IndexOf("paymentRecorder.RecordAsync(", StringComparison.Ordinal);

        verify.Should().BeGreaterThan(0, $"{file} must verify the callback");
        record.Should().BeGreaterThan(verify, "an unverified callback must never reach the recorder");
    }

    [Fact]
    public void Recorder_logs_only_the_booking_id()
    {
        var text = Source("PaymentGatewayPaymentRecorder.cs");
        var logCalls = Regex.Matches(text, @"logger\.Log\w+\([^;]*;", RegexOptions.Singleline).Select(m => m.Value).ToList();

        logCalls.Should().NotBeEmpty();
        foreach (var call in logCalls)
        {
            call.Should().NotContainAny("amount", "transactionReference", "notes", "Card", "Token", "Secret");
        }
    }

    // ---- helpers ------------------------------------------------------------------------------

    private static string Source(string fileName)
        => File.ReadAllText(Directory.EnumerateFiles(Backend, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/")));

    private static string MethodBody(string text, string methodName)
    {
        var declaration = Regex.Match(text, $@"\bTask\b[^;=]*?\s{Regex.Escape(methodName)}\s*\(");
        declaration.Success.Should().BeTrue(because: $"{methodName} must still exist");
        var open = text.IndexOf('{', declaration.Index);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0)
                return text[open..(i + 1)];
        }
        throw new InvalidOperationException($"Unbalanced braces in {methodName}");
    }

    private static string Normalize(string s) => Regex.Replace(s, @"\s+", " ");

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend/ root.");
    }
}
