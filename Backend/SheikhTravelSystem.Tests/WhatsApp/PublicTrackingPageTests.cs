using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Controllers;

namespace SheikhTravelSystem.Tests.WhatsApp;

/// <summary>The page a customer opens from a tracking link: it must show a map, and it must not
/// treat names or addresses typed by people as HTML.</summary>
public class PublicTrackingPageTests
{
    private static string Html(string token)
    {
        var controller = new PublicTrackingPageController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return ((ContentResult)controller.Page(token)).Content!;
    }

    [Fact]
    public void Shows_the_vehicle_on_a_map()
    {
        var html = Html("sample-token-0123456789");

        html.Should().Contain("<iframe id=\"mapframe\"");
        html.Should().Contain("openstreetmap.org/export/embed.html");
        html.Should().Contain("const token = \"sample-token-0123456789\";");
    }

    [Theory]
    [InlineData("driverFirstName")]
    [InlineData("vehicle?.description")]
    [InlineData("pickup?.address")]
    [InlineData("supportPhone")]
    public void Never_puts_trip_text_into_markup(string field)
    {
        var html = Html("sample-token-0123456789");

        html.Should().Contain($"{field}");
        html.Should().NotMatchRegex(@"\$\{[^}]*" + System.Text.RegularExpressions.Regex.Escape(field));
    }

    [Fact]
    public void Token_cannot_break_out_of_the_script()
    {
        Html("</script><script>alert(1)</script>").Should().NotContain("<script>alert(1)");
    }
}
