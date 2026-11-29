namespace Tnzi.AI.Engine.Services;

/// <summary>
/// 结构化输出加上 <see cref="StructuredOutputOptions.UseAgent"/> 那条路：经一个临时 agent（可复用 ContextProviders / Tools）执行，
/// 取它的文本回复再按 JSON 解析。其余与 AI 核心的 <see cref="StructuredOutputService"/> 相同。
/// </summary>
public class AgentStructuredOutputService : StructuredOutputService
{
    private readonly IAgentFactory _agentFactory;

    public AgentStructuredOutputService(
        IServiceProvider serviceProvider,
        IChatClientFactory chatClientFactory,
        IAgentFactory agentFactory,
        IOptionsMonitor<AIOptions> options)
        : base(serviceProvider, chatClientFactory, options)
    {
        _agentFactory = Check.NotNull(agentFactory);
    }

    /// <inheritdoc />
    protected override async Task<string?> RunThroughAgentAsync(
        List<ChatMessage> messages, string providerName, StructuredOutputOptions options, CancellationToken ct)
    {
        var temperature = options.Temperature.HasValue ? (double)options.Temperature.Value : (double?)null;
        var agent = await _agentFactory.CreateAgentAsync(
            providerName,
            options.ModelId,
            instructions: null,
            name: null,
            toolGroups: null,
            temperature,
            options.MaxOutputTokens,
            options: null,
            userPermissions: null,
            ct: ct);

        var response = await agent.ExecuteAsync(messages, ct);
        return response.Text ?? string.Empty;
    }
}
