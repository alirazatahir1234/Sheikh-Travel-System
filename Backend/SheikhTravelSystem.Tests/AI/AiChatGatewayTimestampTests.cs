using System.Text.Json;
using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.Ai;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>
/// The AI chat showed times 5 hours behind in Pakistan: GETUTCDATE() values came back from Dapper as
/// DateTimeKind.Unspecified, were serialised without "Z", and the browser read them as local time.
/// </summary>
public class AiChatGatewayTimestampTests
{
    [Fact]
    public void Unspecified_database_time_is_marked_utc_and_serialises_with_Z()
    {
        var fromDb = new DateTime(2026, 12, 6, 11, 42, 45, DateTimeKind.Unspecified);

        var fixedValue = AiChatGateway.AsUtc(fromDb);

        fixedValue.Kind.Should().Be(DateTimeKind.Utc);
        fixedValue.Should().Be(new DateTime(2026, 12, 6, 11, 42, 45, DateTimeKind.Utc));
        JsonSerializer.Serialize(fixedValue).Should().EndWith("Z\"");
    }

    [Fact]
    public void Utc_value_is_left_unchanged()
    {
        var utc = new DateTime(2026, 12, 6, 11, 42, 45, DateTimeKind.Utc);
        AiChatGateway.AsUtc(utc).Should().Be(utc);
    }

    [Fact]
    public void Local_value_is_converted_to_utc()
    {
        var local = new DateTime(2026, 12, 6, 16, 42, 45, DateTimeKind.Local);
        AiChatGateway.AsUtc(local).Should().Be(local.ToUniversalTime());
        AiChatGateway.AsUtc(local).Kind.Should().Be(DateTimeKind.Utc);
    }
}
