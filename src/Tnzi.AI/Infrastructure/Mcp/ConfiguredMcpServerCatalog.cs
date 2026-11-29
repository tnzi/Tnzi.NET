namespace Tnzi.AI.Infrastructure.Mcp;

/// <summary>
/// The MCP server catalog of the deployment configuration alone (<c>AI:Mcp:Servers</c>), for hosts without a runtime
/// registry of servers.
/// </summary>
/// <remarks>
/// The registry that administrators fill at runtime (<c>McpServerRegistration</c>) belongs to the agent engine, which
/// registers <c>McpServerCatalog</c> in its place. Everything else in the MCP client (the connection factory, the
/// tool provider, the per-user servers a consumer contributes through <see cref="IUserMcpServerSource"/>) reads servers through
/// <see cref="IMcpServerCatalog"/> and works the same with either.
/// </remarks>
public sealed class ConfiguredMcpServerCatalog : IMcpServerCatalog
{
    private readonly IOptionsMonitor<AIOptions> _options;

    public ConfiguredMcpServerCatalog(IOptionsMonitor<AIOptions> options)
    {
        _options = Check.NotNull(options);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<McpServerConfig>> GetEffectiveServersAsync(CancellationToken ct = default)
        => Task.FromResult(ConfiguredServers(_options.CurrentValue.Mcp));

    /// <inheritdoc />
    public async Task<McpServerConfig?> FindServerAsync(string serverName, CancellationToken ct = default)
    {
        Check.NotNullOrWhiteSpace(serverName);
        var servers = await GetEffectiveServersAsync(ct).ConfigureAwait(false);
        return servers.FirstOrDefault(s => string.Equals(s.Name, serverName, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    /// <remarks>Nothing is cached: the configuration is read on every call.</remarks>
    public void Invalidate()
    {
    }

    /// <summary>
    /// The named servers of the deployment configuration in their configured order, or none while the MCP client is switched
    /// off (<c>AI:Mcp:Enabled</c>).
    /// </summary>
    internal static IReadOnlyList<McpServerConfig> ConfiguredServers(McpOptions? mcp)
        => mcp is { Enabled: true }
            ? (mcp.Servers ?? []).Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList()
            : Array.Empty<McpServerConfig>();
}
