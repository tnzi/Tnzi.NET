using Tnzi.AI.Infrastructure.Mcp;

namespace Tnzi.AI.Tests.Mcp;

/// <summary>
/// The MCP server catalog of a host without the agent engine: the deployment configuration alone, read on every call.
/// </summary>
public class ConfiguredMcpServerCatalogTests
{
    private readonly AIOptions _options = new();

    private ConfiguredMcpServerCatalog CreateCatalog()
        => new(new StaticOptionsMonitor<AIOptions>(_options));

    [Fact]
    public async Task SwitchedOff_HasNoServers()
    {
        _options.Mcp = new McpOptions { Enabled = false, Servers = [new McpServerConfig { Name = "files" }] };

        (await CreateCatalog().GetEffectiveServersAsync()).ShouldBeEmpty();
        (await CreateCatalog().FindServerAsync("files")).ShouldBeNull();
    }

    [Fact]
    public async Task SwitchedOn_ListsTheNamedServersInTheirConfiguredOrder()
    {
        _options.Mcp = new McpOptions
        {
            Enabled = true,
            Servers = [new McpServerConfig { Name = "b" }, new McpServerConfig { Name = " " }, new McpServerConfig { Name = "a" }]
        };

        (await CreateCatalog().GetEffectiveServersAsync()).Select(s => s.Name).ShouldBe(["b", "a"]);
    }

    [Fact]
    public async Task FindServer_IgnoresCase_AndFollowsConfigurationChanges()
    {
        var catalog = CreateCatalog();
        _options.Mcp = new McpOptions { Enabled = true, Servers = [new McpServerConfig { Name = "Files" }] };

        (await catalog.FindServerAsync("files")).ShouldNotBeNull();

        // Nothing is cached, so a configuration change shows at once (Invalidate has nothing to do)
        _options.Mcp = new McpOptions { Enabled = true, Servers = [] };
        catalog.Invalidate();
        (await catalog.FindServerAsync("files")).ShouldBeNull();
    }
}
