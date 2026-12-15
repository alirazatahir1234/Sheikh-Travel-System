using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Controllers;

namespace SheikhTravelSystem.Tests.Platform;

public class CountryCurrencyLookupTests
{
    private sealed record Country(string name, string code, string? currencyCode);
    private sealed record Currency(string code, string name);

    private static List<T> Read<T>(IActionResult result)
    {
        var value = result.Should().BeOfType<OkObjectResult>().Subject.Value;
        return JsonSerializer.Deserialize<List<T>>(JsonSerializer.Serialize(value))!;
    }

    private static List<Country> Countries() => Read<Country>(new LookupController().GetCountries());
    private static List<Currency> Currencies() => Read<Currency>(new LookupController().GetCurrencies());

    [Fact]
    public void Every_country_has_a_default_currency_that_is_in_the_currency_list()
    {
        var known = Currencies().Select(c => c.code).ToHashSet(StringComparer.Ordinal);

        var broken = Countries()
            .Where(c => string.IsNullOrWhiteSpace(c.currencyCode) || !known.Contains(c.currencyCode!))
            .Select(c => $"{c.name} -> {c.currencyCode ?? "(none)"}")
            .ToList();

        broken.Should().BeEmpty("the company form selects this currency when the country is picked");
    }

    [Theory]
    [InlineData("Pakistan", "PKR")]
    [InlineData("United Arab Emirates", "AED")]
    [InlineData("Saudi Arabia", "SAR")]
    [InlineData("Qatar", "QAR")]
    [InlineData("Oman", "OMR")]
    [InlineData("Bahrain", "BHD")]
    [InlineData("Kuwait", "KWD")]
    [InlineData("United Kingdom", "GBP")]
    [InlineData("United States", "USD")]
    [InlineData("Germany", "EUR")]
    public void Country_maps_to_its_default_currency(string country, string expectedCurrency)
    {
        Countries().Single(c => c.name == country).currencyCode.Should().Be(expectedCurrency);
    }

    [Fact]
    public void Country_names_and_currency_codes_are_unique()
    {
        Countries().Select(c => c.name).Should().OnlyHaveUniqueItems();
        Currencies().Select(c => c.code).Should().OnlyHaveUniqueItems();
    }
}
