using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianEventBusOptions
{
    public const string SectionName = "GuardianAi:EventBus";

    /// <summary>"InProcess" (default bounded Channel) or "RabbitMq" (publishes durable AMQP envelopes via Management HTTP API with automatic Channel fallback).</summary>
    public string Provider { get; set; } = "InProcess";

    /// <summary>When true, GPS ingest enqueues Guardian events onto the bus for decoupled worker processing instead of blocking ingest.</summary>
    public bool AsyncDecouplingEnabled { get; set; } = false;

    /// <summary>Optional RabbitMQ Management HTTP API base URL (e.g. http://localhost:15672).</summary>
    public string? RabbitMqManagementUrl { get; set; }
    public string VirtualHost { get; set; } = "/";
    public string ExchangeName { get; set; } = "guardian.events";
    public string QueueName { get; set; } = "guardian.alerts.worker";
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public int ChannelCapacity { get; set; } = 4096;
    public int MaxRetries { get; set; } = 3;
}

/// <summary>
/// Hybrid Guardian AI event bus.
/// - Always provides a high-throughput bounded System.Threading.Channels queue for zero-latency decoupled workers.
/// - When configured with Provider="RabbitMq" and a Management URL, also publishes durable JSON messages
///   (delivery_mode=2, routing key guardian.{kind}.{eventType}) to RabbitMQ for cross-node scaling and external consumers,
///   automatically failing open to the local channel if the broker is temporarily unreachable.
/// </summary>
public sealed class GuardianEventBus : IGuardianEventBus
{
    public const string HttpClientName = "GuardianRabbitMq";

    private readonly Channel<GuardianBusEnvelope> _channel;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<GuardianEventBusOptions> _options;
    private readonly ILogger<GuardianEventBus> _logger;
    private readonly ConcurrentQueue<GuardianBusEnvelope> _deadLetters = new();

    private long _publishedCount;
    private long _processedCount;
    private long _retriedCount;
    private long _deadLetterCount;
    private int _pendingCount;
    private volatile bool _rabbitHealthy;
    private string? _lastError;
    private DateTime? _lastPublishedAtUtc;
    private DateTime? _lastProcessedAtUtc;

    public GuardianEventBus(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<GuardianEventBusOptions> options,
        ILogger<GuardianEventBus> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;

        var capacity = Math.Clamp(options.CurrentValue.ChannelCapacity, 128, 65536);
        _channel = Channel.CreateBounded<GuardianBusEnvelope>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = false,
            SingleWriter = false
        });
    }

    public bool IsAsyncDecouplingEnabled => _options.CurrentValue.AsyncDecouplingEnabled;

    public async ValueTask<bool> PublishAsync(GuardianBusEnvelope envelope, CancellationToken ct = default)
    {
        var opts = _options.CurrentValue;

        if (IsRabbitMqEnabled(opts))
        {
            await TryPublishToRabbitMqAsync(opts, envelope, ct);
        }

        await _channel.Writer.WriteAsync(envelope, ct);
        Interlocked.Increment(ref _publishedCount);
        Interlocked.Increment(ref _pendingCount);
        _lastPublishedAtUtc = DateTime.UtcNow;
        return true;
    }

    public async IAsyncEnumerable<GuardianBusEnvelope> ReadAllAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var item in _channel.Reader.ReadAllAsync(ct))
        {
            Interlocked.Decrement(ref _pendingCount);
            yield return item;
        }
    }

    public void RecordProcessed()
    {
        Interlocked.Increment(ref _processedCount);
        _lastProcessedAtUtc = DateTime.UtcNow;
    }

    public void RecordRetried() => Interlocked.Increment(ref _retriedCount);

    public void RecordDeadLetter(GuardianBusEnvelope envelope, string reason)
    {
        Interlocked.Increment(ref _deadLetterCount);
        _lastError = reason;
        _deadLetters.Enqueue(envelope);
        while (_deadLetters.Count > 200)
            _deadLetters.TryDequeue(out _);
    }

    public IReadOnlyList<GuardianBusEnvelope> GetDeadLetters(int limit = 50)
        => _deadLetters.Reverse().Take(Math.Clamp(limit, 1, 200)).ToList();

    public GuardianEventBusStatusDto GetStatus()
    {
        var opts = _options.CurrentValue;
        var rabbitConfigured = IsRabbitMqEnabled(opts);
        var activeProvider = rabbitConfigured && _rabbitHealthy ? "RabbitMq+Channel" : "InProcessChannel";

        return new GuardianEventBusStatusDto(
            ConfiguredProvider: opts.Provider,
            ActiveProvider: activeProvider,
            AsyncDecouplingEnabled: opts.AsyncDecouplingEnabled,
            RabbitMqConfigured: rabbitConfigured,
            RabbitMqHealthy: rabbitConfigured && _rabbitHealthy,
            ExchangeName: opts.ExchangeName,
            QueueName: opts.QueueName,
            PendingChannelCount: Math.Max(0, Volatile.Read(ref _pendingCount)),
            PublishedCount: Interlocked.Read(ref _publishedCount),
            ProcessedCount: Interlocked.Read(ref _processedCount),
            RetriedCount: Interlocked.Read(ref _retriedCount),
            DeadLetterCount: Interlocked.Read(ref _deadLetterCount),
            LastPublishedAtUtc: _lastPublishedAtUtc,
            LastProcessedAtUtc: _lastProcessedAtUtc,
            LastError: _lastError);
    }

    private static bool IsRabbitMqEnabled(GuardianEventBusOptions opts)
        => string.Equals(opts.Provider, "RabbitMq", StringComparison.OrdinalIgnoreCase)
           && !string.IsNullOrWhiteSpace(opts.RabbitMqManagementUrl);

    private async Task TryPublishToRabbitMqAsync(
        GuardianEventBusOptions opts, GuardianBusEnvelope envelope, CancellationToken ct)
    {
        try
        {
            var baseUrl = opts.RabbitMqManagementUrl!.TrimEnd('/');
            var vhost = Uri.EscapeDataString(string.IsNullOrWhiteSpace(opts.VirtualHost) ? "/" : opts.VirtualHost);
            var exchange = Uri.EscapeDataString(string.IsNullOrWhiteSpace(opts.ExchangeName) ? "guardian.events" : opts.ExchangeName);
            var routingKey = $"guardian.{envelope.Kind.ToLowerInvariant()}.{(envelope.EventType ?? "event").ToLowerInvariant()}";

            var payloadJson = JsonSerializer.Serialize(envelope);
            var body = JsonSerializer.Serialize(new
            {
                properties = new { delivery_mode = 2, content_type = "application/json", message_id = envelope.MessageId },
                routing_key = routingKey,
                payload = payloadJson,
                payload_encoding = "string"
            });

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/exchanges/{vhost}/{exchange}/publish")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            var creds = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{opts.Username}:{opts.Password}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", creds);

            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var resp = await client.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
            {
                _rabbitHealthy = true;
                _lastError = null;
            }
            else
            {
                _rabbitHealthy = false;
                _lastError = $"RabbitMQ publish HTTP {(int)resp.StatusCode}";
                _logger.LogWarning("RabbitMQ publish returned HTTP {Status}; continuing via in-process channel.", (int)resp.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _rabbitHealthy = false;
            _lastError = ex.Message;
            _logger.LogWarning(ex, "RabbitMQ publish failed; continuing via in-process channel.");
        }
    }
}
