using System.Net.Http;
using Dapper;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.WhatsApp;
using SheikhTravelSystem.Application.Features.WhatsApp.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

public sealed class EmailNotificationSender(
    IConfiguration configuration,
    IDbConnectionFactory dbFactory,
    IEmailRecipientMailabilityGuard mailabilityGuard,
    ILogger<EmailNotificationSender> logger) : INotificationChannelSender
{
    public string Channel => NotificationChannels.Email;

    public async Task<ChannelSendResult> SendAsync(ChannelSendRequest request, CancellationToken cancellationToken = default)
    {
        var section = configuration.GetSection("Notifications:Email");
        var enabled = section.GetValue("Enabled", false);
        var host = section.GetValue<string>("SmtpHost");
        var user = section.GetValue<string>("Username");
        var pass = section.GetValue<string>("Password");

        var to = request.Email;
        if (string.IsNullOrWhiteSpace(to) && request.UserId is int uid)
        {
            if (request.TenantId is not int tenantId || tenantId <= 0)
                return new ChannelSendResult(false, "Failed", "Tenant required to resolve recipient email", "Smtp");

            using var connection = dbFactory.CreateConnection();
            to = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT Email FROM Users WHERE Id = @Id AND IsDeleted = 0 AND TenantId = @TenantId",
                new { Id = uid, TenantId = tenantId }, cancellationToken: cancellationToken));
        }
        to ??= section.GetValue<string>("DefaultTo");

        if (!enabled || string.IsNullOrWhiteSpace(host))
        {
            logger.LogInformation(
                "Email notification {Id} skipped (SMTP unconfigured): {Title}",
                request.NotificationId, request.Title);
            return new ChannelSendResult(false, "Unconfigured", "SMTP not configured — email not sent", "SmtpConsole");
        }

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
            return new ChannelSendResult(false, "Failed", "SMTP Username/Password missing", "Smtp");

        if (string.IsNullOrWhiteSpace(to))
            return new ChannelSendResult(false, "Failed", "No recipient email address", "Smtp");

        // Central MX gate: skip SMTP (no exception) when domain cannot receive mail.
        // In-app / browser / push / SMS are unaffected — they use other channel senders.
        var mailability = await mailabilityGuard.EvaluateAsync(to, cancellationToken);
        if (!mailability.ShouldSend)
        {
            logger.LogInformation(
                "Skipping SMTP for notification {Id} → {Email}: {Reason}",
                request.NotificationId, to, mailability.Reason);
            return new ChannelSendResult(
                true,
                "Skipped",
                mailability.Reason,
                "MxGate");
        }

        if (mailability.IsTransientDnsUncertainty)
        {
            logger.LogDebug(
                "MX lookup uncertain for notification {Id} → {Email}; proceeding with SMTP. {Reason}",
                request.NotificationId, to, mailability.Reason);
        }

        try
        {
            var port = section.GetValue("SmtpPort", 587);
            var from = section.GetValue<string>("FromAddress") ?? user ?? "noreply@sheikhgo.com";
            var enableSsl = section.GetValue("EnableSsl", true);

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(to));

            var cc = section.GetValue<string>("Cc");
            if (!string.IsNullOrWhiteSpace(cc))
                message.Cc.Add(MailboxAddress.Parse(cc));

            message.Subject = request.Title;

            // Prefer HTML (branded templates); fall back to plain text.
            if (EmailTemplateRenderer.IsHtmlDocument(request.Message)
                || EmailTemplateRenderer.LooksLikeHtmlFragment(request.Message))
            {
                message.Body = new TextPart("html") { Text = request.Message };
            }
            else
            {
                message.Body = new TextPart("plain") { Text = request.Message };
            }

            using var client = new SmtpClient();
            // SpaceMail: 587 = STARTTLS, 465 = SSL on connect
            var secure = !enableSsl
                ? SecureSocketOptions.None
                : port == 465
                    ? SecureSocketOptions.SslOnConnect
                    : SecureSocketOptions.StartTls;

            await client.ConnectAsync(host, port, secure, cancellationToken);
            await client.AuthenticateAsync(user!, pass!, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            logger.LogInformation("SMTP ok notification {Id} → {Email}", request.NotificationId, to);
            return new ChannelSendResult(true, "Sent", $"SMTP ok → {to}", "Smtp");
        }
        catch (AuthenticationException ex)
        {
            logger.LogWarning(
                ex,
                "SMTP authentication failed for notification {Id} — check Notifications:Email Username/Password (host {Host}, port {Port}) or set Enabled=false for local dev",
                request.NotificationId, host, section.GetValue("SmtpPort", 587));
            return new ChannelSendResult(false, "Failed", ex.Message, "Smtp");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP send failed for notification {Id}", request.NotificationId);
            return new ChannelSendResult(false, "Failed", ex.Message, "Smtp");
        }
    }
}

/// <summary>
/// SMS channel for alert/notification fan-out.
/// Providers: Console (log-only), Http (generic JSON/form gateway — Twilio-compatible body fields),
/// AndroidGateway (a phone with a SIM running "SMS Gateway for Android"; see docs/ALERT_SMS.md).
/// Recipients: <see cref="ChannelSendRequest.Phone"/> or Users.Phone for the target user.
/// Every SMS passes the company switch and the caps in <see cref="ISmsDeliveryPolicy"/>.
/// </summary>
public sealed class SmsNotificationSender(
    IConfiguration configuration,
    IDbConnectionFactory dbFactory,
    IHttpClientFactory httpClientFactory,
    ISmsDeliveryPolicy policy,
    ILogger<SmsNotificationSender> logger) : INotificationChannelSender
{
    public const string HttpClientName = "SheikhGoSmsGateway";
    public const string TestTemplateKey = "sms_test";
    public const string AndroidGatewayProvider = "AndroidGateway";
    public const string DefaultAndroidGatewayBaseUrl = "https://api.sms-gate.app/3rdparty/v1";

    public string Channel => NotificationChannels.Sms;

    public async Task<ChannelSendResult> SendAsync(ChannelSendRequest request, CancellationToken cancellationToken = default)
    {
        var section = configuration.GetSection("Notifications:Sms");
        var enabled = section.GetValue("Enabled", false);
        var provider = section.GetValue<string>("Provider") ?? "Console";

        var phone = await ResolvePhoneAsync(request, cancellationToken);
        var body = SmsText.Compose(request.Title, request.Message);

        if (!enabled || string.Equals(provider, "Console", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogInformation(
                "SMS [{Provider}] notification {Id} not sent (unconfigured/console mode): {Title} → {Phone}",
                provider, request.NotificationId, request.Title, PhoneMasker.MaskLastThree(phone));
            return new ChannelSendResult(false, "Unconfigured", $"Not sent ({provider} mode — SMS provider unconfigured)", provider);
        }

        if (request.TenantId is not int tenantId || tenantId <= 0)
            return new ChannelSendResult(false, "Failed", "Company required to send an SMS", provider);

        // Turning the gateway on must not start SMS for every company: each one has its own switch.
        if (!await policy.IsCompanySmsEnabledAsync(tenantId, cancellationToken))
        {
            return new ChannelSendResult(
                true, "Skipped", "SMS is switched off for this company (Settings → Notifications)", provider);
        }

        if (string.IsNullOrWhiteSpace(phone))
            return new ChannelSendResult(false, "Failed", "No recipient phone (Users.Phone empty)", provider);

        var country = section.GetValue<string>("DefaultCountryCode") ?? PhoneNumberNormalizer.DefaultCountryCode;
        var e164 = PhoneNumberNormalizer.ToE164(phone, country);
        if (e164 is null)
        {
            return new ChannelSendResult(
                false, "Failed", $"Phone number is not valid ({PhoneMasker.MaskLastThree(phone)})", provider);
        }

        var source = SourceOf(request);
        var segments = SmsText.CountSegments(body);

        var cap = await policy.CheckCapsAsync(tenantId, e164, request.Priority ?? 0, cancellationToken);
        if (!cap.Allowed)
        {
            logger.LogWarning(
                "SMS for notification {Id} held back for tenant {TenantId}: {Reason}",
                request.NotificationId, tenantId, cap.Reason);
            await policy.RecordAsync(new SmsSendLogEntry(
                tenantId, request.UserId, request.NotificationId, source, e164,
                "Skipped", cap.Reason, provider, null, segments), cancellationToken);
            return new ChannelSendResult(true, "Skipped", cap.Reason, provider);
        }

        ChannelSendResult result;
        string? gatewayMessageId = null;
        if (string.Equals(provider, "Http", StringComparison.OrdinalIgnoreCase))
        {
            var number = PhoneNumberNormalizer.Format(e164, section.GetValue<string>("NumberFormat"), country);
            result = await SendViaHttpAsync(section.GetSection("Http"), number, body, request.NotificationId, cancellationToken);
        }
        else if (string.Equals(provider, AndroidGatewayProvider, StringComparison.OrdinalIgnoreCase))
        {
            (result, gatewayMessageId) = await SendViaAndroidGatewayAsync(
                section.GetSection(AndroidGatewayProvider), e164, body, request, cancellationToken);
        }
        else
        {
            logger.LogWarning(
                "SMS provider {Provider} is not implemented; refusing live send for notification {Id}",
                provider, request.NotificationId);
            return new ChannelSendResult(
                false, "Failed", $"Provider '{provider}' not implemented — use Console, Http or AndroidGateway", provider);
        }

        await policy.RecordAsync(new SmsSendLogEntry(
            tenantId, request.UserId, request.NotificationId, source, e164,
            result.Success ? "Sent" : "Failed", result.Success ? null : result.Response,
            result.Provider ?? provider, gatewayMessageId, segments), cancellationToken);

        return result;
    }

    private static string SourceOf(ChannelSendRequest request)
    {
        if (string.Equals(request.TemplateKey, TestTemplateKey, StringComparison.OrdinalIgnoreCase))
            return SmsSendSources.Test;
        if (string.Equals(request.Module, "GuardianAI", StringComparison.OrdinalIgnoreCase))
            return SmsSendSources.Guardian;
        return SmsSendSources.Alert;
    }

    private async Task<string?> ResolvePhoneAsync(ChannelSendRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Phone))
            return request.Phone.Trim();

        if (request.UserId is not int uid || request.TenantId is not int tenantId)
            return null;

        using var connection = dbFactory.CreateConnection();
        var phone = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT Phone FROM Users WHERE Id = @Id AND IsDeleted = 0 AND TenantId = @TenantId",
            new { Id = uid, TenantId = tenantId },
            cancellationToken: cancellationToken));
        return string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    }

    /// <summary>
    /// Hands the SMS to a phone running "SMS Gateway for Android" (cloud or private server mode).
    /// A 2xx answer means the gateway took the message; the phone then sends it from its SIM.
    /// </summary>
    private async Task<(ChannelSendResult Result, string? GatewayMessageId)> SendViaAndroidGatewayAsync(
        IConfigurationSection gateway,
        string phoneE164,
        string message,
        ChannelSendRequest request,
        CancellationToken cancellationToken)
    {
        var username = gateway.GetValue<string>("Username");
        var password = gateway.GetValue<string>("Password");
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return (new ChannelSendResult(
                false, "Failed", "Notifications:Sms:AndroidGateway Username/Password missing", AndroidGatewayProvider), null);
        }

        var baseUrl = gateway.GetValue<string>("BaseUrl");
        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = DefaultAndroidGatewayBaseUrl;

        var payload = new Dictionary<string, object?>
        {
            ["textMessage"] = new Dictionary<string, string> { ["text"] = message },
            ["phoneNumbers"] = new[] { phoneE164 },
            ["withDeliveryReport"] = true,
            // 100+ skips the app's own send delay and limits, so an SOS is not queued behind routine alerts.
            ["priority"] = (request.Priority ?? 0) >= 4 ? 100 : 0
        };

        // An alert that reaches the phone long after the event is worse than none.
        var ttlSeconds = gateway.GetValue("TtlSeconds", 900);
        if (ttlSeconds > 0)
            payload["ttl"] = ttlSeconds;

        var simNumber = gateway.GetValue<int?>("SimNumber");
        if (simNumber is >= 1 and <= 3)
            payload["simNumber"] = simNumber;

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/messages");
            var token = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{username}:{password}"));
            req.Headers.TryAddWithoutValidation("Authorization", $"Basic {token}");
            req.Content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(payload),
                System.Text.Encoding.UTF8,
                "application/json");

            using var response = await client.SendAsync(req, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "SMS phone gateway refused notification {Id}: {Status} {Body}",
                    request.NotificationId, (int)response.StatusCode, Truncate(responseBody, 200));
                return (new ChannelSendResult(
                    false, "Failed",
                    $"Phone gateway HTTP {(int)response.StatusCode}: {Truncate(responseBody, 120)}",
                    AndroidGatewayProvider), null);
            }

            var (messageId, state) = ReadGatewayAnswer(responseBody);
            logger.LogInformation(
                "SMS phone gateway took notification {Id} → {Phone} (gateway id {GatewayMessageId}, state {State})",
                request.NotificationId, PhoneMasker.MaskLastThree(phoneE164), messageId ?? "-", state ?? "-");
            return (new ChannelSendResult(
                true, "Sent",
                $"Handed to the phone gateway (id {messageId ?? "-"}, state {state ?? "Pending"})",
                AndroidGatewayProvider), messageId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMS phone gateway send failed for notification {Id}", request.NotificationId);
            return (new ChannelSendResult(false, "Failed", ex.Message, AndroidGatewayProvider), null);
        }
    }

    private static (string? Id, string? State) ReadGatewayAnswer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (null, null);

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
                return (null, null);

            var id = doc.RootElement.TryGetProperty("id", out var idProp) ? idProp.ToString() : null;
            var state = doc.RootElement.TryGetProperty("state", out var stateProp) ? stateProp.ToString() : null;
            return (id, state);
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, null);
        }
    }

    private async Task<ChannelSendResult> SendViaHttpAsync(
        IConfigurationSection http,
        string phone,
        string message,
        int notificationId,
        CancellationToken cancellationToken)
    {
        var baseUrl = http.GetValue<string>("BaseUrl");
        if (string.IsNullOrWhiteSpace(baseUrl))
            return new ChannelSendResult(false, "Failed", "Notifications:Sms:Http:BaseUrl missing", "Http");

        var apiKey = http.GetValue<string>("ApiKey");
        var toField = http.GetValue<string>("ToField") ?? "to";
        var bodyField = http.GetValue<string>("BodyField") ?? "text";
        var fromField = http.GetValue<string>("FromField") ?? "from";
        var from = http.GetValue<string>("From") ?? configuration.GetValue<string>("Notifications:Sms:DefaultFrom");
        var contentType = http.GetValue<string>("ContentType") ?? "application/json";
        var apiKeyHeader = http.GetValue<string>("ApiKeyHeader") ?? "X-Api-Key";
        var authScheme = http.GetValue<string>("AuthScheme") ?? "ApiKey"; // ApiKey | Bearer | Basic

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl);

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                if (string.Equals(authScheme, "Bearer", StringComparison.OrdinalIgnoreCase))
                    req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {apiKey}");
                else if (string.Equals(authScheme, "Basic", StringComparison.OrdinalIgnoreCase))
                {
                    var user = http.GetValue<string>("Username") ?? apiKey;
                    var pass = http.GetValue<string>("Password") ?? "";
                    var token = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{user}:{pass}"));
                    req.Headers.TryAddWithoutValidation("Authorization", $"Basic {token}");
                }
                else
                    req.Headers.TryAddWithoutValidation(apiKeyHeader, apiKey);
            }

            if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                var payload = new Dictionary<string, string?>
                {
                    [toField] = phone,
                    [bodyField] = message
                };
                if (!string.IsNullOrWhiteSpace(from))
                    payload[fromField] = from;
                req.Content = new StringContent(
                    System.Text.Json.JsonSerializer.Serialize(payload),
                    System.Text.Encoding.UTF8,
                    "application/json");
            }
            else
            {
                var form = new Dictionary<string, string>
                {
                    [toField] = phone,
                    [bodyField] = message
                };
                if (!string.IsNullOrWhiteSpace(from))
                    form[fromField] = from!;
                req.Content = new FormUrlEncodedContent(form);
            }

            using var response = await client.SendAsync(req, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "SMS Http gateway failed for notification {Id}: {Status} {Body}",
                    notificationId, (int)response.StatusCode, Truncate(responseBody, 200));
                return new ChannelSendResult(false, "Failed",
                    $"HTTP {(int)response.StatusCode}: {Truncate(responseBody, 120)}", "Http");
            }

            logger.LogInformation("SMS Http ok notification {Id} → {Phone}", notificationId, PhoneMasker.MaskLastThree(phone));
            return new ChannelSendResult(true, "Sent", Truncate(responseBody, 200), "Http");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMS Http send failed for notification {Id}", notificationId);
            return new ChannelSendResult(false, "Failed", ex.Message, "Http");
        }
    }

    private static string Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value[..max] + "…";
}

public sealed class PushNotificationSender(
    IConfiguration configuration,
    IDeviceTokenService deviceTokens,
    FcmHttpV1Client fcm,
    ILogger<PushNotificationSender> logger) : INotificationChannelSender
{
    public string Channel => NotificationChannels.Push;

    /// Builds the FCM data block the mobile app reads to deep-link a tap to the
    /// right item (notificationId/type/module/referenceId). Empty values are
    /// omitted so the client's fallbacks are not confused by blank strings.
    public static Dictionary<string, string> BuildDeepLinkData(ChannelSendRequest request)
    {
        var data = new Dictionary<string, string>
        {
            ["notificationId"] = request.NotificationId.ToString(),
        };
        if (!string.IsNullOrWhiteSpace(request.TypeName)) data["type"] = request.TypeName!;
        if (!string.IsNullOrWhiteSpace(request.Module)) data["module"] = request.Module!;
        if (request.ReferenceId is int refId && refId > 0)
            data["referenceId"] = refId.ToString();
        return data;
    }

    public async Task<ChannelSendResult> SendAsync(ChannelSendRequest request, CancellationToken cancellationToken = default)
    {
        var enabled = configuration.GetValue("Notifications:Push:Enabled", false);
        var projectId = configuration.GetValue<string>("Notifications:Push:ProjectId");
        var credentialsPath = configuration.GetValue<string>("Notifications:Push:CredentialsPath");

        IReadOnlyList<string> tokens = [];
        if (request.UserId is int uid)
            tokens = await deviceTokens.GetActiveTokensAsync(uid, request.TenantId, cancellationToken);

        if (!enabled || string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(credentialsPath))
        {
            logger.LogInformation(
                "FCM push (unconfigured) notification {Id}: {Title} → {TokenCount} device token(s)",
                request.NotificationId, request.Title, tokens.Count);
            return new ChannelSendResult(
                false, "Unconfigured",
                tokens.Count == 0
                    ? "FCM not configured; no device tokens"
                    : $"FCM not configured ({tokens.Count} token(s) not reached)",
                "FcmStub");
        }

        if (tokens.Count == 0)
            return NoDevice();

        // Deep-link payload so a tap opens the right item, not just the inbox.
        var data = BuildDeepLinkData(request);

        var outcome = await fcm.SendAsync(
            projectId!, credentialsPath!, tokens, request.Title, request.Message, data, cancellationToken);

        if (request.UserId is int ownerId && request.TenantId is int tenantId)
        {
            foreach (var dead in outcome.DeadTokens)
                await deviceTokens.DeactivateAsync(tenantId, ownerId, dead, cancellationToken);
        }

        if (outcome.Success)
            return new ChannelSendResult(true, "Sent", outcome.Detail, "FcmHttpV1");

        // Every phone this user had is gone: the same situation as never having installed the app.
        return outcome.DeadTokens.Count == tokens.Distinct().Count()
            ? NoDevice()
            : new ChannelSendResult(false, "Failed", outcome.Detail, "FcmHttpV1");
    }

    /// <summary>Not sent and not a failure: a retry cannot reach a phone that is not there.</summary>
    private static ChannelSendResult NoDevice() =>
        new(false, "Skipped", "The mobile app is not installed or not signed in for this user", "Fcm");
}

public sealed class BrowserNotificationSender(
    INotificationRealtimePublisher realtime,
    ILogger<BrowserNotificationSender> logger) : INotificationChannelSender
{
    public string Channel => NotificationChannels.Browser;

    public async Task<ChannelSendResult> SendAsync(ChannelSendRequest request, CancellationToken cancellationToken = default)
    {
        if (request.UserId is not int userId)
            return new ChannelSendResult(false, "Failed", "Browser channel requires UserId");

        if (request.TenantId is not int browserTenantId || browserTenantId <= 0)
            return new ChannelSendResult(false, "Failed", "Tenant required for browser channel");

        await realtime.PublishToUserAsync(userId, new
        {
            tenantId = browserTenantId,
            kind = "browser",
            title = request.Title,
            message = request.Message,
            notificationId = request.NotificationId
        }, cancellationToken);

        logger.LogDebug("Browser notification pushed for user {UserId}", userId);
        return new ChannelSendResult(true, "Sent", "SignalR browser event published");
    }
}

public sealed class WhatsAppNotificationSender(
    IConfiguration configuration,
    IOptions<WhatsAppOptions> whatsAppOptions,
    IWhatsAppCloudApiService cloudApi,
    IWhatsAppInboxRepository inboxRepository,
    IWhatsAppTemplateRepository templateRepository,
    IWhatsAppAccountConfig accountConfig,
    IWhatsAppRoutingService routing,
    IWhatsAppAccountResolver accountResolver,
    IDbConnectionFactory dbFactory,
    ILogger<WhatsAppNotificationSender> logger) : INotificationChannelSender
{
    public string Channel => NotificationChannels.WhatsApp;

    public async Task<ChannelSendResult> SendAsync(ChannelSendRequest request, CancellationToken cancellationToken = default)
    {
        var enabled = configuration.GetValue("WhatsApp:Enabled", false)
            || configuration.GetValue("Notifications:WhatsApp:Enabled", false);
        if (!enabled)
        {
            logger.LogInformation(
                "WhatsApp (unconfigured) notification {Id}: {Title} → {Phone}",
                request.NotificationId, request.Title, PhoneMasker.MaskLastThree(request.Phone));
            return new ChannelSendResult(false, "Unconfigured", "WhatsApp not configured — message not sent", "WhatsAppStub");
        }

        var rawPhone = await ResolvePhoneAsync(request, cancellationToken);
        if (string.IsNullOrWhiteSpace(rawPhone))
            return NotRetryable("No recipient phone (add one in the user's profile)");

        var recipient = ToInternational(rawPhone);
        if (recipient is null)
            return NotRetryable($"Phone number is not valid ({PhoneMasker.MaskLastThree(rawPhone)})");
        var phone = WhatsAppPhone.ToApiDigits(recipient);

        var accounts = await inboxRepository.ListActiveAccountRowsAsync(cancellationToken);
        var code = routing.ResolveAccountCode(recipient);
        var account = accounts.FirstOrDefault(a =>
            string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase));
        if (account is null)
        {
            var resolveTenantId = request.TenantId
                ?? accounts.FirstOrDefault()?.TenantId;
            if (resolveTenantId is null or <= 0)
                return new ChannelSendResult(false, "Failed", "Tenant required to resolve WhatsApp account");

            account = await accountResolver.ResolveAsync(
                resolveTenantId.Value, null, recipient, cancellationToken);
        }
        if (account is null)
            return NotRetryable("No WhatsApp account configured");

        if (accountConfig.ResolveCredentials(account) is null)
            return NotRetryable("WhatsApp credentials missing for account " + account.Code);

        var body = string.IsNullOrWhiteSpace(request.Message)
            ? request.Title
            : $"{request.Title}\n{request.Message}";

        var lastIncoming = await inboxRepository.GetLastIncomingMessageAtAsync(
            account.TenantId, account.Id, recipient, cancellationToken);

        if (WhatsAppMessagingWindow.IsOpen(lastIncoming))
        {
            var result = await cloudApi.SendTextAsync(account, phone, body ?? "", cancellationToken);
            return ToSendResult(result);
        }

        var opts = whatsAppOptions.Value;
        var templateName = string.IsNullOrWhiteSpace(opts.NotificationTemplateName)
            ? null
            : opts.NotificationTemplateName.Trim();
        if (templateName is null)
        {
            logger.LogWarning(
                "WhatsApp notification {Id} skipped: messaging window closed and no NotificationTemplateName configured",
                request.NotificationId);
            return NotRetryable("Template required: messaging window closed");
        }

        var language = string.IsNullOrWhiteSpace(opts.NotificationTemplateLanguage)
            ? "en"
            : opts.NotificationTemplateLanguage.Trim();
        var template = await templateRepository.GetByNameAsync(
            account.TenantId, account.Id, templateName, language, cancellationToken);
        if (template is null ||
            !string.Equals(template.Status, WhatsAppTemplateStatuses.Approved, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "WhatsApp notification {Id} failed: window closed and template '{Template}' is missing or not Approved",
                request.NotificationId, templateName);
            return NotRetryable(
                $"Template required: messaging window closed (catalog '{templateName}' not Approved)");
        }

        var parameters = BuildTemplateParameters(template.BodyPreview, request.Title, request.Message);
        if (parameters is null)
        {
            logger.LogWarning(
                "WhatsApp notification {Id} not sent: template '{Template}' has no place for the alert text",
                request.NotificationId, templateName);
            return NotRetryable(
                $"Template '{templateName}' cannot carry the alert: its body needs one or two variables ({{{{1}}}}, {{{{2}}}})");
        }

        var templateResult = await cloudApi.SendTemplateAsync(
            account, phone, template.Name, language,
            bodyParameters: parameters, cancellationToken: cancellationToken);
        return ToSendResult(templateResult);
    }

    /// <summary>
    /// The alert text for an approved template: two variables get title and message, one gets both.
    /// Null when the template has none (the person would get a message that does not say what happened)
    /// or more than two (Meta rejects a send with a different number of values).
    /// </summary>
    internal static IReadOnlyList<string>? BuildTemplateParameters(string? templateBody, string? title, string? message)
    {
        var variables = System.Text.RegularExpressions.Regex.Matches(templateBody ?? "", @"\{\{\s*(\d+)\s*\}\}")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .Count();

        var head = OneLine(title);
        var text = OneLine(message);
        if (head.Length == 0) head = text;
        if (text.Length == 0) text = head;

        return variables switch
        {
            1 => [head == text ? head : $"{head}: {text}"],
            2 => [head, text],
            _ => null
        };
    }

    /// <summary>Meta refuses template values with line breaks, tabs or long runs of spaces.</summary>
    private static string OneLine(string? value) =>
        System.Text.RegularExpressions.Regex.Replace(value ?? "", @"\s+", " ").Trim();

    private string? ToInternational(string raw)
    {
        var country = configuration.GetValue<string>("Notifications:Sms:DefaultCountryCode")
            ?? PhoneNumberNormalizer.DefaultCountryCode;
        if (PhoneNumberNormalizer.ToE164(raw, country) is { } e164)
            return e164;

        // A foreign number typed with its country code but no plus (971501234567).
        var digits = WhatsAppPhone.ToApiDigits(raw);
        return digits.Length is >= 11 and <= 15 && digits[0] != '0' && !digits.StartsWith(country, StringComparison.Ordinal)
            ? "+" + digits
            : null;
    }

    private async Task<string?> ResolvePhoneAsync(ChannelSendRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Phone))
            return request.Phone.Trim();

        if (request.UserId is not int uid || request.TenantId is not int tenantId)
            return null;

        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT Phone FROM Users WHERE Id = @Id AND IsDeleted = 0 AND TenantId = @TenantId",
            new { Id = uid, TenantId = tenantId },
            cancellationToken: cancellationToken));
    }

    private static ChannelSendResult NotRetryable(string reason) =>
        new(false, "Failed", reason, Permanent: true);

    private static ChannelSendResult ToSendResult(WhatsAppCloudApiResult result) => result.Success
        ? new ChannelSendResult(true, "Sent", result.MetaMessageId)
        : new ChannelSendResult(false, "Failed", result.ErrorMessage, Permanent: result.ErrorKind is
            WhatsAppCloudErrorKind.InvalidConfiguration or WhatsAppCloudErrorKind.InvalidToken
            or WhatsAppCloudErrorKind.InvalidPhoneNumberId or WhatsAppCloudErrorKind.InvalidRecipient
            or WhatsAppCloudErrorKind.TemplateError);
}
