using System.Net.Http.Headers;
using System.Text.Json;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Services.Dns;

/// <summary>
/// TXT lookup over DNS-over-HTTPS (Cloudflare JSON API) — no extra NuGet package and no
/// dependence on the container's resolver, which may cache negative answers for a long time.
/// </summary>
public sealed class DohDnsTxtResolver(IHttpClientFactory httpClientFactory) : IDnsTxtResolver
{
    public const string HttpClientName = "DnsOverHttps";
    private const int TxtType = 16;

    public async Task<IReadOnlyList<string>> GetTxtRecordsAsync(string name, CancellationToken cancellationToken = default)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://cloudflare-dns.com/dns-query?name={Uri.EscapeDataString(name)}&type=TXT");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-json"));

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        var result = new List<string>();
        if (!doc.RootElement.TryGetProperty("Answer", out var answers) || answers.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var answer in answers.EnumerateArray())
        {
            if (!answer.TryGetProperty("type", out var type) || type.GetInt32() != TxtType) continue;
            if (!answer.TryGetProperty("data", out var data)) continue;
            // DoH returns TXT data quoted; long values arrive as several quoted chunks: "abc" "def".
            var text = (data.GetString() ?? string.Empty).Replace("\" \"", string.Empty).Trim().Trim('"');
            if (text.Length > 0) result.Add(text);
        }
        return result;
    }
}
