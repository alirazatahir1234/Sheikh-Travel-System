using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>
/// A failed MCP process start used to leave a never-started Process behind; every later call then
/// died with "No process is associated with this object" until the API restarted.
/// </summary>
public class SheikhGoMcpStdioClientTests
{
    [Fact]
    public async Task Failed_start_is_retried_cleanly_on_the_next_call()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SHEIKHGO_MCP_COMMAND")))
            return; // the environment overrides the command; nothing to test here

        var options = Options.Create(new AiMcpBridgeOptions
        {
            Enabled = true,
            Command = "/nonexistent/sheikhgo-mcp-binary",
            Args = ["serve"],
            StartupTimeoutMs = 1_000,
            CallTimeoutMs = 1_000
        });
        await using var client = new SheikhGoMcpStdioClient(options, NullLogger<SheikhGoMcpStdioClient>.Instance);

        var first = await Record.ExceptionAsync(() => client.CallAsync("tools/list", null, CancellationToken.None));
        var second = await Record.ExceptionAsync(() => client.CallAsync("tools/list", null, CancellationToken.None));

        first.Should().NotBeNull();
        second.Should().NotBeNull();
        second!.Message.Should().NotContain("No process is associated");
        second.Message.Should().Contain("Could not start the SheikhGo MCP process");
        client.LastError.Should().Contain("Could not start the SheikhGo MCP process");
    }
}
