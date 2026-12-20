using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;
using SheikhTravelSystem.Infrastructure.Services.Gps.SimAlertSms;
using Xunit;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class SmsGatewayAdapterTests
{
    private static SmsSendRequest NewRequest() => new(
        QueueId: 42,
        TenantId: 7,
        ToPhone: "+923001234567",
        Body: "Vehicle ABC-123 ignition ON",
        SenderId: "SHEIKHGO",
        Priority: "Normal");

    private static SmsDlrInput EmptyDlr() => new(
        new Dictionary<string, string>(),
        new Dictionary<string, string>(),
        "",
        "application/x-www-form-urlencoded");

    [Fact]
    public async Task Console_adapter_returns_Unconfigured_never_Accepted()
    {
        var adapter = new ConsoleSmsAdapter(NullLogger<ConsoleSmsAdapter>.Instance);
        var result = await adapter.SendAsync(NewRequest(), CancellationToken.None);

        Assert.False(result.Accepted);
        Assert.Equal("Unconfigured", result.Status);
        Assert.Null(result.ProviderMessageId);
    }

    [Fact]
    public async Task BizSms_adapter_is_Unconfigured_when_base_url_or_api_key_missing()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Notifications:Sms:BizSms:BaseUrl"] = "https://api.bizsms.pk/v1/send",
            // ApiKey intentionally omitted
        }).Build();

        var adapter = new BizSmsAdapter(
            new NoHttpClientFactory(),
            cfg,
            NullLogger<BizSmsAdapter>.Instance);

        var result = await adapter.SendAsync(NewRequest(), CancellationToken.None);

        Assert.False(result.Accepted);
        Assert.Equal("Unconfigured", result.Status);
    }

    [Fact]
    public async Task BizSms_DLR_methods_throw_NotImplemented_until_vendor_confirms_spec()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var adapter = new BizSmsAdapter(new NoHttpClientFactory(), cfg, NullLogger<BizSmsAdapter>.Instance);

        await Assert.ThrowsAsync<System.NotImplementedException>(
            () => adapter.VerifyDlrSignatureAsync(EmptyDlr()));
        await Assert.ThrowsAsync<System.NotImplementedException>(
            () => adapter.ParseDlrAsync(EmptyDlr()));
    }

    [Fact]
    public void BizSms_provider_key_is_stable()
    {
        var cfg = new ConfigurationBuilder().Build();
        var adapter = new BizSmsAdapter(new NoHttpClientFactory(), cfg, NullLogger<BizSmsAdapter>.Instance);
        Assert.Equal("BizSMS", adapter.ProviderKey);
    }

    [Fact]
    public void Console_provider_key_is_stable()
    {
        var adapter = new ConsoleSmsAdapter(NullLogger<ConsoleSmsAdapter>.Instance);
        Assert.Equal("Console", adapter.ProviderKey);
    }

    private sealed class NoHttpClientFactory : System.Net.Http.IHttpClientFactory
    {
        public System.Net.Http.HttpClient CreateClient(string name) => new();
    }
}
